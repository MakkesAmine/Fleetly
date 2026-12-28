-- The schema is the contract: whatever must never be false is refused here, not only in the code.
--   * every business table carries agency_id, and foreign keys are composite (agency_id, id):
--     PostgreSQL skips row-level security when it checks a foreign key, so a simple key could
--     point at another agency's row;
--   * amounts are whole millimes (1 dinar = 1000 millimes), never floating point;
--   * times are timestamptz; the agency's time zone is only used to display and to count days.

CREATE EXTENSION IF NOT EXISTS btree_gist WITH SCHEMA public;
CREATE EXTENSION IF NOT EXISTS postgis WITH SCHEMA public;

-- Who is asking. Set for the duration of one transaction, empty otherwise: no context, no rows.
CREATE FUNCTION fleetly.current_agency() RETURNS uuid LANGUAGE sql STABLE PARALLEL SAFE
  AS $$ SELECT nullif(current_setting('app.agency_id', true), '')::uuid $$;
CREATE FUNCTION fleetly.current_account() RETURNS uuid LANGUAGE sql STABLE PARALLEL SAFE
  AS $$ SELECT nullif(current_setting('app.user_id', true), '')::uuid $$;
CREATE FUNCTION fleetly.current_customer() RETURNS uuid LANGUAGE sql STABLE PARALLEL SAFE
  AS $$ SELECT nullif(current_setting('app.customer_id', true), '')::uuid $$;
CREATE FUNCTION fleetly.is_staff() RETURNS boolean LANGUAGE sql STABLE PARALLEL SAFE
  AS $$ SELECT coalesce(current_setting('app.role', true), '') IN ('staff', 'system') $$;

-- ---------------------------------------------------------------- shared by every agency

CREATE TABLE fleetly.app_user (
  id                  uuid PRIMARY KEY DEFAULT uuidv7(),
  email               text NOT NULL CHECK (char_length(email) <= 254),
  normalized_email    text NOT NULL UNIQUE,
  full_name           text NOT NULL CHECK (char_length(full_name) BETWEEN 1 AND 120),
  password_hash       text NOT NULL,
  security_stamp      text NOT NULL,
  locale              text NOT NULL DEFAULT 'fr' CHECK (locale IN ('fr', 'en')),
  access_failed_count integer NOT NULL DEFAULT 0,
  lockout_end         timestamptz,
  created_at          timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE fleetly.data_protection_key (
  id            bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  friendly_name text NOT NULL,
  xml           text NOT NULL
);

-- Tunisian rules, dated and sourced. The application reads them; only a migration changes them.
CREATE TABLE fleetly.legal_rule (
  code           text NOT NULL,
  effective_from date NOT NULL,
  value          bigint NOT NULL,
  unit           text NOT NULL,
  source         text NOT NULL,
  PRIMARY KEY (code, effective_from)
);

CREATE TABLE fleetly.agency (
  id                       uuid PRIMARY KEY DEFAULT uuidv7(),
  slug                     text NOT NULL UNIQUE CHECK (slug ~ '^[a-z0-9][a-z0-9-]{1,38}[a-z0-9]$'),
  name                     text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 60),
  legal_name               text NOT NULL,
  address                  text NOT NULL,
  city                     text NOT NULL,
  tax_id                   text NOT NULL,
  phone                    text NOT NULL,
  email                    text NOT NULL,
  time_zone                text NOT NULL DEFAULT 'Africa/Tunis',
  opens_at                 time NOT NULL DEFAULT '06:00',
  closes_at                time NOT NULL DEFAULT '22:00',
  preparation_minutes      integer NOT NULL DEFAULT 120 CHECK (preparation_minutes BETWEEN 0 AND 1440),
  late_tolerance_minutes   integer NOT NULL DEFAULT 30 CHECK (late_tolerance_minutes BETWEEN 0 AND 720),
  payment_minutes          integer NOT NULL DEFAULT 15 CHECK (payment_minutes BETWEEN 1 AND 120),
  free_cancellation_hours  integer NOT NULL DEFAULT 48 CHECK (free_cancellation_hours BETWEEN 0 AND 720),
  late_cancellation_fee_bp integer NOT NULL DEFAULT 3000 CHECK (late_cancellation_fee_bp BETWEEN 0 AND 10000),
  fuel_fee_millimes        bigint NOT NULL DEFAULT 18000 CHECK (fuel_fee_millimes >= 0),
  speed_limit_kmh          integer NOT NULL DEFAULT 120 CHECK (speed_limit_kmh BETWEEN 30 AND 200),
  idle_alert_minutes       integer NOT NULL DEFAULT 180 CHECK (idle_alert_minutes BETWEEN 5 AND 1440),
  position_retention_days  integer NOT NULL DEFAULT 14 CHECK (position_retention_days BETWEEN 1 AND 30),
  created_at               timestamptz NOT NULL DEFAULT now(),
  CHECK (closes_at > opens_at)
);

-- ---------------------------------------------------------------- people

CREATE TABLE fleetly.agency_member (
  agency_id    uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  user_id      uuid NOT NULL REFERENCES fleetly.app_user (id) ON DELETE CASCADE,
  role         text NOT NULL CHECK (role IN ('Employee', 'Admin')),
  display_name text NOT NULL,
  email        text NOT NULL,
  created_at   timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (agency_id, user_id)
);
CREATE INDEX agency_member_user ON fleetly.agency_member (user_id);

