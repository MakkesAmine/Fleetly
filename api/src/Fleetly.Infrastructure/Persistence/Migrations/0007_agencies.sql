-- Agencies open on the site, without the owner of the database.

-- An invented agency: its cars are followed by the simulator, and its papers say that they have no value.
-- Until now, every agency was a demonstration one.
ALTER TABLE fleetly.agency ADD COLUMN demo boolean NOT NULL DEFAULT false;
UPDATE fleetly.agency SET demo = true;

-- The application may add an agency, and only the one it is opening: its session already carries the new identifier.
GRANT INSERT ON fleetly.agency TO fleetly_app;
CREATE POLICY open_agency ON fleetly.agency FOR INSERT
  WITH CHECK (id = fleetly.current_agency() AND fleetly.is_staff() AND NOT demo);

-- A category that never had a car can be removed; the others are held by their cars and their reservations.
GRANT DELETE ON fleetly.vehicle_class TO fleetly_app;
