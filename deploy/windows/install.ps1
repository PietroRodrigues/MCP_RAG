# Instala o ALMA por usuario: %LOCALAPPDATA%\Alma\bin + PATH do usuario (sem duplicar)
$ErrorActionPreference = 'Stop'
$target = Join-Path $env:LOCALAPPDATA 'Alma\bin'
New-Item -ItemType Directory -Force -Path $target | Out-Null

$source = $PSScriptRoot
if ([string]::IsNullOrEmpty($source)) { $source = Split-Path -Parent $MyInvocation.MyCommand.Path }

Copy-Item -Path (Join-Path $source '*') -Destination $target -Recurse -Force -Exclude 'install.ps1','uninstall.ps1','README.txt'

$userPath = [Environment]::GetEnvironmentVariable('Path', 'User') ?? ''
$entries = $userPath -split ';' | Where-Object { $_ }
if ($entries -notcontains $target) {
    [Environment]::SetEnvironmentVariable('Path', (($entries + $target) -join ';'), 'User')
    Write-Host "ALMA instalado em $target e PATH do usuario atualizado."
} else {
    Write-Host "ALMA instalado em $target (PATH ja continha a entrada)."
}
Write-Host 'Abra um NOVO terminal e execute: alma start'
