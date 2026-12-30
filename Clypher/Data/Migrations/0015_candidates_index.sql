-- Candidats de la recherche floue (GetRecentCandidatesAsync, ORDER BY captured_at
-- DESC, id DESC) : l'index porte le rowid en dernière clé, en ordre croissant ;
-- parcouru à l'envers il rend exactement cet ordre, sans parcourir la table.
CREATE INDEX IF NOT EXISTS ix_clipboard_entry_captured
    ON clipboard_entry(captured_at);

INSERT INTO schema_version (version, name) VALUES (15, 'candidates_index');