CREATE TABLE fleetly.agency_invitation (
  agency_id   uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id          uuid NOT NULL DEFAULT uuidv7(),
  email       text NOT NULL CHECK (char_length(email) <= 254),
  role        text NOT NULL CHECK (role IN ('Employee', 'Admin')),
  token_hash  text NOT NULL,
  expires_at  timestamptz NOT NULL,
  accepted_at timestamptz,
  created_by  uuid REFERENCES fleetly.app_user (id) ON DELETE SET NULL,
  created_at  timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (agency_id, id)
);
CREATE INDEX agency_invitation_created_by ON fleetly.agency_invitation (created_by);

-- A customer belongs to one agency. The same account has one customer row per agency it rents from.
CREATE TABLE fleetly.customer (
  agency_id         uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id                uuid NOT NULL DEFAULT uuidv7(),
  user_id           uuid REFERENCES fleetly.app_user (id) ON DELETE SET NULL,
  full_name         text NOT NULL CHECK (char_length(full_name) BETWEEN 1 AND 120),
  email             text NOT NULL CHECK (char_length(email) <= 254),
  phone             text NOT NULL CHECK (char_length(phone) <= 40),
  address           text NOT NULL CHECK (char_length(address) <= 200),
  city              text NOT NULL CHECK (char_length(city) <= 80),
  birth_date        date,
  license_number    text CHECK (char_length(license_number) <= 40),
  license_issued_on date,
  anonymized_at     timestamptz,
  created_at        timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (agency_id, id),
  UNIQUE (agency_id, user_id),
  CHECK (anonymized_at IS NOT NULL OR (birth_date IS NOT NULL AND license_number IS NOT NULL AND license_issued_on IS NOT NULL))
);
CREATE INDEX customer_user ON fleetly.customer (user_id);
CREATE INDEX customer_name ON fleetly.customer (agency_id, lower(full_name));

-- ---------------------------------------------------------------- fleet and prices

-- What the customer books and what a replacement is compared with: rank tells what counts as an upgrade.
CREATE TABLE fleetly.vehicle_class (
  agency_id           uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id                  uuid NOT NULL DEFAULT uuidv7(),
  name                text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 60),
  category            text NOT NULL CHECK (category IN ('City', 'Electric', 'Sedan', 'Suv', 'Van')),
  rank                integer NOT NULL CHECK (rank BETWEEN 1 AND 100),
  daily_rate_millimes bigint NOT NULL CHECK (daily_rate_millimes > 0),
  deposit_millimes    bigint NOT NULL CHECK (deposit_millimes >= 0),
  min_driver_age      integer NOT NULL CHECK (min_driver_age BETWEEN 18 AND 99),
  min_license_years   integer NOT NULL CHECK (min_license_years BETWEEN 0 AND 20),
  PRIMARY KEY (agency_id, id),
  UNIQUE (agency_id, name)
);

-- A season or a week-end replaces the daily rate of a class. The highest priority wins.
CREATE TABLE fleetly.pricing_rule (
  agency_id           uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id                  uuid NOT NULL DEFAULT uuidv7(),
  class_id            uuid NOT NULL,
  name                text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 60),
  starts_on           date NOT NULL,
  ends_on             date NOT NULL,
  weekdays            integer NOT NULL DEFAULT 127 CHECK (weekdays BETWEEN 1 AND 127),
  daily_rate_millimes bigint NOT NULL CHECK (daily_rate_millimes > 0),
  priority            integer NOT NULL DEFAULT 1 CHECK (priority BETWEEN 1 AND 100),
  PRIMARY KEY (agency_id, id),
  FOREIGN KEY (agency_id, class_id) REFERENCES fleetly.vehicle_class (agency_id, id) ON DELETE CASCADE,
  CHECK (ends_on >= starts_on)
);
CREATE INDEX pricing_rule_class ON fleetly.pricing_rule (agency_id, class_id);

CREATE TABLE fleetly.vehicle (
  agency_id           uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id                  uuid NOT NULL DEFAULT uuidv7(),
  class_id            uuid NOT NULL,
  name                text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 60),
  plate               text NOT NULL CHECK (char_length(plate) BETWEEN 1 AND 20),
  body                text NOT NULL CHECK (body IN ('Hatch', 'Sedan', 'Suv', 'Mono', 'Van')),
  paint               text NOT NULL CHECK (paint ~ '^#[0-9A-Fa-f]{6}$'),
  fuel                text NOT NULL CHECK (fuel IN ('Petrol', 'Diesel', 'Hybrid', 'Electric')),
  gearbox             text NOT NULL CHECK (gearbox IN ('Manual', 'Automatic')),
  seats               integer NOT NULL CHECK (seats BETWEEN 1 AND 9),
  fiscal_power        integer NOT NULL CHECK (fiscal_power BETWEEN 1 AND 40),
  first_registered_on date NOT NULL,
  entered_on          date NOT NULL,
  operation_ends_on   date NOT NULL,
  odometer_km         integer NOT NULL CHECK (odometer_km >= 0),
  fuel_eighths        integer NOT NULL DEFAULT 8 CHECK (fuel_eighths BETWEEN 0 AND 8),
  status              text NOT NULL DEFAULT 'Active' CHECK (status IN ('Active', 'Sold', 'Retired')),
  left_on             date,
  -- The first of its four papers to expire; NULL while one is missing. Kept up to date by a trigger.
  papers_valid_until  date,
  PRIMARY KEY (agency_id, id),
  UNIQUE (agency_id, plate),
  FOREIGN KEY (agency_id, class_id) REFERENCES fleetly.vehicle_class (agency_id, id) ON DELETE RESTRICT,
  CHECK (entered_on >= first_registered_on),
  CHECK (operation_ends_on > first_registered_on),
  CHECK ((status = 'Active') = (left_on IS NULL))
);
CREATE INDEX vehicle_class_ref ON fleetly.vehicle (agency_id, class_id);

