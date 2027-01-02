# Desinstala o ALMA (binarios + PATH). Dados em %LOCALAPPDATA%\Alma sao PRESERVADOS.
# Compativel com Windows PowerShell 5.1 e PowerShell 7+.
$ErrorActionPreference = 'Stop'
$target = Join-Path $env:LOCALAPPDATA 'Alma\bin'

$alma = Join-Path $target 'alma.exe'
if (Test-Path $alma) { & $alma stop | Out-Null }

$userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
if ($null -eq $userPath) { $userPath = '' }
$entries = $userPath -split ';' | Where-Object { $_ -and ($_.TrimEnd('\') -ne $target.TrimEnd('\')) }
[Environment]::SetEnvironmentVariable('Path', (@($entries) -join ';'), 'User')

if (Test-Path $target) { Remove-Item -Path $target -Recurse -Force }
Write-Host 'ALMA desinstalado. Dados em %LOCALAPPDATA%\Alma preservados (remova manualmente se desejar).'
