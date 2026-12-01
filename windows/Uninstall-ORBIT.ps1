#requires -RunAsAdministrator
$ErrorActionPreference = "Stop"
$Service = "ORBITCompanion"
if (Get-Service $Service -ErrorAction SilentlyContinue) {
    Stop-Service $Service -Force -ErrorAction SilentlyContinue
    sc.exe delete $Service | Out-Null
}
Get-NetFirewallRule -DisplayName "ORBIT Companion (Tailscale)" -ErrorAction SilentlyContinue | Remove-NetFirewallRule
Remove-Item (Join-Path $env:ProgramFiles "ORBIT") -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "ORBIT companion removed. Pairing config retained at $env:ProgramData\ORBIT." -ForegroundColor Green
