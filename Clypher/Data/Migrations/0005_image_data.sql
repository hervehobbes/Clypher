ALTER TABLE clipboard_entry ADD COLUMN image_data BLOB;

INSERT INTO schema_version (version, name) VALUES (5, 'image_data');
