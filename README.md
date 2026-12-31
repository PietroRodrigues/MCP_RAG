# MCP_RAG

Plataforma **RAG** e de **memória persistente** para agentes de IA, escrita em **C#/.NET 10** e exposta via **MCP (Model Context Protocol)**.

A proposta é que o conhecimento acompanhe o **usuário**, e não o agente: o RAG armazena, organiza, recupera e atualiza conhecimento de forma persistente e local, permitindo que qualquer Harness compatível com MCP (OpenCode, Claude Code, Codex ou similar) consulte o mesmo acervo, sem depender do histórico de conversas de um agente específico.

## Estado atual

Repositório em **fase de estruturação arquitetural** (Fases 1 a 3 concluídas). Diferenciação explícita entre o que existe e o que ainda será desenvolvido:

| Já implementado | Ainda planejado |
|-----------------|-----------------|
| Solution `RAG.sln` com 8 projetos em `src` e 4 em `tests` | Casos de uso e persistência |
| Referências entre projetos coerentes e verificadas por teste | Pipeline de ingestão local |
| Governança de build: `global.json`, `Directory.Build.props`, Central Package Management, `.editorconfig` | Geração de embeddings e indexação |
| Composition root em `RAG.Host` com `RagOptions` e endpoint `/health` | Recuperação lexical, semântica e híbrida |
| Testes de domínio (34) e de arquitetura (4), todos passando | Ciclo de vida evolutivo da memória |
| **Núcleo de domínio** (`RAG.Domain`): entidades `Memory`, `Chunk`, `Document`, `Source`, `ProjectScope`; enums de categoria, estado, proveniência e tipo de documento; contratos `IMemoryStore`, `IRetrievalStore`, `IEmbeddingProvider`, `IClock`, `IIdGenerator`; ciclo de vida da memória com transições validadas | Servidor MCP (Streamable HTTP + STDIO), Worker e MCP Client |
| **Persistência** (`RAG.Infrastructure`): SQLite em WAL com `busy_timeout`, migrações versionadas `V001__initial.sql` e `V002__escopo_em_fontes.sql`, stores transacionais com filtro de escopo e gravação de histórico na mesma transação | Embeddings, recuperação e memória evolutiva |
| **Ingestão local** (`RAG.Ingestion`): `IngestionPipeline` com descoberta por allowlist, `SourcePathGuard` (anti-traversal e links simbólicos), detecção de tipo, normalização, fragmentação com sobreposição configurável, hash SHA-256 para reprocessamento incremental e detecção de arquivos removidos | Recuperação, memória evolutiva e servidor MCP |
| **Embeddings** (`RAG.Infrastructure`): `HashingEmbeddingProvider` determinístico e 100% local (FNV-1a + normalização L2, 256 dimensões), com reuso de vetores de fragmentos inalterados em reprocessamentos | Memória evolutiva e servidor MCP |
| **Recuperação** (`RAG.Infrastructure`): `SqliteRetrievalStore` com recall lexical (FTS5/`bm25`), recall semântico por cosseno, fusão RRF e ranking por atualidade e confiança, com filtros de escopo/categoria/estado e teto rígido de resultados | Servidor MCP |
| **Memória evolutiva** (`RAG.Memory` + `RAG.Application`): `MemoryPipeline` com filtro de ruído, classificação por heurística, avaliação de confiança, detecção de duplicidade/relacionamento, consolidação auditável e envio para revisão; casos de uso `SaveMemory`, `UpdateMemory` e `ForgetMemory` | Transporte MCP |
| **Servidor MCP** (`RAG.MCP.Server`): as 8 ferramentas do contrato (`memory_save`, `memory_update`, `memory_forget`, `memory_search`, `memory_retrieve`, `memory_context`, `rag_search`, `rag_get_source`) com validação, limites, erros tipados e proveniência explícita | Ingestão em background, autorização por identidade e observabilidade |
| **Transportes MCP** (`RAG.Host`): Streamable HTTP em `/mcp` (padrão) e modo STDIO no mesmo executável, com logs em stderr para manter o canal de protocolo exclusivo | Autorização por identidade e observabilidade |
| **Ingestão em background** (`RAG.Host` + `RAG.Ingestion`): `IngestionWorker` (`BackgroundService`) com `IngestionCoordinator`, lease por escopo em `ingestion_locks` e estado por fonte em `ingestion_state`; reconciliação periódica por hash de conteúdo | Observabilidade (OpenTelemetry) |
| **Segurança**: auditoria transacional em `audit_log` (gravação atômica com a operação) e autorização por escopo via `IScopeAuthorizer`, com parâmetro `identity` nas ferramentas MCP | MCP Client |
| **Observabilidade**: OpenTelemetry com traces/métricas do ASP.NET Core, `ActivitySource`/`Meter` de domínio e exporter OTLP configurável (desligado por padrão) | MCP Client |