CREATE TABLE fleetly.vehicle_document (
  agency_id     uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id            uuid NOT NULL DEFAULT uuidv7(),
  vehicle_id    uuid NOT NULL,
  kind          text NOT NULL CHECK (kind IN ('OperatingCard', 'TechnicalInspection', 'Insurance', 'RoadTax')),
  reference     text NOT NULL CHECK (char_length(reference) <= 60),
  issued_on     date NOT NULL,
  expires_on    date NOT NULL,
  superseded_at timestamptz,
  created_at    timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (agency_id, id),
  FOREIGN KEY (agency_id, vehicle_id) REFERENCES fleetly.vehicle (agency_id, id) ON DELETE RESTRICT,
  CHECK (expires_on > issued_on)
);
CREATE UNIQUE INDEX vehicle_document_current ON fleetly.vehicle_document (agency_id, vehicle_id, kind)
  WHERE superseded_at IS NULL;

-- ---------------------------------------------------------------- bookings

CREATE TABLE fleetly.reservation (
  agency_id           uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id                  uuid NOT NULL DEFAULT uuidv7(),
  code                text NOT NULL,
  customer_id         uuid NOT NULL,
  vehicle_id          uuid NOT NULL,
  promised_class_id   uuid NOT NULL,
  promised_gearbox    text NOT NULL CHECK (promised_gearbox IN ('Manual', 'Automatic')),
  status              text NOT NULL CHECK (status IN ('PendingPayment', 'Confirmed', 'InProgress', 'Completed', 'Expired', 'Cancelled')),
  source              text NOT NULL CHECK (source IN ('Storefront', 'Desk')),
  starts_at           timestamptz NOT NULL,
  ends_at             timestamptz NOT NULL,
  billed_days         integer NOT NULL CHECK (billed_days >= 1),
  total_millimes      bigint NOT NULL CHECK (total_millimes >= 0),
  deposit_millimes    bigint NOT NULL CHECK (deposit_millimes >= 0),
  quote               jsonb NOT NULL,
  locale              text NOT NULL DEFAULT 'fr' CHECK (locale IN ('fr', 'en')),
  idempotency_key     uuid NOT NULL,
  request_hash        text NOT NULL,
  expires_at          timestamptz,
  confirmed_at        timestamptz,
  cancelled_at        timestamptz,
  cancellation_reason text,
  created_by          uuid REFERENCES fleetly.app_user (id) ON DELETE SET NULL,
  created_at          timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (agency_id, id),
  UNIQUE (agency_id, code),
  UNIQUE (agency_id, customer_id, idempotency_key),
  FOREIGN KEY (agency_id, customer_id) REFERENCES fleetly.customer (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, vehicle_id) REFERENCES fleetly.vehicle (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, promised_class_id) REFERENCES fleetly.vehicle_class (agency_id, id) ON DELETE RESTRICT,
  CHECK (ends_at > starts_at),
  CHECK (status <> 'PendingPayment' OR expires_at IS NOT NULL)
);
CREATE INDEX reservation_customer ON fleetly.reservation (agency_id, customer_id, created_at DESC);
CREATE INDEX reservation_vehicle ON fleetly.reservation (agency_id, vehicle_id, starts_at);
CREATE INDEX reservation_class ON fleetly.reservation (agency_id, promised_class_id);
CREATE INDEX reservation_created_by ON fleetly.reservation (created_by);
CREATE INDEX reservation_starts ON fleetly.reservation (agency_id, status, starts_at);
CREATE INDEX reservation_ends ON fleetly.reservation (agency_id, status, ends_at);
CREATE INDEX reservation_unpaid ON fleetly.reservation (agency_id, expires_at) WHERE status = 'PendingPayment';

