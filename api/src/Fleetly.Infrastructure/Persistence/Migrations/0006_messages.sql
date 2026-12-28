-- Messages that leave the application (e-mail, WhatsApp), and the codes that prove an address.

-- ---------------------------------------------------------------- accounts

-- The accounts that exist already work with their address: they are not asked again.
ALTER TABLE fleetly.app_user ADD COLUMN email_confirmed_at timestamptz;
UPDATE fleetly.app_user SET email_confirmed_at = created_at;

-- One live code or link per account and purpose. Only its fingerprint is kept.
CREATE TABLE fleetly.account_token (
  user_id       uuid NOT NULL REFERENCES fleetly.app_user (id) ON DELETE CASCADE,
  purpose       text NOT NULL CHECK (purpose IN ('ConfirmEmail', 'ResetPassword')),
  token_hash    text NOT NULL,
  failures      integer NOT NULL DEFAULT 0,
  -- How many were sent in the current hour: nobody can flood a mailbox through this site.
  sent_count    integer NOT NULL DEFAULT 1,
  first_sent_at timestamptz NOT NULL,
  sent_at       timestamptz NOT NULL,
  expires_at    timestamptz NOT NULL,
  PRIMARY KEY (user_id, purpose)
);
ALTER TABLE fleetly.account_token ENABLE ROW LEVEL SECURITY;
ALTER TABLE fleetly.account_token FORCE ROW LEVEL SECURITY;
CREATE POLICY own_token ON fleetly.account_token FOR ALL
  USING (user_id = (SELECT fleetly.current_account())) WITH CHECK (user_id = (SELECT fleetly.current_account()));
GRANT SELECT, INSERT, UPDATE, DELETE ON fleetly.account_token TO fleetly_app;

-- ---------------------------------------------------------------- customers

-- When the customer agreed to receive the messages of this agency on WhatsApp. Without it, nothing is sent there.
ALTER TABLE fleetly.customer ADD COLUMN whatsapp_agreed_at timestamptz;

ALTER TABLE fleetly.customer_message
  ADD COLUMN email_status text CHECK (email_status IN ('Waiting', 'Sent', 'Failed', 'Skipped')),
  ADD COLUMN whatsapp_status text CHECK (whatsapp_status IN ('Waiting', 'Sent', 'Failed', 'Skipped')),
  -- Why now: a reminder about the same date is never written twice, even by two servers.
  ADD COLUMN occasion text;
CREATE UNIQUE INDEX customer_message_once ON fleetly.customer_message (agency_id, reservation_id, kind, occasion) WHERE occasion IS NOT NULL;
GRANT UPDATE (email_status, whatsapp_status) ON fleetly.customer_message TO fleetly_app;

-- ---------------------------------------------------------------- outbox

-- Written in the same transaction as what it announces, sent a few seconds later by a scheduled task. A message is
-- therefore never lost, and never sent for something that was undone.
CREATE TABLE fleetly.outgoing_message (
  id              uuid PRIMARY KEY DEFAULT uuidv7(),
  agency_id       uuid REFERENCES fleetly.agency (id) ON DELETE CASCADE, -- empty: a message about an account
  channel         text NOT NULL CHECK (channel IN ('Email', 'WhatsApp')),
  kind            text NOT NULL CHECK (kind IN ('Customer', 'ConfirmEmail', 'ResetPassword', 'PasswordChanged', 'Invitation',
                    'NewBooking', 'TransferDeclared', 'BookingCancelled')),
  message_id      uuid,
  recipient       text NOT NULL DEFAULT '', -- empty: read from the customer or the agency when it leaves
  data            jsonb NOT NULL DEFAULT '{}',
  status          text NOT NULL DEFAULT 'Waiting' CHECK (status IN ('Waiting', 'Sent', 'Failed', 'Skipped')),
  attempts        integer NOT NULL DEFAULT 0,
  next_attempt_at timestamptz NOT NULL,
  expires_at      timestamptz NOT NULL,
  created_at      timestamptz NOT NULL,
  sent_at         timestamptz,
  provider_id     text NOT NULL DEFAULT '',
  last_error      text NOT NULL DEFAULT '',
  FOREIGN KEY (agency_id, message_id) REFERENCES fleetly.customer_message (agency_id, id) ON DELETE CASCADE,
  CONSTRAINT outgoing_message_customer CHECK ((kind = 'Customer') = (message_id IS NOT NULL)),
  -- The codes and the secret links do not stay here.
  CONSTRAINT outgoing_message_forgets CHECK (status = 'Waiting' OR data = '{}')
);
CREATE INDEX outgoing_message_due ON fleetly.outgoing_message (next_attempt_at) WHERE status = 'Waiting';
CREATE INDEX outgoing_message_age ON fleetly.outgoing_message (created_at);
CREATE INDEX outgoing_message_origin ON fleetly.outgoing_message (agency_id, message_id);

-- Everyone may drop a letter in the box for their own agency; only the sender opens it.
ALTER TABLE fleetly.outgoing_message ENABLE ROW LEVEL SECURITY;
ALTER TABLE fleetly.outgoing_message FORCE ROW LEVEL SECURITY;
CREATE FUNCTION fleetly.is_sender() RETURNS boolean LANGUAGE sql STABLE PARALLEL SAFE
  AS $$ SELECT coalesce(current_setting('app.role', true), '') = 'sender' $$;
CREATE POLICY sender_all ON fleetly.outgoing_message FOR ALL
  USING ((SELECT fleetly.is_sender())) WITH CHECK ((SELECT fleetly.is_sender()));
CREATE POLICY anyone_writes ON fleetly.outgoing_message FOR INSERT
  WITH CHECK (agency_id IS NULL OR (agency_id = (SELECT fleetly.current_agency()) AND (SELECT fleetly.is_staff())));
GRANT SELECT, INSERT, UPDATE, DELETE ON fleetly.outgoing_message TO fleetly_app;
