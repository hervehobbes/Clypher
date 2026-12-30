-- clypher:foreign-keys-off
-- SQLite refuse ADD COLUMN … REFERENCES avec un DEFAULT non NULL quand les clés
-- étrangères sont actives : le marqueur les fait couper par MigrationRunner.
CREATE TABLE IF NOT EXISTS workspace (
    id          INTEGER PRIMARY KEY AUTOINCREMENT,
    name        TEXT    UNIQUE COLLATE NOCASE,
    color       TEXT,
    deleted_at  TEXT,
    CHECK ((id = 1) = (name IS NULL))
);
INSERT INTO workspace (id) VALUES (1);
ALTER TABLE clipboard_entry ADD COLUMN workspace_id INTEGER NOT NULL DEFAULT 1 REFERENCES workspace(id);
CREATE INDEX IF NOT EXISTS ix_clipboard_entry_workspace ON clipboard_entry(workspace_id);
INSERT INTO schema_version (version, name) VALUES (16, 'workspaces');
