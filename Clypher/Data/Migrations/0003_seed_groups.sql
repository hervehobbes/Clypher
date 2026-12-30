INSERT OR IGNORE INTO clip_group (id, name, is_system) VALUES (1, 'Tous', 1);
INSERT OR IGNORE INTO clip_group (id, name, is_system) VALUES (2, 'Épinglés', 1);

INSERT INTO schema_version (version, name) VALUES (3, 'seed_groups');
