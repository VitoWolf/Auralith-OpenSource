# Auralith Signature Desktop — macOS / Linux

A separate desktop preview based on the shared, tested Web audio player and the system WebView (Tauri 2). The UI is embedded in the native executable; playback does not require the Connect relay, a local HTTP server or a browser window. Local files, authorized direct HTTPS sources, the shared catalog JSON, search, queue, shuffle/repeat, sleep timer and browser-dependent Media Session support are inherited from the same source, not a second copy.

No Rust IPC commands, filesystem plugin, remote page, updater, account, provider credentials or privileged API are enabled. The file chooser provides user-selected files only. External audio origins are contacted directly by the WebView, not by the relay. The application cannot assert that an arbitrary URL is authorized. Queue/catalog are session-only. External navigation and new windows are blocked. No OpenTune or commercial provider integration, advanced DSP, headphone protocol, Connect synchronization, signed installer or full Windows parity is claimed.

Build prerequisites: Node 22, Rust stable and platform dependencies per https://v2.tauri.app/start/prerequisites/. From this directory run:

```sh
node prepare-test.cjs
cargo build --release --manifest-path src-tauri/Cargo.toml
```

For internal packaging after preparation: run `npx --yes --package @tauri-apps/cli@2.13.0 tauri icon ../../Auralith/ui/auralith.png`, then `npx --yes --package @tauri-apps/cli@2.13.0 tauri build --bundles app` on macOS or `--bundles deb` on Debian-compatible Linux. The CLI and transitive Cargo dependency resolution require review and a committed lockfile before distribution. The build jobs are internal only and publish no release. Physical playback/codec, resource measurements, signing, install and update acceptance are still required. Keep this identity separate from Windows 0.1.9.
