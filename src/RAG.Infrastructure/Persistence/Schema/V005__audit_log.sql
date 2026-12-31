-- Migração V005 — auditoria de operações sensíveis (seção 11 do ArquiteturaBase).

CREATE TABLE IF NOT EXISTS audit_log (
    id          INTEGER PRIMARY KEY AUTOINCREMENT,
    occurred_at TEXT NOT NULL,
    actor       TEXT NOT NULL,
    action      INTEGER NOT NULL,
    scope       TEXT NOT NULL,
    entity_id   TEXT NULL,
    outcome     INTEGER NOT NULL,
    detail      TEXT NULL
);

CREATE INDEX IF NOT EXISTS idx_audit_scope_time ON audit_log(scope, occurred_at);
CREATE INDEX IF NOT EXISTS idx_audit_entity ON audit_log(entity_id);