-- THE calendar: rentals, workshop and damage share it, so a car is never in two places at once.
-- starts_at and ends_at include the preparation time after a rental.
CREATE TABLE fleetly.vehicle_booking (
  agency_id      uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id             uuid NOT NULL DEFAULT uuidv7(),
  vehicle_id     uuid NOT NULL,
  kind           text NOT NULL CHECK (kind IN ('Rental', 'Maintenance', 'Damage')),
  starts_at      timestamptz NOT NULL,
  ends_at        timestamptz NOT NULL,
  period         tstzrange NOT NULL GENERATED ALWAYS AS (tstzrange(starts_at, ends_at)) STORED,
  reservation_id uuid,
  title          text NOT NULL DEFAULT '' CHECK (char_length(title) <= 120),
  released_at    timestamptz,
  created_at     timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (agency_id, id),
  FOREIGN KEY (agency_id, vehicle_id) REFERENCES fleetly.vehicle (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, reservation_id) REFERENCES fleetly.reservation (agency_id, id) ON DELETE RESTRICT,
  CHECK (ends_at > starts_at),
  CHECK ((kind = 'Rental') = (reservation_id IS NOT NULL)),
  -- The promise of the product. Deferrable so that two reservations can swap cars in one transaction.
  CONSTRAINT vehicle_booking_no_overlap EXCLUDE USING gist (vehicle_id WITH =, period WITH &&)
    WHERE (released_at IS NULL) DEFERRABLE INITIALLY IMMEDIATE
);
-- Row-level security forbids non-leakproof operators such as && as index conditions, so the search
-- compares plain timestamps through this index. The GiST index above only serves the constraint.
CREATE INDEX vehicle_booking_window ON fleetly.vehicle_booking (agency_id, ends_at) INCLUDE (starts_at, vehicle_id, kind)
  WHERE released_at IS NULL;
CREATE INDEX vehicle_booking_vehicle ON fleetly.vehicle_booking (agency_id, vehicle_id, ends_at);
-- One line per car: a rental that changes car on the way keeps the days spent in the first one.
CREATE UNIQUE INDEX vehicle_booking_reservation ON fleetly.vehicle_booking (agency_id, reservation_id, vehicle_id)
  WHERE released_at IS NULL AND reservation_id IS NOT NULL;
CREATE INDEX vehicle_booking_reservation_all ON fleetly.vehicle_booking (agency_id, reservation_id);

CREATE TABLE fleetly.contract_driver (
  agency_id         uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id                uuid NOT NULL DEFAULT uuidv7(),
  reservation_id    uuid NOT NULL,
  full_name         text NOT NULL CHECK (char_length(full_name) BETWEEN 1 AND 120),
  birth_date        date NOT NULL,
  license_number    text NOT NULL CHECK (char_length(license_number) <= 40),
  license_issued_on date NOT NULL,
  is_main           boolean NOT NULL DEFAULT false,
  PRIMARY KEY (agency_id, id),
  FOREIGN KEY (agency_id, reservation_id) REFERENCES fleetly.reservation (agency_id, id) ON DELETE RESTRICT
);
CREATE INDEX contract_driver_reservation ON fleetly.contract_driver (agency_id, reservation_id);
CREATE UNIQUE INDEX contract_driver_main ON fleetly.contract_driver (agency_id, reservation_id) WHERE is_main;

CREATE TABLE fleetly.payment (
  agency_id          uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id                 uuid NOT NULL DEFAULT uuidv7(),
  reservation_id     uuid NOT NULL,
  method             text NOT NULL CHECK (method IN ('SimulatedCard', 'Desk')),
  status             text NOT NULL CHECK (status IN ('Pending', 'Succeeded', 'Failed', 'Refunded')),
  amount_millimes    bigint NOT NULL CHECK (amount_millimes > 0),
  refunded_millimes  bigint NOT NULL DEFAULT 0,
  provider_reference text NOT NULL UNIQUE,
  created_at         timestamptz NOT NULL DEFAULT now(),
  settled_at         timestamptz,
  PRIMARY KEY (agency_id, id),
  FOREIGN KEY (agency_id, reservation_id) REFERENCES fleetly.reservation (agency_id, id) ON DELETE RESTRICT,
  CHECK (refunded_millimes BETWEEN 0 AND amount_millimes)
);
CREATE INDEX payment_reservation ON fleetly.payment (agency_id, reservation_id);

CREATE TABLE fleetly.deposit (
  agency_id       uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  reservation_id  uuid NOT NULL,
  status          text NOT NULL CHECK (status IN ('Held', 'Released', 'PartlyKept')),
  amount_millimes bigint NOT NULL CHECK (amount_millimes >= 0),
  kept_millimes   bigint NOT NULL DEFAULT 0,
  reason          text,
  held_at         timestamptz NOT NULL,
  settled_at      timestamptz,
  PRIMARY KEY (agency_id, reservation_id),
  FOREIGN KEY (agency_id, reservation_id) REFERENCES fleetly.reservation (agency_id, id) ON DELETE RESTRICT,
  CHECK (kept_millimes BETWEEN 0 AND amount_millimes),
  CHECK (kept_millimes = 0 OR reason IS NOT NULL)
);

-- ---------------------------------------------------------------- contracts and invoices

-- PDF files, signatures and photos. The application may add and read them, never change them.
CREATE TABLE fleetly.document_file (
  agency_id      uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id             uuid NOT NULL DEFAULT uuidv7(),
  reservation_id uuid,
  kind           text NOT NULL CHECK (kind IN ('Contract', 'Amendment', 'Invoice', 'Signature', 'Photo')),
  content_type   text NOT NULL CHECK (content_type IN ('application/pdf', 'image/png', 'image/jpeg', 'image/webp')),
  sha256         text NOT NULL CHECK (sha256 ~ '^[0-9a-f]{64}$'),
  bytes          bytea NOT NULL CHECK (octet_length(bytes) BETWEEN 1 AND 5242880),
  created_at     timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (agency_id, id),
  FOREIGN KEY (agency_id, reservation_id) REFERENCES fleetly.reservation (agency_id, id) ON DELETE RESTRICT
);
ALTER TABLE fleetly.document_file ALTER COLUMN bytes SET STORAGE EXTERNAL; -- already compressed
CREATE INDEX document_file_reservation ON fleetly.document_file (agency_id, reservation_id);

