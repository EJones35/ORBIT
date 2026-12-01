# ORBIT setup

## Publish the iPhone app
Open repository Settings → Pages and choose GitHub Actions as the deployment source. When deployment completes, open the Pages URL on the iPhone in Safari and use Share → Add to Home Screen. The interface is cached for offline use; offline mode does not make the Windows PC reachable.

## Install the Windows companion
Install the .NET 10 SDK. In an elevated PowerShell terminal at the repository root, run:

    Set-ExecutionPolicy -Scope Process Bypass
    .\windows\Install-ORBIT.ps1

The installer publishes a self-contained executable and registers ORBIT Companion as an automatic Windows service. It starts during boot, before sign-in. A random pairing token is created in C:\ProgramData\ORBIT\config.json. Keep it secret.

## Enable private HTTPS access
Install Tailscale on the Windows PC and iPhone, then sign in to the same tailnet on both. In an Administrator PowerShell terminal on the PC, run:

    tailscale serve --bg 8765

Tailscale Serve proxies HTTPS traffic from your private tailnet to the companion's loopback-only HTTP endpoint. It provisions a TLS certificate for the PC's MagicDNS name and runs in the background, surviving reboots and Tailscale restarts. If prompted, enable HTTPS certificates for your tailnet. See the official Tailscale Serve documentation: https://tailscale.com/docs/reference/tailscale-cli/serve

The command prints a URL like https://your-pc.your-tailnet.ts.net. In ORBIT → Settings, enter that HTTPS URL and the pairing token, then tap Save and test connection. Do not use the raw http://100.x.y.z:8765 address from the iPhone; the HTTPS PWA requires a secure API endpoint.

## Keeping it available
The companion starts automatically at boot. Tailscale Serve is configured in background mode and resumes after reboots. Keep the PC plugged in, connected to the internet and awake. The display may turn off, but the PC itself must not sleep or hibernate. In Windows Settings → System → Power & battery → Screen and sleep, set the plugged-in sleep timeout to Never. Closing a laptop lid can still trigger sleep.

A Windows service cannot run while the computer is powered off. A small always-on Windows PC is more suitable than a laptop that is regularly carried around.

## Security and current limitations
- The companion listens only on 127.0.0.1; Tailscale Serve is the private HTTPS entry point.
- The API uses bearer-token authentication. Do not share the token.
- The PWA stores the token in this browser's local storage. Use it only on your own trusted iPhone.
- This foundation exposes health and read-only system telemetry. Desktop actions and media controls need a separate signed-in user-session agent, so visible apps are not launched from the boot-time service.
- EmptyEpsilon server discovery and authenticated controls are planned for the next stage.
