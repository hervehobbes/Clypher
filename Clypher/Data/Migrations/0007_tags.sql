CREATE TABLE IF NOT EXISTS tag (
    id      INTEGER PRIMARY KEY AUTOINCREMENT,
    name    TEXT    NOT NULL UNIQUE COLLATE NOCASE
);

CREATE TABLE IF NOT EXISTS entry_tag (
    entry_id    INTEGER NOT NULL REFERENCES clipboard_entry(id) ON DELETE CASCADE,
    tag_id      INTEGER NOT NULL REFERENCES tag(id) ON DELETE CASCADE,
    PRIMARY KEY (entry_id, tag_id)
);

DROP TABLE IF EXISTS entry_metadata;

INSERT INTO schema_version (version, name) VALUES (7, 'tags');
