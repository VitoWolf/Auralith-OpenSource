## Alpha 0.0.5 — Native Music Catalog

- Replaces browser-based Music Hub with native search, artist/album/playlist pages, public Audius streaming and optional Jamendo catalog via documented APIs.
- Native Windows Media Foundation audio playback, shared Auralith transport, artwork/palette, lyrics, Spectrum, Cinema, sleep timer, Discord and history integration. Online EQ uses existing ten-band software DSP.
- Online queue, shuffle/repeat, artist radio, local favorites and named online playlists. No external or embedded service player launched from Music Hub or history.
- Catalog differs from YouTube Music: no audio extraction, ad blocking, DRM/gate bypass or unlicensed commercial catalog. Availability depends on provider rights and API access. Physical streaming validation required.

## Alpha 0.0.4 — Fusion Library

- Independent Windows local music library, tag metadata and embedded cover art, file/folder/M3U imports, playlists, queue, favorites, ratings, smart filters, local backup export.
- Native local playback using NAudio and Windows codecs with ten-band software EQ, tempo/pitch, opt-in per-track RMS analysis, local volume and existing visualizer/lyrics integration.
- Offline copies of user-owned local/NAS files with cache management; no streaming extraction.
- Creative Studio: per-track personal Motion Canvas, custom wallpaper gallery, file shelf, seven clock styles, additional lyrics styles and local typing practice.
- Eight original audio-reactive wallpaper scenes, without using proprietary assets.
- VIVI/Needle feature parity is not complete; see docs/FUSION.md. No third-party code or paid assets imported.

## Alpha 0.0.1 — Auralith

- New independent Alpha version line; legacy 10.x build retained for rollback.
- SteelSeries Arctis Nova Pro Wireless model-specific USB HID control (experimental; hardware testing required).
- Windows output switching, audio session mixer, local audio profiles, listening statistics, process monitoring and opt-in Discord presence.
- AirPods/Sony/Bose: identification and Windows controls only; proprietary advanced protocols pending.
- No firmware flashing or security policy changes.

## 10.9.0 — Audio Command Center (candidate)

- Independent Windows audio endpoint discovery for USB, wireless receivers, Bluetooth and virtual audio.
- SteelSeries/Sonar endpoint identification, output and microphone volume/mute, default endpoint and mix format.
- No proprietary SteelSeries hardware commands yet. Existing Bluetooth and Spectrum unchanged.

## 10.8.0 — Headphone Studio Pro (development)

- Realme Air 8: remove incorrect MTU-as-capability gating; read ANC directly.
- Read and verify touch bindings, custom six-band EQ, dynamic audio and firmware response.
- Additional model-specific feature switches; no OTA writes.
- Keep Bluetooth/Spectrum recovery unchanged. Hardware validation pending.

# 10.7.0 - Headphone Studio
- Devices: keep player, master volume and Bluetooth; remove weather and monitor brightness sections. Add 04 / CUFFIA with connected headset selection, live reported battery, noise controls, preset EQ and hardware feature switches.
- Opt-in Realme Buds Air 8 (non-Pro) TL RFCOMM integration. Uses existing native connected-device enumeration for address validation. Other models retain Windows battery/volume only. No changes to BluetoothRecovery.cs or SpectrumRecovery.cs.
- Hardware writes require a matching device and a successful state read; mode, preset and feature changes require device read-back. Unknown/failed replies never update the selection optimistically. No firmware changes, reset, forced pairing or background socket. The optional control channel is opened on demand; refresh only in the visible panel. No vendor app must occupy the channel.
- Public interoperability references: https://github.com/madesh-ops/realme-buds-control (MIT; TL frame and basic commands); https://github.com/rafsanbasunia/realbuds-oss (Air 8 model capabilities; no source code copied); https://github.com/MageshwarSV/QuickBuds/blob/main/docs/PROTOCOL.md (protocol reference; model-specific values vary). The Air 8 command mapping is an independent experimental implementation; no physical device or Windows SDK available to verify it here.
- Tests: Node simulated widget and headphone panel tests; JS syntax checks; installer cross-compiled for Windows x64. Windows C# compile and physical ANC/feature read-back remain untested. No custom EQ editor, touch remapping, firmware update or other brand-specific profiles yet.

# 10.6.0 - Bluetooth enumeration recovery
- Separate connected-device enumeration from optional battery properties. Remove unsupported LE property string and custom key from the enumeration request; retry with an empty property list.
- Independent Classic Win32 enumeration via BluetoothFindFirstDevice, no active inquiry or pairing; retain WinRT Classic/LE enumeration.
- Read cached battery via CfgMgr32 numeric property key on present Bluetooth nodes, including HFP nodes; correlate by device address and container. Unknown battery is not fabricated.
- Optional shell battery and connected BLE GATT reads isolated from discovery. Log per-backend counts and battery source. Preserve existing audio recovery and visual style.
- JS widget regression test; Windows runtime and actual headset compatibility still require validation.

# 10.5.0 - Signal Recovery
- Fix Bluetooth widget referencing private variable in another JS closure. Always render placeholder; expose scan errors.
- Read Windows battery properties including PnP/HFP and bounded GATT requests.
- Reattach WASAPI loopback when output changes, recover stopped capture, expose endpoint and signal state.
- Stop capture when visual surfaces are hidden. Preserve existing settings and update workflow.
- Widget regression test with simulated DOM and host; full browser test blocked by environment. Native Windows validation required.

# 10.3.0
- Versione UI letta dall’assembly nativo; percorso eseguibile nel tooltip.
- Installer registra percorso e verifica marker di versione dopo lo swap.
- Conservate le funzionalità 10.2.

# Auralith 10.0 - One
- Native Windows x64 installer/updater (Go), replaces PowerShell installation.
- Staged build, previous binary rollback, preserves existing data directory.
- Same-window official provider browser with persistent WebView2 profiles, search, back/forward, resume and close.
- Existing Chromatic theme, Cinema, lyrics, spectrum and controls retained.
- No published update feed, no Authenticode signature, Windows runtime testing required.

# 10.2 Efficiency
- Connected Bluetooth gauges, 30-second polling, unknown charge shown as dash.
- Dispose previous provider when switching; playback on previous provider stops.
- Skip hidden/paused FFT, cap timeline updates and canvas pixel ratio.
- Windows runtime and actual memory savings not tested.
