# ORBIT setup

## Publish the iPhone app

The GitHub Pages site is published at https://ejones35.github.io/ORBIT/. Open it on the iPhone in Safari and use Share → Add to Home Screen. Offline mode does not make the Windows PC reachable.

## Configure the Cloudflare relay (one time)

On the Windows PC, open PowerShell at the repository root and run:

    Set-ExecutionPolicy -Scope Process Bypass
    .\cloudflare\Setup-Cloudflare.ps1

This uses your existing Cloudflare account and the `scratchdb.workers.dev` subdomain. It creates a dedicated KV namespace and deploys a separate Worker named `orbit-relay`; it does not modify the existing JARVIS Worker or its D1 database. If Wrangler is not authenticated, run `npx wrangler login` and repeat the setup script.

The script creates a private registration secret in the local `.secrets` folder (ignored by Git), deploys the Worker, and stores the matching secret in Cloudflare. Do not share or commit that file.

## Install the Windows companion

Install the .NET 10 SDK. In an elevated PowerShell terminal at the repository root, run:

    Set-ExecutionPolicy -Scope Process Bypass
    .\windows\Install-ORBIT.ps1

The installer downloads the Cloudflare Tunnel client, publishes the self-contained companion and registers ORBIT Companion as an automatic Windows service. It creates a random pairing token in C:\ProgramData\ORBIT\config.json and prints it at the end. Keep it secret.

The service listens only on 127.0.0.1:8765. It starts a Cloudflare Quick Tunnel to that local endpoint, detects the generated HTTPS URL and securely registers it with the ORBIT relay. The stable relay address is https://orbit-relay.scratchdb.workers.dev.

## Pair the iPhone

Open https://ejones35.github.io/ORBIT/ on the iPhone and add it to the Home Screen. In ORBIT → Settings, keep the pre-filled relay address, enter the pairing token printed by the installer, and tap Save and test connection.

## Keeping it available

The companion service starts automatically at boot, before sign-in. Keep the PC powered on, connected to the internet and awake. The display may turn off, but the PC itself must not sleep or hibernate. Set the plugged-in sleep timeout to Never in Windows Settings → System → Power & battery → Screen and sleep.

A Windows service cannot run while the computer is powered off. A laptop that sleeps or is regularly carried around cannot provide continuous access.

## Security and limitations

- The companion listens only on 127.0.0.1; it is never exposed directly on the local network.
- Tunnel registration requires a separate long random secret. API requests still require the pairing bearer token.
- The Worker only accepts Cloudflare Quick Tunnel hostnames for registration and only proxies /api/ paths.
- The PWA stores the pairing token in this browser's local storage. Use it only on your own trusted iPhone.
- Quick Tunnels are temporary and intended for development/testing. The Windows service automatically restarts them and updates the stable relay, but Cloudflare does not provide an uptime guarantee for Quick Tunnels.
- This foundation exposes health and read-only system telemetry. Desktop actions and media controls need a separate signed-in user-session agent.
- EmptyEpsilon server discovery and authenticated controls are planned for a later stage.

## Updating or uninstalling

Pull the latest repository changes and rerun `windows\Install-ORBIT.ps1` as Administrator to update the companion. Use `windows\Uninstall-ORBIT.ps1` as Administrator to remove the Windows service. The separate Cloudflare Worker and KV namespace remain in your Cloudflare account until you remove them there.
