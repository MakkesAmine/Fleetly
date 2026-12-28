-- What the application role may do, and what it may see.

-- ---------------------------------------------------------------- frozen documents

CREATE FUNCTION fleetly.guard_signed_contract() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF OLD.status IN ('Signed', 'Closed') THEN
    IF to_jsonb(NEW) - 'status' - 'closed_at' - 'signed_by'
         IS DISTINCT FROM to_jsonb(OLD) - 'status' - 'closed_at' - 'signed_by'
       OR NOT (NEW.status = OLD.status OR (OLD.status = 'Signed' AND NEW.status = 'Closed'))
       OR NEW.signed_by <> OLD.signed_by THEN -- it only becomes NULL, when the account is deleted
      RAISE EXCEPTION 'a signed contract cannot change: add an amendment' USING ERRCODE = 'restrict_violation';
    END IF;
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER rental_contract_frozen BEFORE UPDATE ON fleetly.rental_contract
  FOR EACH ROW EXECUTE FUNCTION fleetly.guard_signed_contract();

-- The meter of a car never goes back, except for a correction made on purpose (and journaled).
CREATE FUNCTION fleetly.guard_odometer() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.odometer_km < OLD.odometer_km AND coalesce(current_setting('app.odometer_correction', true), '') <> 'yes' THEN
    RAISE EXCEPTION 'the odometer cannot go back' USING ERRCODE = 'check_violation', CONSTRAINT = 'vehicle_odometer_forward';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER vehicle_odometer_forward BEFORE UPDATE OF odometer_km ON fleetly.vehicle
  FOR EACH ROW EXECUTE FUNCTION fleetly.guard_odometer();

-- ---------------------------------------------------------------- papers of a car

CREATE FUNCTION fleetly.refresh_papers() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  UPDATE fleetly.vehicle v SET papers_valid_until = (
    SELECT CASE WHEN count(*) = 4 THEN min(d.expires_on) END FROM fleetly.vehicle_document d
    WHERE d.agency_id = NEW.agency_id AND d.vehicle_id = NEW.vehicle_id AND d.superseded_at IS NULL)
  WHERE v.agency_id = NEW.agency_id AND v.id = NEW.vehicle_id;
  RETURN NULL;
END $$;
CREATE TRIGGER vehicle_document_papers AFTER INSERT OR UPDATE ON fleetly.vehicle_document
  FOR EACH ROW EXECUTE FUNCTION fleetly.refresh_papers();

-- ---------------------------------------------------------------- numbers without a gap

CREATE FUNCTION fleetly.next_document_number(p_kind text, p_year integer) RETURNS integer LANGUAGE sql AS $$
  INSERT INTO fleetly.document_counter AS c (agency_id, kind, year, last_number)
  VALUES (fleetly.current_agency(), p_kind, p_year, 1)
  ON CONFLICT (agency_id, kind, year) DO UPDATE SET last_number = c.last_number + 1
  RETURNING last_number
$$;

-- ---------------------------------------------------------------- daily partitions of the positions
-- The application role owns no table, so it cannot create or drop a partition itself. This function does only
-- that, with the rights of the owner and a fixed search_path.

CREATE FUNCTION fleetly.maintain_position_partitions() RETURNS integer
  LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
DECLARE
  first_day date := (now() AT TIME ZONE 'UTC')::date - 30; -- the longest retention an agency can choose
  day date;
  part record;
  changed integer := 0;
BEGIN
  PERFORM pg_advisory_xact_lock(hashtext('fleetly.position_partitions'));
  FOR day IN SELECT d::date FROM generate_series((now() AT TIME ZONE 'UTC')::date - 1, (now() AT TIME ZONE 'UTC')::date + 2, interval '1 day') d LOOP
    IF to_regclass(format('fleetly.vehicle_position_%s', to_char(day, 'YYYYMMDD'))) IS NULL THEN
      EXECUTE format('CREATE TABLE fleetly.%I PARTITION OF fleetly.vehicle_position FOR VALUES FROM (%L) TO (%L)',
        'vehicle_position_' || to_char(day, 'YYYYMMDD'), day::text || ' 00:00+00', (day + 1)::text || ' 00:00+00');
      changed := changed + 1;
    END IF;
  END LOOP;
  FOR part IN SELECT c.relname FROM pg_inherits i JOIN pg_class c ON c.oid = i.inhrelid
              WHERE i.inhparent = 'fleetly.vehicle_position'::regclass
                AND to_date(right(c.relname, 8), 'YYYYMMDD') < first_day LOOP
    EXECUTE format('DROP TABLE fleetly.%I', part.relname);
    changed := changed + 1;
  END LOOP;
  RETURN changed;
END $$;
REVOKE ALL ON FUNCTION fleetly.maintain_position_partitions() FROM PUBLIC;
SELECT fleetly.maintain_position_partitions();

-- ---------------------------------------------------------------- rights

GRANT USAGE ON SCHEMA fleetly TO fleetly_app;
GRANT EXECUTE ON FUNCTION fleetly.maintain_position_partitions() TO fleetly_app;

GRANT SELECT ON fleetly.legal_rule TO fleetly_app;
GRANT SELECT, INSERT ON fleetly.data_protection_key TO fleetly_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON fleetly.app_user TO fleetly_app;
GRANT SELECT, UPDATE ON fleetly.agency TO fleetly_app;