CREATE TABLE fleetly.terms_version (
  agency_id  uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id         uuid NOT NULL DEFAULT uuidv7(),
  version    integer NOT NULL CHECK (version >= 1),
  body_fr    text NOT NULL,
  body_en    text NOT NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (agency_id, id),
  UNIQUE (agency_id, version)
);

-- Numbers without a gap (VAT code, art. 18): the row stays locked until the transaction ends.
-- A PostgreSQL sequence would leave a hole each time a transaction fails.
CREATE TABLE fleetly.document_counter (
  agency_id   uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  kind        text NOT NULL CHECK (kind IN ('Contract', 'Invoice', 'CreditNote')),
  year        integer NOT NULL,
  last_number integer NOT NULL CHECK (last_number >= 1),
  PRIMARY KEY (agency_id, kind, year)
);

CREATE TABLE fleetly.rental_contract (
  agency_id         uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id                uuid NOT NULL DEFAULT uuidv7(),
  reservation_id    uuid NOT NULL,
  status            text NOT NULL CHECK (status IN ('Draft', 'Signed', 'Closed', 'Void')),
  number            text,
  terms_version_id  uuid NOT NULL,
  content           jsonb,
  content_sha256    text,
  pdf_file_id       uuid,
  signature_file_id uuid,
  signature_method  text CHECK (signature_method IN ('Screen', 'Paper')),
  signed_at         timestamptz,
  signed_by         uuid REFERENCES fleetly.app_user (id) ON DELETE SET NULL,
  closed_at         timestamptz,
  created_at        timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (agency_id, id),
  UNIQUE (agency_id, reservation_id),
  UNIQUE (agency_id, number),
  FOREIGN KEY (agency_id, reservation_id) REFERENCES fleetly.reservation (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, terms_version_id) REFERENCES fleetly.terms_version (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, pdf_file_id) REFERENCES fleetly.document_file (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, signature_file_id) REFERENCES fleetly.document_file (agency_id, id) ON DELETE RESTRICT,
  CHECK (status IN ('Draft', 'Void') OR
         num_nulls(number, content, content_sha256, pdf_file_id, signature_method, signed_at) = 0),
  CHECK (signature_method IS DISTINCT FROM 'Screen' OR signature_file_id IS NOT NULL),
  CHECK ((status = 'Closed') = (closed_at IS NOT NULL))
);
CREATE INDEX rental_contract_terms ON fleetly.rental_contract (agency_id, terms_version_id);
CREATE INDEX rental_contract_pdf ON fleetly.rental_contract (agency_id, pdf_file_id);
CREATE INDEX rental_contract_signature ON fleetly.rental_contract (agency_id, signature_file_id);
CREATE INDEX rental_contract_signed_by ON fleetly.rental_contract (signed_by);
CREATE INDEX rental_contract_signed_at ON fleetly.rental_contract (agency_id, signed_at);

CREATE TABLE fleetly.contract_amendment (
  agency_id         uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id                uuid NOT NULL DEFAULT uuidv7(),
  contract_id       uuid NOT NULL,
  sequence          integer NOT NULL CHECK (sequence >= 1),
  kind              text NOT NULL CHECK (kind IN ('Extension', 'VehicleChange', 'DriverAdded')),
  content           jsonb NOT NULL,
  content_sha256    text NOT NULL,
  pdf_file_id       uuid NOT NULL,
  signature_file_id uuid,
  signature_method  text NOT NULL CHECK (signature_method IN ('Screen', 'Paper')),
  signed_at         timestamptz NOT NULL,
  signed_by         uuid REFERENCES fleetly.app_user (id) ON DELETE SET NULL,
  PRIMARY KEY (agency_id, id),
  UNIQUE (agency_id, contract_id, sequence),
  FOREIGN KEY (agency_id, contract_id) REFERENCES fleetly.rental_contract (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, pdf_file_id) REFERENCES fleetly.document_file (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, signature_file_id) REFERENCES fleetly.document_file (agency_id, id) ON DELETE RESTRICT,
  CHECK (signature_method <> 'Screen' OR signature_file_id IS NOT NULL)
);
CREATE INDEX contract_amendment_pdf ON fleetly.contract_amendment (agency_id, pdf_file_id);
CREATE INDEX contract_amendment_signature ON fleetly.contract_amendment (agency_id, signature_file_id);
CREATE INDEX contract_amendment_signed_by ON fleetly.contract_amendment (signed_by);

