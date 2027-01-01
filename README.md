# MCP_RAG

Plataforma local de memória persistente e recuperação de conhecimento (RAG), desenvolvida em C#/.NET 10 e disponibilizada a agentes compatíveis com o Model Context Protocol (MCP).

O projeto **não implementa um Harness**. Ele funciona como um serviço independente que oferece memória e pesquisa a OpenCode, Claude Code, Codex e outros clientes MCP.

> **Estado: protótipo funcional, ainda não pronto para exposição em rede ou uso multiusuário.** O transporte MCP e as operações de memória estão implementados. Há pendências importantes de segurança, gerenciamento de fontes e qualidade semântica descritas abaixo.

## O que o sistema faz

- Persiste memórias por escopo/projeto em SQLite.
- Classifica candidatos a memória por heurísticas, avalia confiança e importância.
- Detecta duplicatas e relacionamentos aproximados; registra versões e auditoria.
- Indexa arquivos de fontes locais autorizadas por um pipeline em background.
- Divide documentos em fragmentos (chunks), calcula hash SHA-256 e evita reprocessamento de conteúdo inalterado.
- Oferece busca lexical com SQLite FTS5 e fusão de resultados com uma pontuação vetorial por cosseno.
- Expõe ferramentas MCP para salvar, atualizar, descartar e consultar memórias, além de pesquisar documentos.
- Suporta Streamable HTTP e STDIO.

O RAG não lê automaticamente o histórico de conversas de um Harness. O agente precisa chamar as ferramentas MCP para registrar informações relevantes. A classificação e a consolidação após o envio são automáticas, mas a captura da conversa não é.

## Estado de implementação

| Componente | Estado |
|---|---|
| Domínio, casos de uso e separação em projetos | Implementado |
| Persistência SQLite, WAL e migrações versionadas | Implementado |
| Memórias, versões e auditoria | Implementado |
| Ingestão local incremental em background | Implementado no pipeline |
| Busca lexical FTS5 | Implementada |
| Vetores por hashing de tokens | Implementados como aproximação local |
| Busca híbrida e ranking | Implementados |
| MCP Server com oito ferramentas | Implementado |
| Streamable HTTP e STDIO | Implementados |
| MCP Client para consumir outros servidores | Não implementado |
| Interface/API de administração para cadastrar e autorizar fontes | **Não implementada** |
| Autenticação HTTP confiável e validação de Origin | **Pendente** |
| Embeddings semânticos com modelo local (ex.: ONNX) | Não implementados |

**Limitação importante da ingestão:** o código possui persistência e pipeline de fontes, mas não expõe uma ferramenta MCP, endpoint administrativo ou CLI para o usuário cadastrar e autorizar diretórios. Portanto, a ingestão de documentos não está pronta para configuração normal pelo usuário. Não edite o banco manualmente como procedimento de uso.

**Limitação semântica:** o provider atual, `HashingEmbeddingProvider`, transforma tokens em vetores por hashing. Isso é determinístico e local, mas não equivale a embeddings produzidos por um modelo de linguagem. Não compreende sinônimos ou relações conceituais de forma confiável. A opção `Rag:Embeddings:Provider` ainda não seleciona providers alternativos; a composição atual registra o provider de hashing diretamente.

## Arquitetura

```text
Harnesses MCP
(OpenCode / Claude Code / Codex / outros)
                 |
          MCP Streamable HTTP
             ou STDIO
                 |
             RAG.Host
                 |
          RAG.MCP.Server
                 |
     Application / Memory / Retrieval
                 |
       Ingestion / Infrastructure
                 |
       SQLite local + FTS5 + vetores
```

| Projeto | Responsabilidade |
|---|---|
| `RAG.Domain` | Entidades, regras de negócio e contratos |
| `RAG.Application` | Casos de uso |
| `RAG.Infrastructure` | SQLite, persistência, embeddings e consultas |
| `RAG.Memory` | Classificação, consolidação e ciclo de vida das memórias |
| `RAG.Retrieval` | Recuperação lexical, vetorial e ranking |
| `RAG.Ingestion` | Descoberta, extração, fragmentação e indexação de fontes |
| `RAG.MCP.Server` | Ferramentas MCP |
| `RAG.Host` | Composição, host HTTP, STDIO e worker |

