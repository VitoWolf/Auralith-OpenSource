# Auralith 0.1.9

Edition branch: edition/full. Frozen base: d3d0d7329d08e8530b533769fd47c6200e5ce00d.

- Installer: AuralithFullSetup.exe; process: AuralithFull.exe.
- Install root: %LOCALAPPDATA%\\AuralithFull; user data: Data; rollback: Previous.
- Update tags: full-v0.x.y-alpha; manifests require edition=full; GitHub assets require AuralithFullSetup.exe and SHA256SUMS.txt.
- Existing Auralith and WolfMusic3 data is untouched. No automatic migration or cross-edition update.
- Test-only Windows CI; no release publishing until approval and real Windows coexistence, playback, device and rollback testing.
- Full preserves the 0.1.3 WebView2 UI. Future improvements should be ported selectively from Lite without replacing the UI.
- The common engine is currently a shared pinned upstream payload/source, not a fully refactored common host library.

## 0.1.4: Resume last track

Online OpenTune and local library tracks save metadata and position every five seconds and at shutdown. Startup shows the saved track paused; Play resumes it. External Windows media sessions are not relaunched. No UI layout changes. Actual streaming and local playback across restarts require manual Windows testing.

## 0.1.5: Liquid Glass

New artwork-adaptive visual system, real-data Home dashboard, global catalog search, live lyrics preview, resume card and refreshed Windows icon. Existing views and commands remain accessible. No fabricated recommendations; real recent and loaded catalog items only. Lite unchanged. Test installer only.

## 0.1.6: Visual polish and shell identity

Display name Auralith; internal Full process, install root, data and update channel remain stable. Desktop and Start Menu use Auralith.lnk and versioned ICO; prior Full links are removed only if they target the same install. Search has a single focus border; active lyrics use text only; neutral glass base uses artwork colors. Lite unchanged.

## 0.1.7: Sidebar

Grouped collapsible navigation, unified library and queue entry (separate local and streaming queue tabs), fixed settings area, persisted compact mode and group state. Existing views remain accessible; general and appearance settings share their existing page. No change to native audio engine or Lite.

## 0.1.8: Personalised discovery and edge-to-edge window

Local listening-history weighting (recency and play count), repeated search seeds, real artist and playlist searches via the existing OpenTune bridge. Related playlist tracks are sourced from catalog collections, not a hardcoded artist list. Generic discovery only without a profile; recommendations stay in memory, repeated search terms are stored locally and reset with history. No streaming genre metadata is available: affinity is inferred from artists and catalog mixes. Native WPF rounded corners and zero host margin; maximized windows remain square by Windows convention. Lite untouched.

## 0.1.9: Edge-to-edge resize fix

Invisible WebView edge and corner targets hand off to the native Windows sizing loop (all eight WMSZ directions); no client margin or visible frame restored. Normal resizable windows only. Maximized, cinema and island modes do not expose these targets. UI hit targets and command mapping are regression-tested; physical mouse dragging requires desktop collaudo.