GRANT SELECT, INSERT, UPDATE ON
  fleetly.customer, fleetly.vehicle_class, fleetly.vehicle, fleetly.vehicle_document, fleetly.reservation,
  fleetly.vehicle_booking, fleetly.payment, fleetly.deposit, fleetly.document_counter, fleetly.rental_contract,
  fleetly.damage_case, fleetly.damage_mark, fleetly.maintenance_plan, fleetly.vehicle_last_position,
  fleetly.alert, fleetly.device_key, fleetly.agency_invitation TO fleetly_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON
  fleetly.agency_member, fleetly.pricing_rule, fleetly.expense, fleetly.geofence, fleetly.contract_driver TO fleetly_app;
GRANT SELECT, INSERT, DELETE ON fleetly.vehicle_position TO fleetly_app;
-- Written once, never changed: no UPDATE, no DELETE.
GRANT SELECT, INSERT ON
  fleetly.document_file, fleetly.terms_version, fleetly.contract_amendment, fleetly.invoice, fleetly.invoice_line,
  fleetly.handover, fleetly.maintenance_log, fleetly.customer_message, fleetly.audit_log TO fleetly_app;

-- ---------------------------------------------------------------- isolation

-- The public profile of an agency is what its storefront shows. Only its own staff can change it.
ALTER TABLE fleetly.agency ENABLE ROW LEVEL SECURITY;
ALTER TABLE fleetly.agency FORCE ROW LEVEL SECURITY;
CREATE POLICY read_profile ON fleetly.agency FOR SELECT USING (true);
CREATE POLICY staff_update ON fleetly.agency FOR UPDATE
  USING (id = fleetly.current_agency() AND fleetly.is_staff())
  WITH CHECK (id = fleetly.current_agency() AND fleetly.is_staff());

DO $$
DECLARE
  t text;
  -- seen by any visitor of the storefront, for the agency being visited
  storefront text[] := ARRAY['vehicle_class', 'pricing_rule', 'vehicle', 'vehicle_booking', 'terms_version'];
  -- seen by the staff, and by the customer they belong to
  by_customer text[] := ARRAY['reservation', 'invoice', 'customer_message'];
  by_reservation text[] := ARRAY['contract_driver', 'payment', 'deposit', 'document_file', 'rental_contract', 'handover'];
  -- seen by the staff only
  staff_only text[] := ARRAY['agency_invitation', 'vehicle_document', 'document_counter', 'damage_case', 'damage_mark',
    'maintenance_plan', 'maintenance_log', 'expense', 'device_key', 'vehicle_position', 'vehicle_last_position',
    'geofence', 'alert', 'audit_log'];
  special text[] := ARRAY['agency_member', 'customer', 'invoice_line', 'contract_amendment'];
  -- Wrapped in SELECT: PostgreSQL then reads the context once per query, not once per row.
  own constant text := 'agency_id = (SELECT fleetly.current_agency())';
BEGIN
  FOREACH t IN ARRAY storefront || by_customer || by_reservation || staff_only || special LOOP
    EXECUTE format('ALTER TABLE fleetly.%I ENABLE ROW LEVEL SECURITY', t);
    EXECUTE format('ALTER TABLE fleetly.%I FORCE ROW LEVEL SECURITY', t);
    -- Every write belongs to the staff. A customer's request is checked, then carried out as "system".
    EXECUTE format('CREATE POLICY staff_all ON fleetly.%I FOR ALL USING (%s AND (SELECT fleetly.is_staff())) WITH CHECK (%s AND (SELECT fleetly.is_staff()))', t, own, own);
  END LOOP;
  FOREACH t IN ARRAY storefront LOOP
    EXECUTE format('CREATE POLICY visitor_read ON fleetly.%I FOR SELECT USING (%s)', t, own);
  END LOOP;
  FOREACH t IN ARRAY by_customer LOOP
    EXECUTE format('CREATE POLICY customer_read ON fleetly.%I FOR SELECT USING (%s AND customer_id = (SELECT fleetly.current_customer()))', t, own);
  END LOOP;
  -- The sub-select is itself filtered: a customer only finds their own reservations in it.
  FOREACH t IN ARRAY by_reservation LOOP
    EXECUTE format('CREATE POLICY customer_read ON fleetly.%I FOR SELECT USING (%s AND (SELECT fleetly.current_customer()) IS NOT NULL AND EXISTS (SELECT 1 FROM fleetly.reservation r WHERE r.agency_id = %I.agency_id AND r.id = %I.reservation_id))', t, own, t, t);
  END LOOP;
END $$;

CREATE POLICY customer_read ON fleetly.invoice_line FOR SELECT
  USING (agency_id = (SELECT fleetly.current_agency()) AND (SELECT fleetly.current_customer()) IS NOT NULL AND EXISTS (
    SELECT 1 FROM fleetly.invoice i WHERE i.agency_id = invoice_line.agency_id AND i.id = invoice_line.invoice_id));
CREATE POLICY customer_read ON fleetly.contract_amendment FOR SELECT
  USING (agency_id = (SELECT fleetly.current_agency()) AND (SELECT fleetly.current_customer()) IS NOT NULL AND EXISTS (
    SELECT 1 FROM fleetly.rental_contract c WHERE c.agency_id = contract_amendment.agency_id AND c.id = contract_amendment.contract_id));

-- An account finds its own rows before any agency is chosen: which agencies it works for or rents from.
CREATE POLICY own_membership ON fleetly.agency_member FOR SELECT USING (user_id = (SELECT fleetly.current_account()));
CREATE POLICY own_profile ON fleetly.customer FOR SELECT USING (user_id = (SELECT fleetly.current_account()));
