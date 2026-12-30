ALTER TABLE clipboard_entry ADD COLUMN thumbnail_data BLOB;

INSERT INTO schema_version (version, name) VALUES (4, 'thumbnail');
