-- Remplace la sémantique « groupe système » (is_system) par un flag réglable
-- par groupe « supprimable » (is_deletable), et retire les pseudo-groupes
-- seedés « Tous » / « Épinglés » qui n'étaient en réalité que des filtres de
-- navigation câblés en dur (cf. ClipboardRepository.BuildGroupCondition).

ALTER TABLE clip_group ADD COLUMN is_deletable INTEGER NOT NULL DEFAULT 1;

-- Détacher les entrées éventuellement rattachées aux pseudo-groupes système
-- avant de les supprimer.
UPDATE clipboard_entry SET group_id = NULL
WHERE group_id IN (SELECT id FROM clip_group WHERE is_system = 1);

DELETE FROM clip_group WHERE is_system = 1;

ALTER TABLE clip_group DROP COLUMN is_system;

INSERT INTO schema_version (version, name) VALUES (6, 'groups_deletable');