CREATE TABLE fleetly.invoice (
  agency_id          uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id                 uuid NOT NULL DEFAULT uuidv7(),
  kind               text NOT NULL CHECK (kind IN ('Rental', 'Supplement', 'CreditNote')),
  number             text NOT NULL,
  reservation_id     uuid NOT NULL,
  customer_id        uuid NOT NULL,
  related_invoice_id uuid,
  seller             jsonb NOT NULL,
  buyer              jsonb NOT NULL,
  locale             text NOT NULL CHECK (locale IN ('fr', 'en')),
  net_millimes       bigint NOT NULL CHECK (net_millimes >= 0),
  levy_millimes      bigint NOT NULL CHECK (levy_millimes >= 0),
  vat_millimes       bigint NOT NULL CHECK (vat_millimes >= 0),
  stamp_millimes     bigint NOT NULL CHECK (stamp_millimes >= 0),
  total_millimes     bigint NOT NULL,
  issued_at          timestamptz NOT NULL,
  pdf_file_id        uuid NOT NULL,
  PRIMARY KEY (agency_id, id),
  UNIQUE (agency_id, number),
  FOREIGN KEY (agency_id, reservation_id) REFERENCES fleetly.reservation (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, customer_id) REFERENCES fleetly.customer (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, related_invoice_id) REFERENCES fleetly.invoice (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, pdf_file_id) REFERENCES fleetly.document_file (agency_id, id) ON DELETE RESTRICT,
  CHECK (total_millimes = net_millimes + levy_millimes + vat_millimes + stamp_millimes),
  CHECK (kind <> 'CreditNote' OR related_invoice_id IS NOT NULL)
);
CREATE INDEX invoice_issued ON fleetly.invoice (agency_id, issued_at DESC);
CREATE INDEX invoice_reservation ON fleetly.invoice (agency_id, reservation_id);
CREATE INDEX invoice_customer ON fleetly.invoice (agency_id, customer_id);
CREATE INDEX invoice_related ON fleetly.invoice (agency_id, related_invoice_id);
CREATE INDEX invoice_pdf ON fleetly.invoice (agency_id, pdf_file_id);

CREATE TABLE fleetly.invoice_line (
  agency_id     uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  invoice_id    uuid NOT NULL,
  position      integer NOT NULL CHECK (position >= 1),
  code          text NOT NULL CHECK (code IN ('Rental', 'Levy', 'LateDays', 'Fuel', 'Stamp', 'CancellationRefund')),
  quantity      integer NOT NULL CHECK (quantity >= 1),
  unit_millimes bigint NOT NULL CHECK (unit_millimes >= 0),
  net_millimes  bigint NOT NULL CHECK (net_millimes >= 0),
  vat_rate_bp   integer NOT NULL CHECK (vat_rate_bp BETWEEN 0 AND 10000),
  PRIMARY KEY (agency_id, invoice_id, position),
  FOREIGN KEY (agency_id, invoice_id) REFERENCES fleetly.invoice (agency_id, id) ON DELETE RESTRICT
);

-- ---------------------------------------------------------------- handover, damage, maintenance, money

CREATE TABLE fleetly.handover (
  agency_id      uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id             uuid NOT NULL DEFAULT uuidv7(),
  reservation_id uuid NOT NULL,
  vehicle_id     uuid NOT NULL,
  direction      text NOT NULL CHECK (direction IN ('Out', 'In')),
  at             timestamptz NOT NULL,
  odometer_km    integer NOT NULL CHECK (odometer_km >= 0),
  fuel_eighths   integer NOT NULL CHECK (fuel_eighths BETWEEN 0 AND 8),
  note           text NOT NULL DEFAULT '' CHECK (char_length(note) <= 1000),
  by_user        uuid REFERENCES fleetly.app_user (id) ON DELETE SET NULL,
  PRIMARY KEY (agency_id, id),
  UNIQUE (agency_id, reservation_id, vehicle_id, direction),
  FOREIGN KEY (agency_id, reservation_id) REFERENCES fleetly.reservation (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, vehicle_id) REFERENCES fleetly.vehicle (agency_id, id) ON DELETE RESTRICT
);
CREATE INDEX handover_vehicle ON fleetly.handover (agency_id, vehicle_id, at DESC);
CREATE INDEX handover_by_user ON fleetly.handover (by_user);

CREATE TABLE fleetly.damage_case (
  agency_id           uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id                  uuid NOT NULL DEFAULT uuidv7(),
  vehicle_id          uuid NOT NULL,
  reservation_id      uuid,
  booking_id          uuid,
  status              text NOT NULL CHECK (status IN ('Open', 'InRepair', 'Closed')),
  description         text NOT NULL CHECK (char_length(description) BETWEEN 1 AND 1000),
  estimate_millimes   bigint CHECK (estimate_millimes >= 0),
  excess_millimes     bigint NOT NULL DEFAULT 0 CHECK (excess_millimes >= 0),
  charged_millimes    bigint NOT NULL DEFAULT 0 CHECK (charged_millimes >= 0),
  repair_millimes     bigint CHECK (repair_millimes >= 0),
  opened_at           timestamptz NOT NULL,
  closed_at           timestamptz,
  PRIMARY KEY (agency_id, id),
  FOREIGN KEY (agency_id, vehicle_id) REFERENCES fleetly.vehicle (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, reservation_id) REFERENCES fleetly.reservation (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, booking_id) REFERENCES fleetly.vehicle_booking (agency_id, id) ON DELETE RESTRICT,
  CHECK ((status = 'Closed') = (closed_at IS NOT NULL))
);
CREATE INDEX damage_case_vehicle ON fleetly.damage_case (agency_id, vehicle_id, opened_at DESC);
CREATE INDEX damage_case_reservation ON fleetly.damage_case (agency_id, reservation_id);
CREATE INDEX damage_case_booking ON fleetly.damage_case (agency_id, booking_id);

