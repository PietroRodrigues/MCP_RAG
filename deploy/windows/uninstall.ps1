# Desinstala o ALMA (binarios + PATH). Dados em %LOCALAPPDATA%\Alma sao PRESERVADOS.
$ErrorActionPreference = 'Stop'
$target = Join-Path $env:LOCALAPPDATA 'Alma\bin'

# tenta parar o servico pela CLI instalada
$alma = Join-Path $target 'alma.exe'
if (Test-Path $alma) { & $alma stop | Out-Null }

$userPath = [Environment]::GetEnvironmentVariable('Path', 'User') ?? ''
$entries = $userPath -split ';' | Where-Object { $_ -and ($_.TrimEnd('\') -ne $target.TrimEnd('\')) }
[Environment]::SetEnvironmentVariable('Path', ($entries -join ';'), 'User')

if (Test-Path $target) { Remove-Item -Path $target -Recurse -Force }
Write-Host 'ALMA desinstalado. Dados em %LOCALAPPDATA%\Alma preservados (remova manualmente se desejar).'
