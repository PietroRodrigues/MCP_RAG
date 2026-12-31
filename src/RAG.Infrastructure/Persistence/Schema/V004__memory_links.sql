-- Migração V004 — vínculos entre memórias (seção 5 do ArquiteturaBase / ADR-0008).
-- Usada na consolidação: duplicidade, relacionamento e conflitos marcados para revisão.

CREATE TABLE IF NOT EXISTS memory_links (
    id                INTEGER PRIMARY KEY AUTOINCREMENT,
    memory_id         TEXT NOT NULL,
    related_memory_id TEXT NOT NULL,
    link_kind         INTEGER NOT NULL,
    created_at        TEXT NOT NULL,
    FOREIGN KEY (memory_id) REFERENCES memories(memory_id) ON DELETE CASCADE,
    FOREIGN KEY (related_memory_id) REFERENCES memories(memory_id) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS idx_memory_links_memory ON memory_links(memory_id, link_kind);
CREATE INDEX IF NOT EXISTS idx_memory_links_related ON memory_links(related_memory_id);