-- A point on the drawing of the car seen from above (0..1 in both directions).
CREATE TABLE fleetly.damage_mark (
  agency_id      uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id             uuid NOT NULL DEFAULT uuidv7(),
  vehicle_id     uuid NOT NULL,
  handover_id    uuid,
  damage_case_id uuid,
  photo_file_id  uuid,
  kind           text NOT NULL CHECK (kind IN ('Scratch', 'Dent', 'Chip')),
  zone           text NOT NULL CHECK (zone IN ('FrontLeft', 'FrontRight', 'Hood', 'DoorsLeft', 'DoorsRight', 'Roof', 'RearLeft', 'RearRight', 'Trunk')),
  x              double precision NOT NULL CHECK (x BETWEEN 0 AND 1),
  y              double precision NOT NULL CHECK (y BETWEEN 0 AND 1),
  noted_at       timestamptz NOT NULL,
  repaired_at    timestamptz,
  PRIMARY KEY (agency_id, id),
  FOREIGN KEY (agency_id, vehicle_id) REFERENCES fleetly.vehicle (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, handover_id) REFERENCES fleetly.handover (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, damage_case_id) REFERENCES fleetly.damage_case (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, photo_file_id) REFERENCES fleetly.document_file (agency_id, id) ON DELETE RESTRICT
);
CREATE INDEX damage_mark_open ON fleetly.damage_mark (agency_id, vehicle_id) WHERE repaired_at IS NULL;
CREATE INDEX damage_mark_handover ON fleetly.damage_mark (agency_id, handover_id);
CREATE INDEX damage_mark_case ON fleetly.damage_mark (agency_id, damage_case_id);
CREATE INDEX damage_mark_photo ON fleetly.damage_mark (agency_id, photo_file_id);

CREATE TABLE fleetly.maintenance_plan (
  agency_id    uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  vehicle_id   uuid NOT NULL,
  task         text NOT NULL CHECK (task IN ('EngineOil', 'AirFilter', 'SparkPlugs', 'TimingBelt', 'GearboxOil', 'BrakeFluid', 'BrakePads', 'Tyres', 'Coolant', 'CabinFilter', 'BatteryCheck')),
  every_km     integer CHECK (every_km > 0),
  every_months integer CHECK (every_months > 0),
  last_km      integer NOT NULL CHECK (last_km >= 0),
  last_done_on date NOT NULL,
  PRIMARY KEY (agency_id, vehicle_id, task),
  FOREIGN KEY (agency_id, vehicle_id) REFERENCES fleetly.vehicle (agency_id, id) ON DELETE RESTRICT,
  CHECK (every_km IS NOT NULL OR every_months IS NOT NULL)
);

CREATE TABLE fleetly.maintenance_log (
  agency_id     uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id            uuid NOT NULL DEFAULT uuidv7(),
  vehicle_id    uuid NOT NULL,
  task          text NOT NULL CHECK (char_length(task) <= 40),
  done_on       date NOT NULL,
  odometer_km   integer NOT NULL CHECK (odometer_km >= 0),
  cost_millimes bigint NOT NULL CHECK (cost_millimes >= 0),
  garage        text NOT NULL DEFAULT '' CHECK (char_length(garage) <= 120),
  note          text NOT NULL DEFAULT '' CHECK (char_length(note) <= 1000),
  created_at    timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (agency_id, id),
  FOREIGN KEY (agency_id, vehicle_id) REFERENCES fleetly.vehicle (agency_id, id) ON DELETE RESTRICT
);
CREATE INDEX maintenance_log_vehicle ON fleetly.maintenance_log (agency_id, vehicle_id, done_on DESC);

CREATE TABLE fleetly.expense (
  agency_id          uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id                 uuid NOT NULL DEFAULT uuidv7(),
  vehicle_id         uuid,
  maintenance_log_id uuid,
  damage_case_id     uuid,
  category           text NOT NULL CHECK (category IN ('Maintenance', 'Repair', 'Insurance', 'Tax', 'Fuel', 'Cleaning', 'Rent', 'Salaries', 'Other')),
  amount_millimes    bigint NOT NULL CHECK (amount_millimes > 0),
  spent_on           date NOT NULL,
  note               text NOT NULL DEFAULT '' CHECK (char_length(note) <= 300),
  created_by         uuid REFERENCES fleetly.app_user (id) ON DELETE SET NULL,
  created_at         timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (agency_id, id),
  FOREIGN KEY (agency_id, vehicle_id) REFERENCES fleetly.vehicle (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, maintenance_log_id) REFERENCES fleetly.maintenance_log (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, damage_case_id) REFERENCES fleetly.damage_case (agency_id, id) ON DELETE RESTRICT
);
CREATE INDEX expense_spent_on ON fleetly.expense (agency_id, spent_on DESC);
CREATE INDEX expense_vehicle ON fleetly.expense (agency_id, vehicle_id, spent_on);
CREATE INDEX expense_log ON fleetly.expense (agency_id, maintenance_log_id);
CREATE INDEX expense_case ON fleetly.expense (agency_id, damage_case_id);
CREATE INDEX expense_created_by ON fleetly.expense (created_by);

