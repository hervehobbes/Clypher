-- deleted_at était écrit en UTC (datetime('now')) alors que captured_at et
-- last_pasted_at sont en heure locale. On aligne la colonne et les données
-- existantes sur le référentiel local, seul en usage désormais.
UPDATE clipboard_entry
SET deleted_at = datetime(deleted_at, 'localtime')
WHERE deleted_at IS NOT NULL;

INSERT INTO schema_version (version, name) VALUES (10, 'deleted_at_localtime');
