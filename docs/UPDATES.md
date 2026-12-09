# Updates (10.8 development)

The repository stays private. Auralith uses the installed, authenticated GitHub CLI (`gh.exe`) to query releases and download the installer and SHA256SUMS.txt from VitoWolf/Auralith. No token is stored in Auralith. First authenticate with `gh auth login` if needed.

The Windows workflow publishes a self-contained .NET build, embeds the compiled files in the native Go installer, and verifies the assembly version against the release tag. The first 10.8 installation requires the release installer once; subsequent stable releases can be downloaded from within Auralith. No .NET SDK is required for the compiled installer. The legacy local source ZIP option still requires .NET SDK.

Update integrity: SHA-256 from the same authenticated private release detects corruption, not a compromised publisher. Authenticode signing is not configured. App files are staged separately and the previous build is preserved for rollback; user settings remain outside the app directory. No domain policies are bypassed.

Release only after green CI and hardware testing. Push a stable tag matching the version after approval. Firmware OTA is not implemented; use the official realme Link app for firmware updates.
