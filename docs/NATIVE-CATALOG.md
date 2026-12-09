# Native catalog — Alpha 0.0.5

Source audit: supplied ytm-rs-main.zip, Cargo.toml version 0.4.1, GPL-3.0-only. README and module inventory show Rust/egui native interface, rodio playback, YouTube-oriented internal API and stream extraction modules, search, collection browsing, queue, radio, DSP, lyrics and visual themes. This is a feature-inspired independent implementation, not a copied/forked GPL engine. No third-party binary or source included.

Provider contracts:
- Audius REST: https://docs.audius.co/api/ — public tracks/search, users/search, playlists/search/trending, users/{id}/tracks, playlists/{id}/tracks, tracks/{id}, tracks/{id}/stream. Optional read-only API key via AURALITH_AUDIUS_API_KEY. Public stream endpoint must remain accessible without authentication; gated and unavailable tracks are not played.
- Jamendo REST: https://developer.jamendo.com/v3.0/docs and https://developer.jamendo.com/v3.0/tracks — user-provided AURALITH_JAMENDO_CLIENT_ID required; fresh authorized audio field used for playback; no downloads.
- NAudio MediaFoundationReader URL playback: https://github.com/naudio/NAudio/blob/main/Docs/PlayAudioFromUrl.md
- YouTube API policies: https://developers.google.com/youtube/terms/developer-policies prohibit blocking ads and separate audio or hidden playback. No YouTube extraction, hidden player, access or entitlement bypass, downloads, credentials, or commercial catalog promise. Audius/Jamendo are different catalogs, and mainstream songs may be absent.

Catalog sends queries to selected providers only; no secrets are sent to the UI or stored in the repository. API keys are read from Windows process environment, no mandatory login for public Audius reads where available. Favorite and playlist state is local; no account writes. API restrictions and availability are respected. Stream audio stays in native Windows Media Foundation + WaveOut, while the existing trusted WebView2 is used only for Auralith's UI. No external provider page opens from native catalog or history. Previous external GSMTC control remains.

Native online audio reuses Auralith EQ, volume, transport, artwork/palette, lyrics, Spectrum, Cinema, statistics, Discord and sleep timer; local-only tempo/pitch and offline downloads are not applied to online providers. Seek depends on remote media support and reopens the stream at the requested time. No gapless/crossfade promise. Artist radio plays available tracks by that artist; no fabricated recommendations. Network/codec errors surfaced; no physical Windows or live provider playback test performed in this environment.

QA: Windows build, JS simulated DOM regression, check search for track/artist/album, play public song, verify audio, seek, queue, skip, repeat, favorite, playlist, switch local and external source, no service browser opens, EQ affects native output, app exit/update. Jamendo needs valid developer ID to test.

0.0.5 refinement: one Audius full-search request where supported, fallback legacy search, artist page includes releases, conservative artwork mirror handling, optional native credential dialog with Windows DPAPI CurrentUser protection (environment variables still override saved values). Credentials never enter the WebView message bridge. Online playback uses standard provider stream endpoint; no raw YouTube media access. 
