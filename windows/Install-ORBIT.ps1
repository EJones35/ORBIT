#requires -RunAsAdministrator
$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Project = Join-Path $Root "ORBIT.Companion"
$Install = Join-Path $env:ProgramFiles "ORBIT"
$Data = Join-Path $env:ProgramData "ORBIT"
$Service = "ORBITCompanion"
Write-Host "ORBIT Windows companion installer" -ForegroundColor Cyan
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw ".NET 10 SDK is required. Install it from https://dotnet.microsoft.com/download/dotnet/10.0 and rerun." }
if (-not (dotnet --list-sdks | Select-String "^10\.")) { throw ".NET 10 SDK was not found. Install .NET 10 SDK and rerun." }
New-Item -ItemType Directory -Force -Path $Install,$Data | Out-Null
$configPath = Join-Path $Data "config.json"
if (-not (Test-Path $configPath)) {
    $bytes = New-Object byte[] 32
    [Security.Cryptography.RandomNumberGenerator]::Fill($bytes)
    $token = [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+','-').Replace('/','_')
    @{ token=$token; listenUrl="http://127.0.0.1:8765" } | ConvertTo-Json | Set-Content -Encoding UTF8 $configPath
}
Write-Host "Publishing self-contained Windows companion..."
dotnet publish $Project -c Release -r win-x64 --self-contained true -o $Install
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }
if (Get-Service $Service -ErrorAction SilentlyContinue) {
    Stop-Service $Service -Force -ErrorAction SilentlyContinue
    sc.exe delete $Service | Out-Null
    Start-Sleep -Seconds 2
}
$binaryPath = '"' + (Join-Path $Install "ORBIT.Companion.exe") + '"'
New-Service -Name $Service -BinaryPathName $binaryPath -DisplayName "ORBIT Companion" -Description "ORBIT private device companion" -StartupType Automatic
Start-Service $Service
$config = Get-Content $configPath -Raw | ConvertFrom-Json
Write-Host ""
Write-Host "ORBIT Companion installed and running." -ForegroundColor Green
Write-Host "Pairing token: $($config.token)" -ForegroundColor Yellow
Write-Host "Config file: $configPath"
if (Get-Command tailscale -ErrorAction SilentlyContinue) {
    Write-Host "To enable private HTTPS access, run: tailscale serve --bg 8765" -ForegroundColor Cyan
} else {
    Write-Host "Install Tailscale on this PC and iPhone, then run: tailscale serve --bg 8765"
}
Write-Host "Use the HTTPS .ts.net address shown by Tailscale Serve in the ORBIT app."
