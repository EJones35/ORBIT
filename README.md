# ORBIT

ORBIT is a personal iPhone-to-Windows control surface, built around an installable Progressive Web App and a Windows background companion.

## Foundation 0.1

- Six sections: Home, Actions, System, Media, EmptyEpsilon and Settings.
- Dark sci-fi interface using Exo 2 and a responsive mobile layout.
- Offline-capable PWA with local browser settings.
- Authenticated Windows companion API for health and system telemetry.
- Windows service installer and uninstaller.
- GitHub Pages deployment workflow.
- Tailscale-first private networking.

## Setup

See docs/SETUP.md. Enable GitHub Pages using GitHub Actions, install the Windows companion with windows/Install-ORBIT.ps1, install Tailscale on both devices, then pair the iPhone app with the PC's Tailscale IP and generated token.

## Always on

The companion is registered as an automatic Windows service and starts at boot, before sign-in. Keep the PC powered on, awake and connected to the internet. Tailscale provides private encrypted connectivity; do not expose the companion port publicly.

## Stack

Vanilla HTML/CSS/JavaScript PWA; .NET 10 Windows companion. No paid services or frontend frameworks.

## Next stages

The boot-time service and secure system telemetry are the foundation. A separate signed-in desktop agent will provide visible PC actions and media-session controls. EmptyEpsilon multi-server discovery and authenticated controls follow after that.