> Um Harness já consegue se conectar (endpoint MCP responde `initialize` e divulga as 8 ferramentas, verificado por teste de integração), a ingestão roda em background, as operações sensíveis são auditadas e a observabilidade pode ser ativada por configuração. Resta apenas o MCP Client, hoje sem demanda interna.

## Arquitetura

| Projeto | Responsabilidade |
|---------|------------------|
| `src/RAG.Domain` | Entidades, regras de negócio e contratos centrais (sem dependência de infraestrutura) |
| `src/RAG.Application` | Casos de uso e orquestração |
| `src/RAG.Infrastructure` | SQLite (WAL + FTS5), embeddings e implementações externas |
| `src/RAG.Memory` | Classificação, consolidação, conflitos, histórico e recuperação de memórias |
| `src/RAG.Retrieval` | Busca lexical, semântica, híbrida, filtros e ranking |
| `src/RAG.Ingestion` | Descoberta de fontes locais, extração, chunking e indexação |
| `src/RAG.MCP.Server` | Ferramentas e recursos MCP disponibilizados aos Harnesses |
| `src/RAG.Host` | Composição de dependências, endpoints HTTP e processos em background |

Regras de dependência garantidas por `tests/RAG.Architecture.Tests`: `RAG.Domain` não depende de projetos; nenhum projeto de `src` referencia `RAG.Host`; `RAG.MCP.Server` não referencia `RAG.Infrastructure`; o grafo de referências não contém ciclos.

## Requisitos

- [.NET SDK 10.0](https://dotnet.microsoft.com/download) (versão fixada em `global.json`, com `rollForward: latestFeature`)

## Build, testes e execução

```powershell
dotnet restore
dotnet build
dotnet test
dotnet run --project src/RAG.Host
```

Verificação rápida do host:

```powershell
Invoke-RestMethod http://localhost:5054/health
```

### Conexão de um Harness

O servidor MCP fica disponível em `http://localhost:5054/mcp` (transporte Streamable HTTP). Para iniciar o mesmo executável em modo STDIO — para Harnesses que sobem o servidor como processo local — use:

```powershell
$env:Rag__Transport = "stdio"
dotnet run --project src/RAG.Host
```

Nesse modo o Kestrel não é iniciado e todos os logs vão para `stderr`, mantendo o `stdout` reservado ao protocolo JSON-RPC.

## Configuração

Seção `Rag` no `appsettings.json` (valores default mantêm o sistema executável sem configuração obrigatória):

| Chave | Default | Descrição |
|-------|---------|-----------|
| `Rag:DatabasePath` | `%LOCALAPPDATA%\RAG\rag.db` | Banco SQLite local |
| `Rag:Transport` | `http` | Transporte MCP: `http` (Streamable HTTP) ou `stdio` |
| `Rag:McpEndpoint` | `/mcp` | Caminho do endpoint MCP no modo HTTP |
| `Rag:Embeddings:Provider` | `hashing` | Provider de embeddings local (determinístico) |
| `Rag:Retrieval:MaxResults` | `10` | Limite padrão de resultados devolvidos |
| `Rag:Retrieval:MaxResultsCeiling` | `50` | Teto rígido de resultados |
| `Rag:Ingestion:Enabled` | `true` | Liga/desliga a ingestão em background |
| `Rag:Ingestion:IntervalSeconds` | `300` | Intervalo entre ciclos de reconciliação |
| `Rag:Ingestion:LeaseSeconds` | `120` | Duração do lease por escopo (recuperação após queda de processo) |
| `Rag:Authorization:Enabled` | `false` | Ativa autorização por identidade |
| `Rag:Authorization:Identities` | `{}` | Mapa de identidade para escopos autorizados |
| `Rag:Observability:Enabled` | `false` | Ativa traces e métricas com exporter OTLP |
| `Rag:Observability:OtlpEndpoint` | `http://localhost:4317` | Endpoint OTLP do coletador |
| `Rag:Observability:ServiceName` | `rag-memory` | Nome do serviço em traces e métricas |

Segredos e configurações locais usam `.env` ou variáveis de ambiente — nunca versionados (o `.gitignore` padrão .NET já cobre `.env`).

## Documentação

A documentação de arquitetura, decisões (ADRs) e contrato MCP está em `Docs/` (`architecture/`, `decisions/`, `protocol/`). Por decisão registrada na ADR-0006, essa pasta está **fora do versionamento** neste repositório: os documentos existem localmente e não são publicados no GitHub.

## Roadmap

1. Núcleo de domínio
2. Persistência (SQLite + FTS5)
3. Ingestão local
4. Processamento e embeddings
5. Recuperação híbrida
6. Memória evolutiva
7. Servidor MCP
8. Host HTTP (Streamable HTTP)
9. Worker
10. MCP Client
11. Segurança e observabilidade avançadas

## Contribuição

Pull requests são bem-vindos. Antes de abrir um PR, execute `dotnet build` e `dotnet test` localmente e não inclua segredos nem artefatos de build (`bin/`, `obj/` já estão ignorados).
