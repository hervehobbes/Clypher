ALTER TABLE clipboard_entry ADD COLUMN deleted_at TEXT NULL;

-- Index partiel pour accélérer :
--   1) le filtre « Actifs » (WHERE deleted_at IS NULL), qui est le cas dominant ;
--   2) la purge (WHERE deleted_at < @cutoff).
CREATE INDEX IF NOT EXISTS ix_clipboard_entry_deleted_at
    ON clipboard_entry(deleted_at)
    WHERE deleted_at IS NOT NULL;

INSERT INTO schema_version (version, name) VALUES (8, 'soft_delete');