-- ---------------------------------------------------------------- tracking (simulated positions)

CREATE TABLE fleetly.device_key (
  agency_id  uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id         uuid NOT NULL DEFAULT uuidv7(),
  name       text NOT NULL CHECK (char_length(name) <= 60),
  key_hash   text NOT NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  revoked_at timestamptz,
  PRIMARY KEY (agency_id, id)
);

CREATE TABLE fleetly.vehicle_position (
  agency_id   uuid NOT NULL,
  vehicle_id  uuid NOT NULL,
  recorded_at timestamptz NOT NULL,
  location    public.geography(Point, 4326) NOT NULL,
  speed_kmh   integer NOT NULL CHECK (speed_kmh BETWEEN 0 AND 300),
  heading     integer NOT NULL CHECK (heading BETWEEN 0 AND 359),
  -- Sending the same batch twice counts once.
  PRIMARY KEY (agency_id, vehicle_id, recorded_at),
  FOREIGN KEY (agency_id, vehicle_id) REFERENCES fleetly.vehicle (agency_id, id) ON DELETE RESTRICT
) PARTITION BY RANGE (recorded_at);

CREATE TABLE fleetly.vehicle_last_position (
  agency_id     uuid NOT NULL,
  vehicle_id    uuid NOT NULL,
  recorded_at   timestamptz NOT NULL,
  location      public.geography(Point, 4326) NOT NULL,
  speed_kmh     integer NOT NULL,
  heading       integer NOT NULL,
  stopped_since timestamptz,
  PRIMARY KEY (agency_id, vehicle_id),
  FOREIGN KEY (agency_id, vehicle_id) REFERENCES fleetly.vehicle (agency_id, id) ON DELETE RESTRICT
);

CREATE TABLE fleetly.geofence (
  agency_id  uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id         uuid NOT NULL DEFAULT uuidv7(),
  name       text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 60),
  area       public.geometry(Polygon, 4326) NOT NULL CHECK (public.ST_IsValid(area)),
  created_at timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (agency_id, id)
);

-- An alert opens and closes, instead of one row per position. Reminders are alerts too:
-- their subject carries the due date and the threshold, so each one is raised exactly once.
CREATE TABLE fleetly.alert (
  agency_id       uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id              uuid NOT NULL DEFAULT uuidv7(),
  vehicle_id      uuid NOT NULL,
  kind            text NOT NULL CHECK (kind IN ('Geofence', 'Speed', 'Idle', 'DocumentExpiry', 'EndOfOperation', 'MaintenanceDue')),
  subject         text NOT NULL,
  details         jsonb NOT NULL DEFAULT '{}',
  opened_at       timestamptz NOT NULL,
  closed_at       timestamptz,
  acknowledged_at timestamptz,
  acknowledged_by uuid REFERENCES fleetly.app_user (id) ON DELETE SET NULL,
  PRIMARY KEY (agency_id, id),
  FOREIGN KEY (agency_id, vehicle_id) REFERENCES fleetly.vehicle (agency_id, id) ON DELETE RESTRICT
);
CREATE UNIQUE INDEX alert_one_open ON fleetly.alert (agency_id, vehicle_id, kind, subject) WHERE closed_at IS NULL;
CREATE UNIQUE INDEX alert_reminder_once ON fleetly.alert (agency_id, vehicle_id, kind, subject)
  WHERE kind IN ('DocumentExpiry', 'EndOfOperation', 'MaintenanceDue');
CREATE INDEX alert_recent ON fleetly.alert (agency_id, opened_at DESC);
CREATE INDEX alert_acknowledged_by ON fleetly.alert (acknowledged_by);

-- ---------------------------------------------------------------- messages and journal

CREATE TABLE fleetly.customer_message (
  agency_id      uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id             uuid NOT NULL DEFAULT uuidv7(),
  customer_id    uuid NOT NULL,
  reservation_id uuid NOT NULL,
  kind           text NOT NULL CHECK (kind IN ('Confirmed', 'VehicleChanged', 'CancelledByAgency', 'LatePaymentRefunded', 'Extended', 'Closed')),
  details        jsonb NOT NULL DEFAULT '{}',
  created_at     timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (agency_id, id),
  FOREIGN KEY (agency_id, customer_id) REFERENCES fleetly.customer (agency_id, id) ON DELETE RESTRICT,
  FOREIGN KEY (agency_id, reservation_id) REFERENCES fleetly.reservation (agency_id, id) ON DELETE RESTRICT
);
CREATE INDEX customer_message_customer ON fleetly.customer_message (agency_id, customer_id);
CREATE INDEX customer_message_reservation ON fleetly.customer_message (agency_id, reservation_id, created_at DESC);

CREATE TABLE fleetly.audit_log (
  agency_id  uuid NOT NULL REFERENCES fleetly.agency (id) ON DELETE RESTRICT,
  id         uuid NOT NULL DEFAULT uuidv7(),
  at         timestamptz NOT NULL DEFAULT now(),
  user_id    uuid,
  user_name  text NOT NULL,
  action     text NOT NULL,
  subject    text NOT NULL,
  details    jsonb NOT NULL DEFAULT '{}',
  PRIMARY KEY (agency_id, id)
);
CREATE INDEX audit_log_recent ON fleetly.audit_log (agency_id, at DESC);
