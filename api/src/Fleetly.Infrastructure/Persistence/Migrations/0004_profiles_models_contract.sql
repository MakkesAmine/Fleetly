-- Richer accounts, real car models, and a contract that is filled in, printed and sent.

-- ---------------------------------------------------------------- accounts

ALTER TABLE fleetly.app_user
  ADD COLUMN phone      text NOT NULL DEFAULT '' CHECK (char_length(phone) <= 40),
  ADD COLUMN address    text NOT NULL DEFAULT '' CHECK (char_length(address) <= 200),
  ADD COLUMN city       text NOT NULL DEFAULT '' CHECK (char_length(city) <= 80),
  ADD COLUMN birth_date date CHECK (birth_date > DATE '1900-01-01');

-- In its own table: an account is read on every request, its picture is not. Erased with the account.
CREATE TABLE fleetly.user_photo (
  user_id      uuid PRIMARY KEY REFERENCES fleetly.app_user (id) ON DELETE CASCADE,
  content_type text NOT NULL CHECK (content_type IN ('image/png', 'image/jpeg', 'image/webp')),
  bytes        bytea NOT NULL CHECK (octet_length(bytes) BETWEEN 1 AND 1048576),
  updated_at   timestamptz NOT NULL
);
ALTER TABLE fleetly.user_photo ALTER COLUMN bytes SET STORAGE EXTERNAL; -- already compressed
GRANT SELECT, INSERT, UPDATE, DELETE ON fleetly.user_photo TO fleetly_app;
ALTER TABLE fleetly.user_photo ENABLE ROW LEVEL SECURITY;
ALTER TABLE fleetly.user_photo FORCE ROW LEVEL SECURITY;
CREATE POLICY own_photo ON fleetly.user_photo FOR ALL
  USING (user_id = (SELECT fleetly.current_account())) WITH CHECK (user_id = (SELECT fleetly.current_account()));
-- Colleagues see each other; the sub-select only finds the members of the agency being worked for.
CREATE POLICY colleague_read ON fleetly.user_photo FOR SELECT USING ((SELECT fleetly.is_staff()) AND EXISTS (
  SELECT 1 FROM fleetly.agency_member m WHERE m.agency_id = (SELECT fleetly.current_agency()) AND m.user_id = user_photo.user_id));

ALTER TABLE fleetly.agency_member ADD COLUMN job_title text NOT NULL DEFAULT '' CHECK (char_length(job_title) <= 60);

-- ---------------------------------------------------------------- cars

ALTER TABLE fleetly.vehicle
  -- Which picture of the application shows this model. Without one, the car is drawn.
  ADD COLUMN photo_key  text CHECK (photo_key ~ '^[a-z0-9][a-z0-9-]{1,39}$'),
  ADD COLUMN model_year integer CHECK (model_year BETWEEN 1980 AND 2100);

-- ---------------------------------------------------------------- contract

-- The identity document is checked at the desk, with the car keys in hand: never asked for online.
ALTER TABLE fleetly.customer
  ADD COLUMN id_document_kind   text CHECK (id_document_kind IN ('NationalId', 'Passport', 'ResidencePermit')),
  ADD COLUMN id_document_number text CHECK (char_length(id_document_number) BETWEEN 1 AND 40),
  ADD CONSTRAINT customer_id_document CHECK ((id_document_kind IS NULL) = (id_document_number IS NULL));
ALTER TABLE fleetly.contract_driver
  ADD COLUMN id_document_kind   text CHECK (id_document_kind IN ('NationalId', 'Passport', 'ResidencePermit')),
  ADD COLUMN id_document_number text CHECK (char_length(id_document_number) BETWEEN 1 AND 40),
  ADD CONSTRAINT contract_driver_id_document CHECK ((id_document_kind IS NULL) = (id_document_number IS NULL));

-- What the employee fills in before the signature. Frozen with the rest by the trigger of the contract.
ALTER TABLE fleetly.rental_contract ADD COLUMN form jsonb;

-- A link sent to the customer. It opens the draft, then the signed contract. Only the fingerprint of its secret is kept.
CREATE TABLE fleetly.contract_link (
  agency_id      uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id             uuid NOT NULL DEFAULT uuidv7(),
  reservation_id uuid NOT NULL,
  token_hash     text NOT NULL,
  expires_at     timestamptz NOT NULL,
  opened_at      timestamptz,
  created_by     uuid REFERENCES fleetly.app_user (id) ON DELETE SET NULL,
  created_at     timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (agency_id, id),
  UNIQUE (agency_id, token_hash),
  FOREIGN KEY (agency_id, reservation_id) REFERENCES fleetly.reservation (agency_id, id) ON DELETE RESTRICT,
  CHECK (expires_at >= created_at)
);
CREATE INDEX contract_link_reservation ON fleetly.contract_link (agency_id, reservation_id, created_at DESC);
CREATE INDEX contract_link_created_by ON fleetly.contract_link (created_by);
GRANT SELECT, INSERT, UPDATE ON fleetly.contract_link TO fleetly_app;
ALTER TABLE fleetly.contract_link ENABLE ROW LEVEL SECURITY;
ALTER TABLE fleetly.contract_link FORCE ROW LEVEL SECURITY;
CREATE POLICY staff_all ON fleetly.contract_link FOR ALL
  USING (agency_id = (SELECT fleetly.current_agency()) AND (SELECT fleetly.is_staff()))
  WITH CHECK (agency_id = (SELECT fleetly.current_agency()) AND (SELECT fleetly.is_staff()));

ALTER TABLE fleetly.customer_message DROP CONSTRAINT customer_message_kind_check;
ALTER TABLE fleetly.customer_message ADD CONSTRAINT customer_message_kind_check
  CHECK (kind IN ('Confirmed', 'VehicleChanged', 'CancelledByAgency', 'LatePaymentRefunded', 'Extended', 'Closed', 'ContractSent'));

-- The monthly payments of the cars were hidden under "Other".
ALTER TABLE fleetly.expense DROP CONSTRAINT expense_category_check;
ALTER TABLE fleetly.expense ADD CONSTRAINT expense_category_check CHECK (category IN
  ('Maintenance', 'Repair', 'Insurance', 'Tax', 'Fuel', 'Cleaning', 'Rent', 'Salaries', 'Financing', 'Other'));
