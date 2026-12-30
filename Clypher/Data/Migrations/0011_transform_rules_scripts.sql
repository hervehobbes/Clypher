CREATE TABLE transform_rule (
    id TEXT PRIMARY KEY,
    name TEXT NOT NULL,
    pattern TEXT NOT NULL,
    replacement TEXT NOT NULL,
    is_regex INTEGER NOT NULL,
    ignore_case INTEGER NOT NULL,
    multiline INTEGER NOT NULL,
    singleline INTEGER NOT NULL,
    is_enabled INTEGER NOT NULL,
    execution_mode TEXT NOT NULL,
    order_index INTEGER NOT NULL,
    last_used_at TEXT NULL
);

CREATE TABLE script (
    id TEXT PRIMARY KEY,
    name TEXT NOT NULL,
    code TEXT NOT NULL,
    execution_mode TEXT NOT NULL,
    is_enabled INTEGER NOT NULL,
    order_index INTEGER NOT NULL,
    last_used_at TEXT NULL
);

INSERT INTO schema_version (version, name) VALUES (11, 'transform_rules_scripts');
