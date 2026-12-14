-- Question sets the app shows without an update (src/ask.ts, published with `npm run ask -- publish`), and their
-- answers. The newest open set is the one the app is offered. Nothing here names the sender.
CREATE TABLE asks (
  id TEXT PRIMARY KEY,              -- the set's own id, such as 2026-12-ideas
  published TEXT NOT NULL,          -- UTC, ISO 8601
  closed TEXT,                      -- UTC once closed; the app is no longer offered it
  definition TEXT NOT NULL          -- the set as published, JSON
);

CREATE TABLE ask_answers (
  id INTEGER PRIMARY KEY,
  created TEXT NOT NULL,            -- UTC, ISO 8601
  ask_id TEXT NOT NULL REFERENCES asks (id),
  version TEXT NOT NULL,            -- the app's version
  channel TEXT NOT NULL,            -- 'store' or 'setup'
  language TEXT NOT NULL,           -- the language the set was shown in: 'en' or 'zh-Hans'
  responses TEXT NOT NULL           -- JSON: question id to an option id, a list of them, or text
);
CREATE INDEX ask_answers_ask ON ask_answers (ask_id, created);
