-- One row per survey answer sent from the app (src/index.ts). Nothing here names the sender.
CREATE TABLE answers (
  id INTEGER PRIMARY KEY,
  created TEXT NOT NULL,            -- UTC, ISO 8601
  version TEXT NOT NULL,            -- the app's version, 1.2.13
  channel TEXT NOT NULL,            -- 'store' or 'setup'
  more_languages INTEGER,           -- 1 yes, 0 English is fine, NULL not answered
  languages TEXT NOT NULL,          -- ids from form.json, comma separated
  other_language TEXT NOT NULL,
  notes TEXT NOT NULL
);
CREATE INDEX answers_created ON answers (created);

-- Today's answers per sender, for the limit: a hash of the address with a secret salt and the day, so it can't be
-- turned back into the address or matched across days. Rows from earlier days are deleted with each answer.
CREATE TABLE senders (
  key TEXT PRIMARY KEY,
  day TEXT NOT NULL,
  count INTEGER NOT NULL
);
