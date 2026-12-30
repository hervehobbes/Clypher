-- Fragment CF_HTML brut (en-tête compris), rangé à côté du texte brut de content.
-- En fin de table comme image_data : la liste ne le traverse jamais (cf. 0014).
ALTER TABLE clipboard_entry ADD COLUMN html_data TEXT;

INSERT INTO schema_version (version, name) VALUES (17, 'html_data');
