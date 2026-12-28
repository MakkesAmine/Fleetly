-- Default rules found in official texts and in the trade press. They are settings with a date and a source,
-- not legal advice: have them checked by a professional before any real use.
INSERT INTO fleetly.legal_rule (code, effective_from, value, unit, source) VALUES
  ('VatRate',                 '2018-01-01', 1900, 'basis points', 'Code de la TVA, art. 7'),
  ('StampDuty',               '2022-01-01', 1000, 'millimes per invoice', 'Code des droits d''enregistrement et de timbre, art. 117 I-6'),
  ('DailyLevy',               '2000-01-01', 0,    'millimes per day and vehicle', 'No levy before 2026'),
  ('DailyLevy',               '2026-01-01', 2000, 'millimes per day and vehicle', 'Loi de finances 2026, art. 20'),
  ('MaxAgeUpTo5Hp',           '2020-01-16', 42,   'months', 'Cahier des charges de la location, arrêté du 16/01/2020, art. 11'),
  ('MaxAge6Hp',               '2020-01-16', 60,   'months', 'Cahier des charges de la location, arrêté du 16/01/2020, art. 11'),
  ('MaxAgeFrom7Hp',           '2020-01-16', 84,   'months', 'Cahier des charges de la location, arrêté du 16/01/2020, art. 11'),
  ('EntryAgeUnder7Hp',        '2020-01-16', 3,    'months', 'Cahier des charges de la location, arrêté du 16/01/2020, art. 10'),
  ('EntryAgeFrom7Hp',         '2020-01-16', 12,   'months', 'Cahier des charges de la location, arrêté du 16/01/2020, art. 10'),
  ('MinimumFleet',            '2020-01-16', 20,   'vehicles', 'Cahier des charges de la location, arrêté du 16/01/2020, art. 9'),
  ('FirstInspection',         '2000-01-01', 12,   'months', 'La Presse, 13/12/2026 (décret 2000-148)'),
  ('InspectionInterval',      '2000-01-01', 6,    'months', 'La Presse, 13/12/2026 (décret 2000-148)');
