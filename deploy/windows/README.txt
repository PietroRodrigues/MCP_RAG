ALMA — Memória Persistente para Harnesses MCP
==============================================

Conteúdo do pacote:
  alma.exe              CLI global (start/stop/status/logs/doctor/source/credential/network/...)
  Alma.Service.exe      Serviço central (RAG + MCP Streamable HTTP) executado em background
  Alma.Tray.Windows.exe Ícone de bandeja com estado do serviço (opcional)
  appsettings.json      Configuração do serviço
  install.ps1           Instala por usuário (%LOCALAPPDATA%\Alma\bin + PATH)
  uninstall.ps1         Remove binários e PATH (dados preservados)

Instalação (PowerShell):
  .\install.ps1
Depois, em um NOVO terminal:
  alma start
  alma
  alma doctor

Conexão de Harnesses (MCP):
  STDIO:  comando: alma  args: ["mcp"]      (inicia o serviço sob demanda)
  HTTP:   http://127.0.0.1:5054/mcp        (Streamable HTTP)

Atualização:
  1. Substitua os binários (ou rode `alma update` a partir do novo pacote)
  2. Dados, fontes, credenciais e logs NUNCA são removidos pela atualização
  3. Backup automático do banco em %LOCALAPPDATA%\Alma\backups antes de atualizar

Onde ficam os dados: %LOCALAPPDATA%\Alma (data/logs/backups/runtime)
Rede local: `alma network enable --host <IP> --cert <pfx>` (HTTPS + auth obrigatórios)
