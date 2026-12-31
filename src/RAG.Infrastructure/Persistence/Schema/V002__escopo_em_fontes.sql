-- Migração V002 — escopo por fonte (seções 9 e 11 do ArquiteturaBase).
-- Documentos herdam o escopo da fonte de origem; a coluna em sources é a fonte da verdade do isolamento.

ALTER TABLE sources ADD COLUMN scope TEXT NOT NULL DEFAULT '';

CREATE INDEX IF NOT EXISTS idx_sources_scope ON sources(scope, is_authorized);
