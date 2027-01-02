# Instala o ALMA por usuario: %LOCALAPPDATA%\Alma\bin + PATH do usuario (sem duplicar)
# Compativel com Windows PowerShell 5.1 e PowerShell 7+.
$ErrorActionPreference = 'Stop'
$target = Join-Path $env:LOCALAPPDATA 'Alma\bin'
New-Item -ItemType Directory -Force -Path $target | Out-Null

$source = $PSScriptRoot
if ([string]::IsNullOrEmpty($source)) { $source = Split-Path -Parent $MyInvocation.MyCommand.Path }

Copy-Item -Path (Join-Path $source '*') -Destination $target -Recurse -Force -Exclude 'install.ps1','uninstall.ps1','README.txt'

$userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
if ($null -eq $userPath) { $userPath = '' }
$entries = $userPath -split ';' | Where-Object { $_ }
if ($entries -notcontains $target) {
    $updated = (@($entries) + @($target)) -join ';'
    [Environment]::SetEnvironmentVariable('Path', $updated, 'User')
    Write-Host "ALMA instalado em $target e PATH do usuario atualizado."
} else {
    Write-Host "ALMA instalado em $target (PATH ja continha a entrada)."
}
Write-Host 'Abra um NOVO terminal e execute: alma start'
