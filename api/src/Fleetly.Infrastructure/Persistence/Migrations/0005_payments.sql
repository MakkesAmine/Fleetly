-- Real payments: at the agency or by bank transfer, half in advance or everything. Nothing is paid online.

-- Row-level security also binds the owner of the tables. It is lifted for the time of this transaction, so that
-- the rows of every agency are converted whoever runs the migration; the totals are compared at the end.
DO $$
DECLARE t text;
BEGIN
  FOREACH t IN ARRAY ARRAY['agency', 'reservation', 'payment', 'invoice', 'terms_version', 'customer_message'] LOOP
    EXECUTE format('ALTER TABLE fleetly.%I NO FORCE ROW LEVEL SECURITY', t);
  END LOOP;
END $$;

-- ---------------------------------------------------------------- settings

ALTER TABLE fleetly.agency
  -- How long a car waits for its payment. A transfer takes a day or two: minutes made no sense.
  ADD COLUMN hold_hours       integer NOT NULL DEFAULT 48 CHECK (hold_hours BETWEEN 1 AND 168),
  -- What the storefront may know of the bank account: whether there is one.
  ADD COLUMN accepts_transfer boolean NOT NULL DEFAULT false,
  DROP COLUMN payment_minutes;

-- Never more than half: what a late cancellation keeps is always covered by the advance.
UPDATE fleetly.agency SET late_cancellation_fee_bp = 5000 WHERE late_cancellation_fee_bp > 5000;
ALTER TABLE fleetly.agency DROP CONSTRAINT agency_late_cancellation_fee_bp_check;
ALTER TABLE fleetly.agency ADD CONSTRAINT agency_late_cancellation_fee_bp_check CHECK (late_cancellation_fee_bp BETWEEN 0 AND 5000);

-- The row of an agency is public. Its account number is not: only the staff and the customers of a reservation read it.
CREATE TABLE fleetly.agency_bank (
  agency_id  uuid PRIMARY KEY REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  bank_name  text NOT NULL CHECK (char_length(bank_name) BETWEEN 1 AND 80),
  holder     text NOT NULL CHECK (char_length(holder) BETWEEN 1 AND 120),
  rib        text NOT NULL CHECK (rib ~ '^[0-9]{20}$' AND rib::numeric % 97 = 0),
  updated_at timestamptz NOT NULL
);

-- ---------------------------------------------------------------- what the customer chose

ALTER TABLE fleetly.reservation
  ADD COLUMN payment_plan         text NOT NULL DEFAULT 'Full' CHECK (payment_plan IN ('Half', 'Full')),
  ADD COLUMN payment_way          text NOT NULL DEFAULT 'OnSite' CHECK (payment_way IN ('Transfer', 'OnSite')),
  -- Received, it confirms the reservation. The rest is paid when the keys are handed over.
  ADD COLUMN advance_millimes     bigint,
  ADD COLUMN transfer_reference   text CHECK (char_length(transfer_reference) BETWEEN 1 AND 60),
  ADD COLUMN transfer_declared_at timestamptz;
UPDATE fleetly.reservation SET advance_millimes = total_millimes,
  payment_way = CASE source WHEN 'Storefront' THEN 'Transfer' ELSE 'OnSite' END;
ALTER TABLE fleetly.reservation
  ALTER COLUMN payment_plan DROP DEFAULT,
  ALTER COLUMN payment_way DROP DEFAULT,
  ALTER COLUMN advance_millimes SET NOT NULL,
  ADD CONSTRAINT reservation_advance CHECK (advance_millimes BETWEEN 0 AND total_millimes),
  ADD CONSTRAINT reservation_transfer CHECK (transfer_declared_at IS NULL OR transfer_reference IS NOT NULL);

-- ---------------------------------------------------------------- the money received and given back

