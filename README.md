# ORBIT

ORBIT is a personal iPhone-to-Windows control surface, built around an installable Progressive Web App and a Windows background companion.

## Foundation 0.2

- Six sections: Home, Actions, System, Media, EmptyEpsilon and Settings.
- Dark sci-fi interface using Exo 2 and a responsive mobile layout.
- Offline-capable PWA with local browser settings.
- Authenticated Windows companion API for health and system telemetry.
- Separate Cloudflare Worker relay with a dedicated KV namespace.
- Cloudflare Quick Tunnel automatically reconnects and refreshes its endpoint.
- Windows service installer and uninstaller.
- GitHub Pages deployment workflow.

## Setup

1. Publish the PWA using GitHub Pages (already enabled for this repository).
2. Run `cloudflare\Setup-Cloudflare.ps1` once. Sign in to Cloudflare if prompted.
3. Run `windows\Install-ORBIT.ps1` in an Administrator PowerShell terminal.
4. Open the GitHub Pages URL on the iPhone, add it to the Home Screen, and enter the pairing token printed by the installer.

See [docs/SETUP.md](docs/SETUP.md) for full instructions.

## Always on

The Windows companion runs as an automatic service and starts at boot. It starts a Cloudflare Quick Tunnel, registers its temporary URL with the dedicated ORBIT Worker, and refreshes that registration every three minutes. The Worker gives the iPhone a stable HTTPS address even when the Quick Tunnel URL changes.

Keep the PC powered on, awake and connected to the internet. Quick Tunnels are intended for development and testing and do not include an uptime guarantee.

## Stack

Vanilla HTML/CSS/JavaScript PWA; .NET 10 Windows companion; Cloudflare Workers and KV; Cloudflare Quick Tunnel. No paid services or frontend frameworks.

## Next stages

A separate signed-in desktop agent will provide visible PC actions and media-session controls. EmptyEpsilon multi-server discovery and authenticated controls follow after that.
