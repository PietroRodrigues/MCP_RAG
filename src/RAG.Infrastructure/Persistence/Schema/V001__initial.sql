-- Migração V001 — estrutura inicial (ADR-0002).
-- Observação: PRAGMA foreign_keys é definido por conexão em SqliteDatabase.Configure,
-- pois não tem efeito dentro de uma transação.

CREATE TABLE IF NOT EXISTS schema_migrations (
    version     INTEGER PRIMARY KEY,
    applied_at  TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS sources (
    source_id     TEXT PRIMARY KEY,
    root_path     TEXT NOT NULL,
    is_authorized INTEGER NOT NULL,
    created_at    TEXT NOT NULL,
    authorized_at TEXT NULL
);

CREATE TABLE IF NOT EXISTS documents (
    document_id    TEXT PRIMARY KEY,
    source_id      TEXT NOT NULL,
    path           TEXT NOT NULL,
    kind           INTEGER NOT NULL,
    status         INTEGER NOT NULL,
    content_hash   TEXT NOT NULL,
    chunk_count    INTEGER NOT NULL,
    failure_reason TEXT NULL,
    created_at     TEXT NOT NULL,
    updated_at     TEXT NOT NULL,
    FOREIGN KEY (source_id) REFERENCES sources(source_id) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS idx_documents_source ON documents(source_id, status);
CREATE INDEX IF NOT EXISTS idx_documents_hash ON documents(content_hash);

CREATE TABLE IF NOT EXISTS chunks (
    row_id      INTEGER PRIMARY KEY AUTOINCREMENT,
    chunk_id    TEXT NOT NULL UNIQUE,
    document_id TEXT NOT NULL,
    ordinal     INTEGER NOT NULL,
    text        TEXT NOT NULL,
    embedding   BLOB NULL,
    created_at  TEXT NOT NULL,
    updated_at  TEXT NOT NULL,
    FOREIGN KEY (document_id) REFERENCES documents(document_id) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS idx_chunks_document ON chunks(document_id, ordinal);

-- Busca lexical (seção 7 do ArquiteturaBase): tabela externa de conteúdo ligada a chunks.row_id.
CREATE VIRTUAL TABLE IF NOT EXISTS chunks_fts USING fts5(
    text,
    content='chunks',
    content_rowid='row_id',
    tokenize='unicode61'
);

CREATE TRIGGER IF NOT EXISTS chunks_fts_insert AFTER INSERT ON chunks BEGIN
    INSERT INTO chunks_fts(rowid, text) VALUES (new.row_id, new.text);
END;

CREATE TRIGGER IF NOT EXISTS chunks_fts_delete AFTER DELETE ON chunks BEGIN
    INSERT INTO chunks_fts(chunks_fts, rowid, text) VALUES ('delete', old.row_id, old.text);
END;

CREATE TRIGGER IF NOT EXISTS chunks_fts_update AFTER UPDATE OF text ON chunks BEGIN
    INSERT INTO chunks_fts(chunks_fts, rowid, text) VALUES ('delete', old.row_id, old.text);
    INSERT INTO chunks_fts(rowid, text) VALUES (new.row_id, new.text);
END;

CREATE TABLE IF NOT EXISTS memories (
    memory_id     TEXT PRIMARY KEY,
    category      INTEGER NOT NULL,
    content       TEXT NOT NULL,
    scope         TEXT NOT NULL,
    confidence    REAL NOT NULL,
    importance    REAL NOT NULL,
    status        INTEGER NOT NULL,
    provenance    INTEGER NOT NULL,
    supersedes_id TEXT NULL,
    version       INTEGER NOT NULL,
    created_at    TEXT NOT NULL,
    updated_at    TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS idx_memories_scope_status ON memories(scope, status);
CREATE INDEX IF NOT EXISTS idx_memories_scope_category ON memories(scope, category);

CREATE TABLE IF NOT EXISTS memory_versions (
    id          INTEGER PRIMARY KEY AUTOINCREMENT,
    memory_id   TEXT NOT NULL,
    version     INTEGER NOT NULL,
    content     TEXT NOT NULL,
    status      INTEGER NOT NULL,
    confidence  REAL NOT NULL,
    reason      TEXT NULL,
    actor       TEXT NOT NULL,
    recorded_at TEXT NOT NULL,
    FOREIGN KEY (memory_id) REFERENCES memories(memory_id) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS idx_memory_versions_memory ON memory_versions(memory_id, version);

CREATE TABLE IF NOT EXISTS ingestion_state (
    source_id    TEXT PRIMARY KEY,
    last_scan_at TEXT NULL,
    cursor_value TEXT NULL,
    last_error   TEXT NULL,
    updated_at   TEXT NOT NULL,
    FOREIGN KEY (source_id) REFERENCES sources(source_id) ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS ingestion_locks (
    lock_key    TEXT PRIMARY KEY,
    owner_id    TEXT NOT NULL,
    acquired_at TEXT NOT NULL,
    expires_at  TEXT NOT NULL
);
