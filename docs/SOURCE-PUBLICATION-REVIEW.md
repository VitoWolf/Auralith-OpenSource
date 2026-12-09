# Source publication review — 2026-12-09

Scope: independent source snapshot of Auralith Signature, not the original private repository or its releases. Initial import commit: 72d27fa4c40ae2944a0bb059e77fd63fae03432e.

## Checked

- Initial import consisted of one commit attributed to VitoWolf, one branch and no GitHub releases. The original private history and internal binary releases were not exported.
- The owner reported successful Gitleaks screening during export. This does not certify absence of secrets. Repeat scanning against the final checkout before changing visibility.
- The GPLv3 license file is present. The exact pinned OpenTune and ViVi license files were inspected and contain GPLv3. Upstream ViVi reuse guidelines require attribution for JioSaavn; see the third-party notices.
- The direct dependency manifests were inspected and references are listed in THIRD_PARTY_NOTICES.md. No dependency-resolution or transitive-license audit has been performed.
- The initial tree contained three tracked graphics: Auralith/ui/auralith.png, Auralith/ui/auralith.ico and ecosystem/connect/web/icon.svg. No ownership or permission determination can be made from their filenames.

## Before public source publication

- The owner must confirm rights to publish the contributed source and all three graphics, and review for any confidential information or third-party restricted material.
- Review exact pinned upstream components, separately restricted modules, and all copied or adapted files. Do not redistribute components without permission.
- Run a fresh redacted Gitleaks scan of the final repository, including Git history. Resolve findings before publication. Review repository settings and keep automated binary releases disabled.
- Public source should be described as a development preview. It must not be presented as a fully verified release.

## Before binary distribution (separate gate)

- Resolve and inventory transitive dependencies and license texts. Review proprietary SDK redistribution terms, GPL compatibility and corresponding source obligations.
- Verify ViVi's required JioSaavn attribution in the actual Android interface and source, and exclude any separately restricted component.
- Build and test on target platforms; verify privacy, update channels, signing and checksums. No installer or APK has been published by this repository.

This is a limited review, not a complete security audit or legal clearance. Internal download numbers are not public adoption metrics.
