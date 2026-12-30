# MCP_RAG

Projeto para um servidor **MCP (Model Context Protocol)** integrado a um pipeline de **RAG (Retrieval-Augmented Generation)** escalável em **.NET**, voltado a expor ferramentas de indexação e consulta de conhecimento para clientes compatíveis com MCP.

## Visão geral

A ideia é combinar:

- **MCP** para padronizar a descoberta e a invocação de ferramentas (`tools`), recursos (`resources`) e prompts por assistentes/agentes;
- **RAG** para recuperar trechos relevantes de uma base de conhecimento e fundar as respostas do modelo em contexto verificável;
- **Escalabilidade** por meio de ingestão em lotes, chunks configuráveis, índice vetorial persistente e consultas assíncronas.

> Estado atual: repositório inicial em estruturação. A arquitetura e os comandos abaixo descrevem o plano do projeto e serão ajustados conforme a implementação avança.

## Estrutura planejada

```text
MCP_RAG/
├── src/
│   ├── McpRag.Server/        # Host MCP e registro de tools/resources
│   ├── McpRag.Ingestion/     # Leitura, chunking e indexação de documentos
│   └── McpRag.Retrieval/     # Embeddings, busca vetorial e reranking
├── tests/                    # Testes unitários e de integração
├── .gitignore
└── README.md
```

## Pré-requisitos

- [.NET SDK 10.0](https://dotnet.microsoft.com/download) ou superior
- Provedor de embeddings e índice vetorial (ex.: PostgreSQL + pgvector, Azure AI Search ou outro backend configurável)
- Chaves de API configuradas via variáveis de ambiente (não versionar segredos)

## Configuração

```powershell
# Exemplo de variáveis de ambiente (use um arquivo .env local, ignorado pelo Git)
$env:OPENAI_API_KEY = "sua-chave"
$env:VECTOR_STORE_CONNECTION = "sua-string-de-conexao"
```

## Build e execução

```powershell
dotnet restore
dotnet build
dotnet test
dotnet run --project src/McpRag.Server
```

Após a implementação do host MCP, configure o servidor no cliente MCP (por exemplo, via `stdio` ou `HTTP/SSE`, conforme o transporte adotado).

## Roadmap

- [ ] Definir contrato das tools MCP (`ingest`, `search`, `ask`)
- [ ] Pipeline de ingestão com chunking e metadados
- [ ] Integração com índice vetorial persistente
- [ ] Busca híbrida (vetorial + lexical) e reranking
- [ ] Testes de integração e observabilidade

## Contribuição

Issues e pull requests são bem-vindos. Antes de abrir um PR, rode `dotnet build` e `dotnet test` localmente e não inclua segredos nem artefatos de build.
