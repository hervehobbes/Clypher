-- Partage entre workspaces (ARCHITECTURE.md, « Workspaces and sharing ») : les entrées d'un groupe ou d'un tag
-- partagé seront visibles depuis tous les workspaces. 0 = cloisonné (comportement antérieur).
ALTER TABLE clip_group ADD COLUMN is_shared INTEGER NOT NULL DEFAULT 0;
ALTER TABLE tag ADD COLUMN is_shared INTEGER NOT NULL DEFAULT 0;

INSERT INTO schema_version (version, name) VALUES (18, 'shared_groups_tags');
