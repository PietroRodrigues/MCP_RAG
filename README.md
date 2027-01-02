# ALMA — Memória persistente e conhecimento para Harnesses MCP

O ALMA é um **serviço local independente de memória persistente e recuperação de conhecimento**,
administrável por CLI (`alma`) e por ícone de bandeja, que qualquer Harness compatível com
[Model Context Protocol](https://modelcontextprotocol.io) conecta via **STDIO (ponte) ou Streamable HTTP**.

**O ALMA é o serviço. Os Harnesses são clientes.** Ele não cria agentes nem interfaces de desenvolvimento.

## O que faz

- Memória persistente por projeto (SQLite + WAL, 100% local): `memory_save/update/forget/search/retrieve/context`.
- Recuperação sobre documentos indexados (FTS5 + embeddings locais, fusão RRF): `rag_search`, `rag_get_source`.
- Ingestão em background com fontes locais autorizadas (traversal/symlinks guardados).
- Ciclo de vida de serviço: start/stop/restart idempotentes, health/readiness reais, PID preciso, encerramento gracioso.
- Segurança: autenticação Bearer por Harness (tokens opacos validados no servidor), escopos/permissões por credencial,
  revogação, validação de Origin/Host, proteção DNS rebinding, rate limiting em rede, HTTPS em LAN.
- Observabilidade opcional (OpenTelemetry/OTLP) e diagnósticos (`alma doctor`).

## O que NÃO faz

- Não cria agentes, prompts ou Harnesses.
- Não faz descoberta/ingestão pela internet — apenas fontes locais cadastradas.
- Não implementa OAuth 2.1 (spec MCP de autorização): usa Bearer proprietário (ADR-0012).
- Não deve ficar exposto à internet pública — para acesso remoto, use VPN (ver docs).

## Instalação

Pré-requisito: **Windows 10/11 x64** (a distribuição é self-contained — não requer .NET instalado).

1. Baixe o pacote `ALMA-<versão>-win-x64.zip` (GitHub Release ou artifact do CI).
2. Descompacte e execute:

```powershell
.\install.ps1
```

Isso instala em `%LOCALAPPDATA%\Alma\bin` e adiciona ao PATH do usuário (sem duplicar).
Abra um **novo terminal** e valide:

```powershell
alma version
alma doctor
```

## Iniciar / parar / status

```powershell
alma start      # inicia em background e aguarda prontidão real (health + banco)
alma status     # estado real (processo + health check), não apenas "processo ativo"
alma restart
alma stop       # encerramento gracioso (timeout → finalização controlada)
alma logs [--follow]
alma doctor
```

Também há o **ícone de bandeja** (`Alma.Tray.Windows.exe`): estados visuais (executando/parado/
inicializando/recuperação/falha), iniciar/parar/reiniciar, logs, verificação MCP, autostart e
"Abrir ao iniciar". O "Sair" da bandeja encerra **somente a interface**.

### Início automático com o Windows

```powershell
alma autostart enable    # Tarefa Agendada por usuário (sem privilégios administrativos)
alma autostart disable
alma autostart status
```

## Conectar um Harness (MCP)

### STDIO (recomendado) — inicia o serviço sob demanda

| Harness | Configuração |
|---|---|
| OpenCode | `opencode.json`: `"mcp": { "alma": { "type": "local", "command": ["alma", "mcp"] } }` |
| Claude Code | `claude mcp add alma -- alma mcp` (ou `.mcp.json` com `mcpServers`) |
| Codex | `~/.codex/config.toml`: `[mcp_servers.alma]` `command = "alma"` `args = ["mcp"]` |
| Genérico | `command: alma`, `args: ["mcp"]` |

A ponte encaminha o protocolo ao serviço HTTP **compartilhado** (vários Harnesses, mesmos dados).
Fechar o Harness **não** encerra o serviço.

### Streamable HTTP direto

```text
Endpoint: http://127.0.0.1:5054/mcp
Headers:  Accept: application/json, text/event-stream
Sessão:   Mcp-Session-Id retornado no initialize
```

## Fontes locais de conhecimento

```powershell
alma source add "E:\MeusProjetos\PiCode" --scope PiCode
alma source list
alma source status <id>
alma source revoke <id>    # para de alimentar ingestão e consulta
alma source remove <id>    # remove o cadastro (dados derivados ficam ocultos, não apagados)
```

Somente operação administrativa local (CLI) — nenhum Harness cadastra fontes.

## Rede local (LAN)

Por padrão o serviço escuta **apenas loopback**. Acesso em LAN é explícito e seguro:

```powershell
alma network enable --host <IP-da-máquina> --cert <certificado.pfx> [--password <senha>] [--port 5054]
alma restart
alma network status
alma network disable
```

O host **recusa iniciar** em LAN sem: autenticação habilitada, HTTPS (PFX) e interface explícita
(`0.0.0.0` é rejeitado). Rate limiting por IP ativo no modo LAN. Acesso externo à LAN: use VPN.

## Credenciais por Harness

```powershell
alma credential create opencode --scope PiCode [--expires-in-hours 720]
# TOKEN exibido UMA única vez. No Harness (ponte): defina ALMA_MCP_TOKEN antes de iniciar.
alma credential list
alma credential revoke <id>
```

Escopos e permissões vêm das claims validadas no servidor — o cliente não informa identidade.

## Logs, dados e backup

```text
%LOCALAPPDATA%\Alma\
├── data\      rag.db + chave protegida (DPAPI)
├── logs\      service-YYYYMMDD.log (capturado pelo gerenciador)
├── backups\   backups automáticos do SQLite (antes de cada `alma update`)
├── runtime\   service.pid
└── bin\       instalação
```

## Atualização

```powershell
alma update    # para o serviço, faz BACKUP do SQLite, troca binários e reinicia
```

Memórias, documentos, fontes, credenciais e logs **jamais** são removidos pela atualização
(`alma uninstall --purge-data` exige confirmação interativa para apagar dados).

## Desenvolvimento

```powershell
dotnet build RAG.sln -c Debug
dotnet test RAG.sln -c Debug
dotnet build RAG.sln -c Release
dotnet test RAG.sln -c Release
```

Estrutura: `src/Alma.CLI` (comando global), `src/Alma.Service` (processo central), `src/Alma.Tray.Windows`
(bandeja), `src/Alma.ProcessManager` + `src/Alma.Contracts` (ciclo de vida/contratos), `src/RAG.Host`
(bootstrap do serviço MCP/RAG), `src/RAG.*` (domínio, memória, ingestão, recuperação, MCP Server, infra).

## Estado do projeto

Consulte `docs/PENDENCIAS_E_CLI.md` (plano mestre por fases), `Docs/architecture/` (plano/ADRs) e
`docs/decisions/ADR-*.md`. Limitações conhecidas estão documentadas (OAuth 2.1 não implementado —
Bearer proprietário; autostart por Tarefa Agendada por usuário; ver ADR-0012).
