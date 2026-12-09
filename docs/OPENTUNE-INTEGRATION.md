# OpenTune integration in Auralith

## Source and license

The supplied OpenTune 1.1.0 source is integrated as a Git submodule at `third_party/opentune`, pinned to upstream commit `6d47e23f1306b5499fbf207ba4981615d8d92248`. OpenTune is GPL-3.0. This combined Auralith distribution is therefore GPL-3.0-only; the root LICENSE and THIRD_PARTY_NOTICES carry the required notices. The upstream submodule remains the corresponding source for the upstream components. Auralith-specific bridge code and patch scripts are stored in this repository.

## Process model

Auralith remains the visible Windows application. It starts the OpenTune desktop app-image executable as a hidden, headless child process only when the Music Hub is opened or playback is requested. The process uses JSON Lines over stdin/stdout. It does not create a Compose window or navigate a WebView to a music service. Audio is rendered by OpenTune's native JavaFX/FFmpeg desktop engines. The child process is stopped when Auralith exits and may be restarted if it terminates.

## Desktop functionality exposed in the first integration slice

- YouTube Music catalog search and heterogeneous track/album/artist/playlist results via the upstream Innertube client/parser.
- Home shelves, mood/genre browse, album/artist/playlist collection pages.
- Native playback, queue, next/previous, seek, volume, shuffle, repeat, sleep timer, local likes/playlists/history.
- OpenTune 15-band EQ, tempo/pitch, bass boost, 8D/3D settings and synchronized lyrics from its configured sources.
- FFmpeg/JavaFX stream engines, NewPipeExtractor stream resolver and the upstream relay.

The upstream desktop documentation says that Desktop is an early build, has no YouTube Music sign-in and uses NewPipe as its only stream resolver; it also notes that some songs may fail. This integration does not claim that every catalogue item or stream is guaranteed to work. It does not add DRM circumvention, account bypass, or ad-blocking modifications. It uses upstream behavior as supplied.

## Build

Windows CI checks out submodules recursively, installs JDK 21, applies `Auralith/engine/patch-opentune.ps1`, builds the OpenTune desktop app image with `:desktop:createDistributable`, copies the app image into `dist/Auralith/engine/OpenTune`, then packages the existing Auralith installer around it.

## Runtime and Lite policy

The OpenTune JVM is lazy-started and hidden. It is not a second visible player. It is separate because the upstream desktop engine is Kotlin/JavaFX/FFmpeg and the Auralith shell is .NET/WPF/WebView2. The bridge uses a bounded JVM heap and stops on Auralith exit. Actual idle/playing RAM and CPU must be measured on Windows before changing the default heap or claiming a resource reduction.

## Validation still required

The CI pipeline must compile the pinned OpenTune source with the Auralith patch, run the headless self-check, build the Windows app image and Auralith installer, and run JavaScript bridge regression tests. Manual Windows tests are still required for search, audio output, seek, queue, lyrics, Spectrum loopback, device switching, sleep timer, Discord/Last.fm, idle resource use and app update/rollback. Do not publish a release until those pass.
