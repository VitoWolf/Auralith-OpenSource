# Private Signature validation archives

This is not a public release or a production update channel. The repository is private; only authorized GitHub users can access draft assets.

## Verified Android archive

- Source: cac8ec73aeb30b39266340dcaadc4b799722bcbd
- Actions run: 48094012542 (engine success, local 8/8, live network 3/3)
- Draft release ID: 473951701, tag internal-signature-android-cac8ec73aeb3-48094012542
- APK: Auralith-Android-Integrated.apk, 22,534,597 bytes, SHA-256 098d31aa9ce3dc877c17d53e85350772573878d7ba56469930a6d0750a3f4519
- Verified all five uploaded assets by digest; no release was published.
- Download via authenticated repository Releases page; select the internal Android draft. Debug signing may differ between runners; a production signing key is not configured. Live commercial-catalog playback, physical device acceptance and the 65-feature release gate remain pending.

## Windows archive

A development push explicitly marked [windows-draft] triggers the existing isolated Signature installer build, real WebView2 regression and Go installer tests, then archives the installer, exact commit and SHA-256 in a separate unpublished draft. This mode skips duplicate portable ZIP and Actions artifact uploads. Windows still depends on the protected historical OpenTune artifact from run 47801239132. Permanent engine provenance, production Authenticode and the signed update host are not yet provisioned. The 0.1.9 archive and stable branch must remain untouched.
