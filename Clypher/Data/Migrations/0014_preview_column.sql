-- clypher:foreign-keys-off
-- Reconstruit clipboard_entry pour ranger un aperçu court (preview) avant content,
-- placé en dernier avec image_data : la liste pourra lire l'aperçu sans traverser le
-- texte intégral.
-- Procédure SQLite de reconstruction de table : le marqueur ci-dessus fait couper
-- les clés étrangères par MigrationRunner, sans quoi DROP TABLE effacerait entry_tag
-- en cascade.

-- Orphelins hérités d'avant l'activation des clés étrangères : les retirer comme une
-- cascade l'aurait fait, sinon foreign_key_check bloquerait la migration.
DELETE FROM entry_tag WHERE entry_id NOT IN (SELECT id FROM clipboard_entry);
DELETE FROM entry_tag WHERE tag_id NOT IN (SELECT id FROM tag);
UPDATE clipboard_entry SET group_id = NULL
WHERE group_id IS NOT NULL AND group_id NOT IN (SELECT id FROM clip_group);

-- sqlite_sequence perd la ligne de la table supprimée : la garder pour ne jamais
-- réattribuer l'id d'une entrée supprimée.
CREATE TEMP TABLE migration_0014_seq AS
    SELECT seq FROM sqlite_sequence WHERE name = 'clipboard_entry';

CREATE TABLE clipboard_entry_new (
    id              INTEGER PRIMARY KEY AUTOINCREMENT,
    content_type    TEXT    NOT NULL DEFAULT 'text',
    source_app      TEXT,
    captured_at     TEXT    NOT NULL DEFAULT (datetime('now')),
    is_pinned       INTEGER NOT NULL DEFAULT 0,
    group_id        INTEGER REFERENCES clip_group(id),
    deleted_at      TEXT    NULL,
    paste_count     INTEGER NOT NULL DEFAULT 0,
    last_pasted_at  TEXT    NULL,
    thumbnail_data  BLOB,
    preview         TEXT    NOT NULL DEFAULT '',
    content         TEXT    NOT NULL,
    image_data      BLOB
);

INSERT INTO clipboard_entry_new
    (id, content_type, source_app, captured_at, is_pinned, group_id, deleted_at,
     paste_count, last_pasted_at, thumbnail_data, preview, content, image_data)
SELECT id, content_type, source_app, captured_at, is_pinned, group_id, deleted_at,
       paste_count, last_pasted_at, thumbnail_data, substr(content, 1, 300), content, image_data
FROM clipboard_entry;

DROP TABLE clipboard_entry;
ALTER TABLE clipboard_entry_new RENAME TO clipboard_entry;

UPDATE sqlite_sequence
SET seq = MAX(seq, (SELECT seq FROM migration_0014_seq))
WHERE name = 'clipboard_entry' AND EXISTS (SELECT 1 FROM migration_0014_seq);
DROP TABLE migration_0014_seq;

-- Index et triggers disparus avec l'ancienne table, recréés à l'identique
-- (0008, 0013 ; triggers de 0001, clipboard_entry_au dans sa version de 0009).
CREATE INDEX ix_clipboard_entry_deleted_at
    ON clipboard_entry(deleted_at)
    WHERE deleted_at IS NOT NULL;
CREATE INDEX ix_clipboard_entry_source_app
    ON clipboard_entry(source_app);
CREATE INDEX ix_clipboard_entry_sort
    ON clipboard_entry(is_pinned DESC, captured_at DESC);

CREATE TRIGGER clipboard_entry_ai
AFTER INSERT ON clipboard_entry BEGIN
    INSERT INTO clipboard_fts(rowid, content) VALUES (new.id, new.content);
END;

CREATE TRIGGER clipboard_entry_ad
AFTER DELETE ON clipboard_entry BEGIN
    INSERT INTO clipboard_fts(clipboard_fts, rowid, content)
    VALUES ('delete', old.id, old.content);
END;

CREATE TRIGGER clipboard_entry_au
AFTER UPDATE OF content ON clipboard_entry BEGIN
    INSERT INTO clipboard_fts(clipboard_fts, rowid, content)
    VALUES ('delete', old.id, old.content);
    INSERT INTO clipboard_fts(rowid, content) VALUES (new.id, new.content);
END;

INSERT INTO schema_version (version, name) VALUES (14, 'preview_column');
