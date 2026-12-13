<div align="center">
  <img src="https://raw.githubusercontent.com/OsmiumRemote/Osmium/master/assets/osmium_logo.svg" alt="Osmium Logo" width="128" />
  <h1><a href="https://github.com/alexzhong233/Osmium">Osmium (Personal Fork)</a></h1>
</div>

> [!IMPORTANT]
> **This is a personal custom fork ([`alexzhong233/Osmium`](https://github.com/alexzhong233/Osmium)), NOT the official upstream repository.**
> - Official repository & official releases: [**`OsmiumRemote/Osmium`**](https://github.com/OsmiumRemote/Osmium) | [Official Releases](https://github.com/OsmiumRemote/Osmium/releases)
> - Please report general upstream bugs or feature requests on the official repository. This fork tracks upstream `master`, adds personal display-wake enhancements, and publishes unified multi-platform builds.

![Platform](https://img.shields.io/badge/Platform-Windows%2011%20%7C%20macOS%20%7C%20Android%20%7C%20iOS%20(Unsigned)-brightgreen)
![Protocol](https://img.shields.io/badge/Unified%20Version-v1.3.1.0-blue)
[![License](https://img.shields.io/badge/License-Apache_2.0-orange)](LICENSE)

### Personal fork of [OsmiumRemote/Osmium](https://github.com/OsmiumRemote/Osmium) with unified v1.3.1.0 multi-platform builds and Windows display wake-on-connect.

- [简体中文](./README-CN.md)
- [Fork Releases](https://github.com/alexzhong233/Osmium/releases)
- [Official Web Client](https://web.osmiumremote.org) - [OsmiumWeb Repository](https://github.com/OsmiumRemote/OsmiumWeb) - [OsmiumServer](https://github.com/OsmiumRemote/OsmiumServer)
- [Linux x86_64 and ARM64 builds](./linux/README.md)

---

## What Changed in This Fork

Compared to upstream [`OsmiumRemote/Osmium`](https://github.com/OsmiumRemote/Osmium), this fork adds:

1. **Windows Auto-Wake Display & Handle-Scoped Keep-Alive on Connect**:
   - Uses `PowerCreateRequest` / `PowerSetRequest` (`PowerRequestSystemRequired` + `PowerRequestDisplayRequired`, visible in `powercfg /requests` as `"Osmium remote host session"`) with automatic release on session end.
   - Probes live display power state via `RegisterPowerSettingNotification(GUID_CONSOLE_DISPLAY_STATE)`: **skips input pulses completely when the monitor is already on**, and sends a local + `SYSTEM` input agent mouse delta pulse only when the physical display is off/dimmed or capture initialization fails (works on lock-screen secure desktop too).
   - Adds a **Wake display automatically on connect** toggle (enabled by default; disabled for extended virtual displays) under **Settings → Capture & Security → Audio & Permissions**.
2. **Unified Cross-Platform Protocol Version (`v1.3.1.0`)**:
   - Aligns Windows, macOS, Android, and iOS builds to `1.3.1.0` so mobile and macOS clients can connect cleanly to Windows `1.3.1.0` hosts (`MinimumSupported = 1.3.1.0`).
3. **macOS Workflow Guard**:
   - Guards `flutter test --no-pub` in [Build Mac.yml](./.github/workflows/Build%20Mac.yml) when `mac/test` is absent so universal macOS `.dmg` builds succeed out of the box.
4. **macOS Client Input & Trackpad Fixes**:
   - Fixes swapped secondary/middle mouse button protocol IDs in `mac/lib` (`1=Left, 2=Middle, 3=Right`), including `swapMouseButtons` and gamepad mouse mode.
   - Adds `onPointerPanZoomUpdate` trackpad two-finger scroll handling and applies `swapMouseButtons` consistently in native pointer-capture mode.
5. **Android Wireless Extended Display Enhancements**:
   - Improves `AMediaCodec` compatibility fallback (drops forced 4K `MAX_WIDTH`/`MAX_HEIGHT` caps on fallback profile), keeps extended display resolution/FPS isolated from in-session bitrate/HDR changes, and disables `'audio-sep-v2'` advertising in extended display mode.
   - Reports real Android physical dimensions (`physicalWidthMm` / `physicalHeightMm`) and refresh rate for proper host DPI scaling, enables conditional Retina `hiDPI` mode on macOS hosts (`AppleHost.mm`), and fixes macOS peer eligibility in Windows `PeerDevicePage`.
   - Adds pre-connect and in-session clarity/scale presets (`Native` / `Scaled` / `1080P` / `2K`), refresh rate caps (`Native` / `60` / `90` / `120`), orientation switching (`Landscape` / `Portrait` / `Auto`), plus a dedicated fullscreen extended display UI (rail folded by default, view-only touch lock, and pruned panel controls).
6. **macOS Host WAN Packet-Loss Resilience**:
   - `AppleHost.mm` now negotiates the `kPeerCapVideoFec` capability, adds Reed-Solomon FEC parity (`VideoFecChunk`, 120-shard blocks) sized from peer loss reports, and repairs lost keyframe chunks via serialized `VideoKeyChunkNack` retransmission with WAN pacing, falling back to throttled keyframe requests only on cache miss.

---

## Fork Release Packages

Download unified `v1.3.1.0` builds from [Fork Releases](https://github.com/alexzhong233/Osmium/releases):

- **Windows (`x64`)**: `Osmium-Installer-win-x64-*.exe` and portable `Osmium-Portable-win-x64-*.zip` (self-contained `.NET 11` runtime; exit any running Osmium before running the installer so `OsmiumSvc` updates cleanly).
- **macOS (Universal `arm64` + `x86_64`)**: `Osmium-macOS-*.dmg` (aligned to `1.3.1.0`, includes upstream lock-screen capture & display-wake fixes).
- **Android (`arm64-v8a` / `x86_64`)**: Built with test/fork signing (`.apk`). Uninstall any existing official Android release before installing this fork APK.
- **iOS (`arm64`)**: `Osmium-iOS-unsigned.ipa` (unsigned IPA ready for sideloading/re-signing).

---

## Upstream Core Features

- **High-FPS Streaming**: 4K+ and up to 240 FPS with H.264/HEVC/AV1 encoding & decoding, HDR, and YUV 4:4:4 color mode
- **Bidirectional Audio**: Host system audio streaming, client microphone passthrough, and virtual audio switching
- **Gamepad & Input**: Built-in controller support, custom key mapping, host/virtual/smart mouse modes, multi-touch, and optional virtual peripheral drivers
- **Remote Assistance**: Multi-monitor switching, Privacy Screen, bidirectional clipboard sync, file transfer, and Remote Shell assistance
- **Unattended & Power Control**: System service auto-start, Wake-on-LAN, remote shutdown/restart/sleep/lock, Quick Launch, and Ctrl+Alt+Del / Task Manager shortcuts
- **Connectivity & Security**: P2P direct connection first with automatic relay fallback, end-to-end encryption, 2FA, and multi-device management

## Notes

- Windows releases bundle the `.NET 11` self-contained runtime; building Windows from source requires the `.NET 11` SDK and MSVC.
- Installing virtual peripheral drivers or configuring the system service requires **administrator privileges**.
- Physically powered-off monitors (hard power switch off, no EDID) cannot be woken by software; use a virtual display or dummy plug in that case.
- For upstream security or support guidelines, see [SECURITY.md](./SECURITY.md) and [SUPPORT.md](./SUPPORT.md).

## Upstream Credits

Built upon [**OsmiumRemote/Osmium**](https://github.com/OsmiumRemote/Osmium) (MIT License). All credit for the core application and engine goes to the upstream authors and contributors.
