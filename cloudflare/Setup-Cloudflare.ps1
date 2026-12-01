$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Relay = Join-Path $Root "orbit-relay"
$Config = Join-Path $Relay "wrangler.toml"
$SecretDir = Join-Path (Split-Path -Parent $Root) ".secrets"
$SecretFile = Join-Path $SecretDir "orbit-registration-secret.txt"
$WorkerUrl = "https://orbit-relay.scratchdb.workers.dev"

if (-not (Get-Command node -ErrorAction SilentlyContinue) -or -not (Get-Command npm -ErrorAction SilentlyContinue)) { throw "Node.js and npm are required." }
Set-Location $Relay
Write-Host "Checking Cloudflare authentication..."
npx --yes wrangler whoami
if ($LASTEXITCODE -ne 0) { throw "Cloudflare Wrangler is not authenticated. Run: npx wrangler login" }

if ((Get-Content $Config -Raw) -match "REPLACE_WITH_KV_NAMESPACE_ID") {
    Write-Host "Creating a dedicated ORBIT KV namespace..."
    $result = npx --yes wrangler kv namespace create ORBIT_TUNNELS
    if ($LASTEXITCODE -ne 0) { throw "Could not create the ORBIT KV namespace." }
    $match = [regex]::Match(($result -join "`n"), 'id\s*=\s*"([a-f0-9]{32})"')
    if (-not $match.Success) { throw "Could not read the KV namespace ID from Wrangler output: $result" }
    $toml = (Get-Content $Config -Raw).Replace("REPLACE_WITH_KV_NAMESPACE_ID", $match.Groups[1].Value)
    Set-Content -Path $Config -Value $toml -Encoding UTF8
}
New-Item -ItemType Directory -Force -Path $SecretDir | Out-Null
if (-not (Test-Path $SecretFile)) {
    $bytes = New-Object byte[] 48
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create(); $rng.GetBytes($bytes); $rng.Dispose()
    $secret = [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+','-').Replace('/','_')
    Set-Content -Path $SecretFile -Value $secret -NoNewline -Encoding ASCII
} else { $secret = (Get-Content $SecretFile -Raw).Trim() }

Write-Host "Deploying the separate ORBIT relay Worker..."
npx --yes wrangler deploy
if ($LASTEXITCODE -ne 0) { throw "Worker deployment failed." }
Write-Host "Setting private registration secret..."
$secret | npx --yes wrangler secret put ORBIT_REGISTER_SECRET
if ($LASTEXITCODE -ne 0) { throw "Could not set Worker registration secret." }
Write-Host ""
Write-Host "ORBIT relay deployed: $WorkerUrl" -ForegroundColor Green
Write-Host "Private secret saved locally at: $SecretFile"
Write-Host "Next run windows\Install-ORBIT.ps1 as Administrator."