O MCP Server é a fronteira de integração com Harnesses. O RAG não executa comandos de terminal, não controla IDEs e não substitui as ferramentas do Harness.

## Requisitos

- .NET SDK 10.0.400 ou versão compatível com o `global.json`.
- Windows, Linux ou macOS com suporte ao .NET 10.
- Nenhum serviço externo é necessário para a persistência atual.

## Compilar, testar e executar

Na raiz do repositório:

```bash
dotnet restore
dotnet build RAG.sln -c Release
dotnet test RAG.sln -c Release
dotnet run --project src/RAG.Host/RAG.Host.csproj --launch-profile http
```

Com o perfil HTTP, o host utiliza `http://localhost:5054`.

- Health check: `http://localhost:5054/health`
- Endpoint MCP Streamable HTTP: `http://localhost:5054/mcp`

O banco padrão fica em `%LOCALAPPDATA%/RAG/rag.db` no Windows ou no diretório equivalente de dados locais do usuário nos demais sistemas.

## Conectar um Harness

Use **Streamable HTTP** quando vários Harnesses precisarem acessar a mesma instância do RAG. Inicie o host uma vez e configure cada cliente para apontar para:

```text
http://127.0.0.1:5054/mcp
```

No OpenCode, Claude Code, Codex ou outro Harness, adicione um servidor MCP remoto do tipo HTTP/Streamable HTTP usando essa URL. O formato exato da configuração varia por Harness; não existe um único arquivo de configuração universal.

### STDIO

Use STDIO quando o Harness precisar iniciar o servidor como processo filho. Compile primeiro:

```powershell
dotnet build .\src\RAG.Host\RAG.Host.csproj -c Release
```

Configure o cliente MCP para executar o DLL compilado com:

- **Command:** `dotnet`
- **Arguments:** caminho absoluto para `src/RAG.Host/bin/Release/net10.0/RAG.Host.dll`
- **Environment:** `Rag__Transport=stdio`

Exemplo PowerShell para testar manualmente:

```powershell
$env:Rag__Transport = "stdio"
dotnet .\src\RAG.Host\bin\Release\net10.0\RAG.Host.dll
```

Não use o modo STDIO como servidor compartilhado central. Cada cliente STDIO inicia seu próprio processo. Para múltiplos Harnesses compartilhando uma instância, prefira HTTP.

## Ferramentas MCP disponíveis

| Ferramenta | Finalidade |
|---|---|
| `memory_save` | Enviar um conhecimento para classificação e persistência |
| `memory_update` | Atualizar uma memória existente |
| `memory_forget` | Descartar logicamente uma memória |
| `memory_search` | Pesquisar memórias por texto e filtros |
| `memory_retrieve` | Recuperar uma memória por identificador |
| `memory_context` | Recuperar memórias ativas e metadados de documentos de um escopo |
| `rag_search` | Pesquisar fragmentos de documentos indexados |
| `rag_get_source` | Recuperar fragmentos de um documento pela origem |

### Exemplos de chamadas

Salvar uma decisão arquitetural:

```json
{
  "content": "O projeto utiliza SQLite para persistência local.",
  "projectScope": "PiCode",
  "category": "Semantic",
  "importance": 0.8
}
```

Pesquisar memórias:

```json
{
  "query": "decisões sobre persistência",
  "projectScope": "PiCode",
  "maxResults": 10
}
```

Os nomes e tipos exatos dos parâmetros devem ser consultados na descrição das ferramentas MCP retornada pelo servidor. O Harness deve fornecer o escopo correto em cada chamada.

## Como a memória funciona

1. O Harness envia uma informação relevante por `memory_save`.
2. O pipeline valida o conteúdo, classifica por heurística e calcula/recebe confiança.
3. O sistema procura registros semelhantes no mesmo escopo.
4. Duplicatas muito próximas podem ser consolidadas; informações com confiança baixa ou relacionamento intermediário podem ficar pendentes de revisão.
5. A memória e suas alterações são persistidas e auditadas.
6. Outros Harnesses conectados ao mesmo banco podem consultar o conhecimento autorizado.