-- Lines are added, never changed: a mistake is corrected by the opposite line, with its reason.
ALTER TABLE fleetly.payment RENAME TO payment_before;
ALTER INDEX fleetly.payment_pkey RENAME TO payment_before_pkey;
ALTER INDEX fleetly.payment_reservation RENAME TO payment_before_reservation;
CREATE TABLE fleetly.payment (
  agency_id       uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id              uuid NOT NULL DEFAULT uuidv7(),
  reservation_id  uuid NOT NULL,
  direction       text NOT NULL CHECK (direction IN ('In', 'Out')),
  method          text NOT NULL CHECK (method IN ('Cash', 'Card', 'Cheque', 'BankTransfer')),
  amount_millimes bigint NOT NULL CHECK (amount_millimes > 0),
  reference       text NOT NULL DEFAULT '' CHECK (char_length(reference) <= 60),
  note            text NOT NULL DEFAULT '' CHECK (char_length(note) <= 300),
  corrects_id     uuid,
  idempotency_key uuid NOT NULL,
  recorded_by     uuid REFERENCES fleetly.app_user (id) ON DELETE SET NULL,
  recorded_at     timestamptz NOT NULL,
  PRIMARY KEY (agency_id, id),
  UNIQUE (agency_id, idempotency_key),
  FOREIGN KEY (agency_id, reservation_id) REFERENCES fleetly.reservation (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, corrects_id) REFERENCES fleetly.payment (agency_id, id) ON DELETE RESTRICT,
  CONSTRAINT payment_correction_reason CHECK (corrects_id IS NULL OR note <> '')
);
CREATE INDEX payment_reservation ON fleetly.payment (agency_id, reservation_id);
CREATE INDEX payment_recorded ON fleetly.payment (agency_id, recorded_at DESC);
CREATE INDEX payment_recorded_by ON fleetly.payment (recorded_by);
CREATE UNIQUE INDEX payment_corrected_once ON fleetly.payment (agency_id, corrects_id) WHERE corrects_id IS NOT NULL;

-- An attempt that failed or never ended moved no money: it is not kept.
INSERT INTO fleetly.payment (agency_id, id, reservation_id, direction, method, amount_millimes, idempotency_key, recorded_at)
  SELECT agency_id, id, reservation_id, 'In', CASE method WHEN 'Desk' THEN 'Cash' ELSE 'BankTransfer' END,
    amount_millimes, id, coalesce(settled_at, created_at)
  FROM fleetly.payment_before WHERE status IN ('Succeeded', 'Refunded');
INSERT INTO fleetly.payment (agency_id, id, reservation_id, direction, method, amount_millimes, idempotency_key, recorded_at)
  SELECT p.agency_id, n.id, p.reservation_id, 'Out', CASE p.method WHEN 'Desk' THEN 'Cash' ELSE 'BankTransfer' END,
    p.refunded_millimes, n.id, greatest(r.cancelled_at, p.settled_at, p.created_at)
  FROM fleetly.payment_before p JOIN fleetly.reservation r ON r.agency_id = p.agency_id AND r.id = p.reservation_id
    CROSS JOIN LATERAL (SELECT uuidv7() AS id WHERE p.id IS NOT NULL) n
  WHERE p.status = 'Refunded' AND p.refunded_millimes > 0;

DO $$
DECLARE before_in bigint; before_out bigint; after_in bigint; after_out bigint;
BEGIN
  SELECT coalesce(sum(amount_millimes), 0), coalesce(sum(refunded_millimes), 0) INTO before_in, before_out
    FROM fleetly.payment_before WHERE status IN ('Succeeded', 'Refunded');
  SELECT coalesce(sum(amount_millimes) FILTER (WHERE direction = 'In'), 0), coalesce(sum(amount_millimes) FILTER (WHERE direction = 'Out'), 0)
    INTO after_in, after_out FROM fleetly.payment;
  IF before_in <> after_in OR before_out <> after_out THEN
    RAISE EXCEPTION 'payments were not converted: % received and % given back before, % and % after', before_in, before_out, after_in, after_out;
  END IF;
END $$;
DROP TABLE fleetly.payment_before;

