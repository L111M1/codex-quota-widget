$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$builtExe = & (Join-Path $projectRoot 'scripts\build.ps1') | Select-Object -Last 1
$installDir = Join-Path $env:LOCALAPPDATA 'CodexQuotaWidget'
$installExe = Join-Path $installDir 'CodexQuotaWidget.exe'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

New-Item -ItemType Directory -Force -Path $installDir | Out-Null
$running = Get-Process CodexQuotaWidget -ErrorAction SilentlyContinue
if ($running) {
    $running | Stop-Process -Force
    $running | Wait-Process -Timeout 5 -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 300
}

Copy-Item -LiteralPath $builtExe -Destination $installExe -Force
Set-ItemProperty -Path $runKey -Name 'CodexQuotaWidget' -Value ('"' + $installExe + '" --watch')
Start-Process -FilePath $installExe -ArgumentList '--watch' -WindowStyle Hidden

Write-Output "INSTALLED=$installExe"
Write-Output 'AUTOSTART=enabled'
