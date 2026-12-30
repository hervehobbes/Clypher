-- Index choisis après mesure sur une base volumineuse.
-- source_app : index couvrant pour GetDistinctSourceAppsAsync, qui sinon lit chaque
-- ligne et traverse son texte (source_app est rangée après content).
CREATE INDEX IF NOT EXISTS ix_clipboard_entry_source_app
    ON clipboard_entry(source_app);

-- Tri par défaut de GetEntriesAsync : borne la lecture aux lignes affichées au lieu
-- de trier toute la table.
CREATE INDEX IF NOT EXISTS ix_clipboard_entry_sort
    ON clipboard_entry(is_pinned DESC, captured_at DESC);

INSERT INTO schema_version (version, name) VALUES (13, 'list_indexes');
