-- Compteurs d'usage : incrémentés au moment du collage (jamais à la capture).
-- Non rétro-remplissables : les entrées antérieures démarrent à 0 / NULL.
ALTER TABLE clipboard_entry ADD COLUMN paste_count INTEGER NOT NULL DEFAULT 0;
ALTER TABLE clipboard_entry ADD COLUMN last_pasted_at TEXT NULL;

-- Le trigger FTS d'origine (migration 1) réagissait à TOUT UPDATE de clipboard_entry,
-- y compris ceux qui ne touchent pas au texte indexé (is_pinned, deleted_at, et
-- désormais paste_count à chaque collage). On le restreint à la seule colonne indexée :
-- l'index reste exact et on cesse de le réécrire pour rien.
DROP TRIGGER IF EXISTS clipboard_entry_au;
CREATE TRIGGER clipboard_entry_au
AFTER UPDATE OF content ON clipboard_entry BEGIN
    INSERT INTO clipboard_fts(clipboard_fts, rowid, content)
    VALUES ('delete', old.id, old.content);
    INSERT INTO clipboard_fts(rowid, content) VALUES (new.id, new.content);
END;

INSERT INTO schema_version (version, name) VALUES (9, 'usage_counters');
