CREATE TABLE IF NOT EXISTS schema_version (
    version     INTEGER PRIMARY KEY,
    name        TEXT    NOT NULL,
    applied_at  TEXT    NOT NULL DEFAULT (datetime('now'))
);

CREATE TABLE IF NOT EXISTS clip_group (
    id          INTEGER PRIMARY KEY AUTOINCREMENT,
    name        TEXT    NOT NULL UNIQUE,
    is_system   INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE IF NOT EXISTS clipboard_entry (
    id              INTEGER PRIMARY KEY AUTOINCREMENT,
    content         TEXT    NOT NULL,
    content_type    TEXT    NOT NULL DEFAULT 'text',
    source_app      TEXT,
    captured_at     TEXT    NOT NULL DEFAULT (datetime('now')),
    is_pinned       INTEGER NOT NULL DEFAULT 0,
    group_id        INTEGER REFERENCES clip_group(id)
);

CREATE TABLE IF NOT EXISTS entry_metadata (
    entry_id    INTEGER NOT NULL REFERENCES clipboard_entry(id) ON DELETE CASCADE,
    key         TEXT    NOT NULL,
    value       TEXT    NOT NULL,
    PRIMARY KEY (entry_id, key)
);

CREATE VIRTUAL TABLE IF NOT EXISTS clipboard_fts USING fts5(
    content,
    content='clipboard_entry',
    content_rowid='id'
);

CREATE TRIGGER IF NOT EXISTS clipboard_entry_ai
AFTER INSERT ON clipboard_entry BEGIN
    INSERT INTO clipboard_fts(rowid, content) VALUES (new.id, new.content);
END;

CREATE TRIGGER IF NOT EXISTS clipboard_entry_ad
AFTER DELETE ON clipboard_entry BEGIN
    INSERT INTO clipboard_fts(clipboard_fts, rowid, content)
    VALUES ('delete', old.id, old.content);
END;

CREATE TRIGGER IF NOT EXISTS clipboard_entry_au
AFTER UPDATE ON clipboard_entry BEGIN
    INSERT INTO clipboard_fts(clipboard_fts, rowid, content)
    VALUES ('delete', old.id, old.content);
    INSERT INTO clipboard_fts(rowid, content) VALUES (new.id, new.content);
END;

INSERT INTO schema_version (version, name) VALUES (1, 'init');
