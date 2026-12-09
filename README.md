# Auralith

Auralith is an independently developed music player and audio-device studio, aiming to combine playback, artwork-aware visuals, listening tools and cross-device controls in a resource-conscious application.

## Development status

| Component | Status |
| --- | --- |
| Windows Full 0.1.9 | Frozen internal reference; see [EDITION.md](EDITION.md) |
| Windows Signature 0.2.0 | Separate development preview |
| Android | Native and ViVi-based experimental clients; device validation pending |
| iOS / watchOS | Native preview and extensions; signing and device validation pending |
| macOS / Linux | Tauri desktop preview; packaging and physical validation pending |
| Connect / Web | Experimental pairing, remote control and shared metadata |

This is an early-stage project, not a fully validated cross-platform product. Public distribution is pending security, licensing and release review. No claims of public adoption or external dependents are made.

## Why Auralith?

Music players, system audio tools and headphone utilities often require separate interfaces. Auralith explores a unified experience with local playback, adaptive visuals, audio-device controls, listening history and optional cross-device continuity. Provider compatibility and headphone capabilities vary; no unrestricted access to commercial content is promised.

## Source and development

- [Windows edition history](EDITION.md)
- [Cross-platform architecture and development](ecosystem/README.md)
- [Native mobile clients](ecosystem/mobile-README.md)
- [Android ViVi integration](ecosystem/android-vivi/README.md)
- [macOS / Linux desktop](ecosystem/desktop/README.md)
- [Roadmap](docs/ROADMAP.md)
- [Contribution guide](CONTRIBUTING.md)
- [Security policy](SECURITY.md)
- [Publication checklist](docs/PUBLICATION-CHECKLIST.md)
- [Source publication review](docs/SOURCE-PUBLICATION-REVIEW.md)

The combined OpenTune-based application is GPL-3.0-only; see [LICENSE](LICENSE) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). Third-party components retain their applicable licenses and notices. Only use authorized audio sources. Do not distribute binaries before verifying corresponding source, dependency licenses and release readiness.

## Build on Windows

Requires Windows 11, .NET 8 SDK, Go 1.23+, JDK 21, Android SDK packages required by OpenTune's Gradle configuration, Git with submodule support, Node 22 and network access to restore dependencies.

1. Run git submodule update --init --recursive.
2. Run ./Auralith/engine/patch-opentune.ps1.
3. From third_party/opentune, run ./gradlew.bat --no-daemon :desktop:createDistributable.
4. Run dotnet restore Auralith/Auralith.csproj.
5. Run dotnet publish Auralith/Auralith.csproj -c Release -r win-x64 --self-contained true -o dist/Auralith.
6. Run node tests/opentune-test.js.

The CI workflow additionally copies the OpenTune app image into the Auralith installer payload and runs upstream and bridge self-checks. The packaged OpenTune runtime starts lazily when the Music Hub is used; its data is stored separately under the current user's Auralith data directory.

## GPL-3.0 and third-party notices

Because Auralith is combined with and adapts OpenTune, the combined application is distributed under **GNU GPL-3.0-only**. The full license is in LICENSE, third-party attributions are in THIRD_PARTY_NOTICES.md, and the corresponding upstream source is pinned in the submodule. The application includes an in-app **Settings → Licenze e sorgenti GPL-3.0** notice. Modifications to the OpenTune source are applied reproducibly by Auralith/engine/patch-opentune.ps1; Auralith-specific bridge code is in Auralith/engine/AuralithBridge.kt.

No DRM circumvention, account bypass, or ad-blocking modifications have been added to the upstream engine. Provider availability, regional catalogue differences, stream failures and the upstream project's own limitations remain applicable.

## Release policy

Do not publish an installer or tag this branch as a release until:
- OpenTune's pinned desktop source builds with the bridge patch on Windows;
- the Auralith installer contains the full app image and passes its self-check;
- search, collections, audio output, queue, seek, EQ, lyrics, Spectrum loopback, device switching, sleep timer, Discord/Last.fm and shutdown are tested on a real Windows machine;
- idle and playback RAM/CPU are measured and acceptable;
- update, rollback and user-data preservation are verified.

The current branch is a development integration, not a promise that those checks have passed.
