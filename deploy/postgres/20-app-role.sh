#!/bin/bash
# Runs once, when the database volume is created.
# The application must not own the tables nor be a superuser: PostgreSQL would skip row-level security.
psql -v ON_ERROR_STOP=1 -v app_password="$FLEETLY_APP_PASSWORD" -U "$POSTGRES_USER" -d "$POSTGRES_DB" <<'SQL'
CREATE ROLE fleetly_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS PASSWORD :'app_password';
SQL
