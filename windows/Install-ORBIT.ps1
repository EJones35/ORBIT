#requires -RunAsAdministrator
$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Project = Join-Path $Root "ORBIT.Companion"
$Install = Join-Path $env:ProgramFiles "ORBIT"
$Data = Join-Path $env:ProgramData "ORBIT"
$Service = "ORBITCompanion"
$RelaySecretFile = Join-Path (Split-Path -Parent $Root) ".secrets\orbit-registration-secret.txt"
$RelayUrl = "https://orbit-relay.scratchdb.workers.dev"

Write-Host "ORBIT Windows companion installer" -ForegroundColor Cyan
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw ".NET 10 SDK is required." }
if (-not (dotnet --list-sdks | Select-String "^10\.")) { throw ".NET 10 SDK was not found." }
if (-not (Test-Path $RelaySecretFile)) { throw "Run cloudflare\Setup-Cloudflare.ps1 first; the relay secret is missing." }
$registrationSecret = (Get-Content $RelaySecretFile -Raw).Trim()
if ($registrationSecret.Length -lt 32) { throw "The relay registration secret is invalid." }

New-Item -ItemType Directory -Force -Path $Install,$Data | Out-Null
$configPath = Join-Path $Data "config.json"
$existing = if (Test-Path $configPath) { Get-Content $configPath -Raw | ConvertFrom-Json } else { $null }
if (-not $existing -or [string]::IsNullOrWhiteSpace($existing.token)) {
    $bytes = New-Object byte[] 32
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($bytes)
    $rng.Dispose()
    $pairingToken = [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+','-').Replace('/','_')
} else { $pairingToken = $existing.token }

$cloudflared = Join-Path $Install "cloudflared.exe"
if (-not (Test-Path $cloudflared)) {
    Write-Host "Downloading Cloudflare Tunnel client..."
    Invoke-WebRequest -Uri "https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-windows-amd64.exe" -UseBasicParsing -OutFile $cloudflared
}
@{
    token = $pairingToken
    listenUrl = "http://127.0.0.1:8765"
    relayUrl = $RelayUrl
    registrationSecret = $registrationSecret
    cloudflaredPath = $cloudflared
} | ConvertTo-Json | Set-Content -Encoding UTF8 $configPath
icacls $configPath /inheritance:r /grant:r "SYSTEM:F" "Administrators:F" | Out-Null

if (Get-Service $Service -ErrorAction SilentlyContinue) {
    Write-Host "Stopping existing ORBIT companion before updating..."
    Stop-Service $Service -Force -ErrorAction SilentlyContinue
    sc.exe delete $Service | Out-Null
    Start-Sleep -Seconds 2
}
Write-Host "Publishing self-contained Windows companion..."
dotnet publish $Project -c Release -r win-x64 --self-contained true -o $Install
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }
$binaryPath = '"' + (Join-Path $Install "ORBIT.Companion.exe") + '"'
New-Service -Name $Service -BinaryPathName $binaryPath -DisplayName "ORBIT Companion" -Description "ORBIT private device companion and Cloudflare Quick Tunnel" -StartupType Automatic
Start-Service $Service

Write-Host ""
Write-Host "ORBIT Companion installed and running." -ForegroundColor Green
Write-Host "Stable relay: $RelayUrl"
Write-Host "Pairing token: $pairingToken" -ForegroundColor Yellow
Write-Host "Token also stored in $configPath"
Write-Host "The service starts automatically with Windows and reconnects its Quick Tunnel."