-- What a reservation costs and what was paid, in one place. Before its invoice exists, a waiting reservation costs
-- its price; expired or cancelled, nothing. A negative balance is money to give back.
CREATE VIEW fleetly.reservation_account WITH (security_invoker = true) AS
  SELECT r.agency_id, r.id AS reservation_id,
    coalesce(billed.amount, CASE r.status WHEN 'PendingPayment' THEN r.total_millimes ELSE 0 END)::bigint AS due_millimes,
    coalesce(paid.amount, 0)::bigint AS received_millimes
  FROM fleetly.reservation r
  LEFT JOIN LATERAL (SELECT sum(CASE i.kind WHEN 'CreditNote' THEN -i.total_millimes ELSE i.total_millimes END) AS amount
    FROM fleetly.invoice i WHERE i.agency_id = r.agency_id AND i.reservation_id = r.id) billed ON true
  LEFT JOIN LATERAL (SELECT sum(CASE p.direction WHEN 'Out' THEN -p.amount_millimes ELSE p.amount_millimes END) AS amount
    FROM fleetly.payment p WHERE p.agency_id = r.agency_id AND p.reservation_id = r.id) paid ON true;

-- ---------------------------------------------------------------- terms and messages

-- A new version of the terms, for the agencies that still use this sentence. Signed contracts keep their own copy.
INSERT INTO fleetly.terms_version (agency_id, version, body_fr, body_en)
  SELECT agency_id, version + 1,
    replace(body_fr, 'Il est payé avant le départ',
      'Le client paie la moitié ou la totalité pour confirmer sa réservation, par virement bancaire ou à l''agence. Le reste est payé à l''agence, avant la remise des clés'),
    replace(body_en, 'It is paid before departure',
      'The customer pays half or everything to confirm the booking, by bank transfer or at the agency. The rest is paid at the agency, before the keys are handed over')
  FROM (SELECT DISTINCT ON (agency_id) * FROM fleetly.terms_version ORDER BY agency_id, version DESC) latest
  WHERE body_fr LIKE '%Il est payé avant le départ%' AND body_en LIKE '%It is paid before departure%';

ALTER TABLE fleetly.customer_message DROP CONSTRAINT customer_message_kind_check;
UPDATE fleetly.customer_message SET kind = 'PaidTooLate' WHERE kind = 'LatePaymentRefunded';
ALTER TABLE fleetly.customer_message ADD CONSTRAINT customer_message_kind_check CHECK (kind IN (
  'Requested', 'PaymentReminder', 'PaymentReceived', 'PaidTooLate', 'Refunded', 'Confirmed', 'Expired', 'VehicleChanged',
  'CancelledByAgency', 'CancelledByCustomer', 'ContractSent', 'PickupReminder', 'ReturnReminder', 'Late', 'Extended', 'Closed'));

-- ---------------------------------------------------------------- rights

GRANT SELECT, INSERT ON fleetly.payment TO fleetly_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON fleetly.agency_bank TO fleetly_app;
GRANT SELECT ON fleetly.reservation_account TO fleetly_app;

DO $$
DECLARE
  t text;
  own constant text := 'agency_id = (SELECT fleetly.current_agency())';
BEGIN
  FOREACH t IN ARRAY ARRAY['payment', 'agency_bank'] LOOP
    EXECUTE format('ALTER TABLE fleetly.%I ENABLE ROW LEVEL SECURITY', t);
    EXECUTE format('CREATE POLICY staff_all ON fleetly.%I FOR ALL USING (%s AND (SELECT fleetly.is_staff())) WITH CHECK (%s AND (SELECT fleetly.is_staff()))', t, own, own);
  END LOOP;
  FOREACH t IN ARRAY ARRAY['agency', 'reservation', 'payment', 'invoice', 'terms_version', 'customer_message', 'agency_bank'] LOOP
    EXECUTE format('ALTER TABLE fleetly.%I FORCE ROW LEVEL SECURITY', t);
  END LOOP;
END $$;
CREATE POLICY customer_read ON fleetly.payment FOR SELECT USING (agency_id = (SELECT fleetly.current_agency())
  AND (SELECT fleetly.current_customer()) IS NOT NULL
  AND EXISTS (SELECT 1 FROM fleetly.reservation r WHERE r.agency_id = payment.agency_id AND r.id = payment.reservation_id));
CREATE POLICY customer_read ON fleetly.agency_bank FOR SELECT USING (agency_id = (SELECT fleetly.current_agency())
  AND (SELECT fleetly.current_customer()) IS NOT NULL
  AND EXISTS (SELECT 1 FROM fleetly.reservation r WHERE r.agency_id = agency_bank.agency_id
    AND r.customer_id = (SELECT fleetly.current_customer())));