**Atenção:** `memory_forget` realiza exclusão lógica (descarte) e preserva o histórico em `memory_versions`. Não é uma exclusão física/irrecuperável dos dados.

## Configuração principal

As opções ficam na seção `Rag` de `src/RAG.Host/appsettings.json` e podem ser sobrescritas por variáveis de ambiente.

| Chave | Padrão | Descrição |
|---|---|---|
| `Rag:DatabasePath` | Diretório local do usuário | Arquivo SQLite |
| `Rag:Transport` | `http` | `http` ou `stdio` |
| `Rag:McpEndpoint` | `/mcp` | Rota MCP HTTP |
| `Rag:Embeddings:Provider` | `hashing` | Provider atual de hashing |
| `Rag:Retrieval:MaxResults` | `10` | Resultados padrão |
| `Rag:Retrieval:MaxResultsCeiling` | `50` | Limite máximo |
| `Rag:Ingestion:Enabled` | `true` | Ativa o worker |
| `Rag:Ingestion:IntervalSeconds` | `300` | Intervalo de reconciliação |
| `Rag:Authorization:Enabled` | `false` | Autorização por escopo (incompleta para ambiente não confiável) |
| `Rag:Observability:Enabled` | `false` | Exportação OpenTelemetry |

## Segurança — restrições atuais

- A autorização está desativada por padrão. Nesse modo, qualquer cliente que alcance o endpoint pode consultar e alterar os escopos.
- O campo `identity` das ferramentas é um argumento fornecido pelo próprio cliente, não uma identidade autenticada. Não o considere mecanismo seguro de autenticação.
- O host ainda precisa implementar autenticação HTTP real, derivar a identidade do principal autenticado, validar o cabeçalho `Origin` e restringir hosts/origens antes de qualquer exposição em rede.
- Mantenha o servidor restrito ao loopback e use-o apenas em ambiente local confiável enquanto essas correções estiverem pendentes.
- A revogação de uma fonte precisa ser aplicada também às consultas de documentos; a implementação atual não filtra todas as buscas por `sources.is_authorized`.
- A validação de caminhos deve cobrir links simbólicos em diretórios ancestrais, não apenas o arquivo final.

Não exponha a porta MCP à rede pública nem a outros usuários neste estágio.

## Testes e validação

A Solution contém seis projetos de teste: Domain, Application, Integration, Architecture, Ingestion e MCP. O commit de implementação registra 184 testes aprovados em Debug/Release com `CI=true`. Isso é informação registrada no commit; não representa uma execução independente nesta documentação. O repositório não possui workflow GitHub Actions versionado no momento.

Os testes cobrem regras de domínio, persistência, concorrência SQLite, ingestão, composição do host, contrato das ferramentas e descoberta das ferramentas via endpoint MCP. A cobertura HTTP ponta a ponta ainda deve ser ampliada para autenticação, chamadas reais de ferramentas, múltiplos clientes e revogação de fontes.

## Próximas prioridades

1. Corrigir segurança do endpoint HTTP: autenticação real, validação de Origin e restrição de host.
2. Fazer a autorização usar identidade autenticada, nunca argumento livre do cliente.
3. Filtrar documentos e chunks por fonte autorizada e status indexado; garantir que arquivos removidos ou fontes revogadas não continuem aparecendo na busca.
4. Implementar uma interface administrativa segura para cadastrar, autorizar e revogar fontes locais.
5. Implementar embeddings semânticos locais reais e seleção efetiva de provider.
6. Ampliar testes de integração MCP e cenários de concorrência.
7. Implementar exclusão física/expurgo quando o requisito de privacidade exigir remoção definitiva.
8. Avaliar indexação vetorial aproximada quando o volume de dados justificar.

## Escopo futuro

O MCP Client para consumir outros servidores MCP é uma extensão futura e não é necessário para o RAG funcionar como MCP Server. Integrações com ferramentas de desenvolvimento permanecem sob responsabilidade do Harness.
