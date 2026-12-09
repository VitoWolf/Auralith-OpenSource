# Public open-source release gate

Status: preparation only; not a publication authorization or a completed security audit.

## Preserve private work

- [x] Existing stable/0.1.9 branch identified at 6ce88949f13cbd6adaf8af6a3d7bb63a5b4a3e97 (see exact ref in EDITION and ecosystem docs).
- [ ] Verify a separate offline backup of the complete private repository and the stable installer/checksum.
- [ ] Keep internal validation releases, logs, draft APKs, and private archive out of any public distribution. A visibility change affects the whole repository, not just its default branch.
- [ ] Prefer a reviewed clean public source repository/export if the private history and internal releases must remain confidential. Preserve all required source, upstream attribution and license notices.

## Security and privacy
- [ ] Scan every branch, tag and reachable historical commit for credentials with a maintained secret scanner (e.g. Gitleaks); review findings privately and rotate exposed keys.
- [ ] Review Git LFS, submodules, binaries, Actions artifacts/logs, releases, issue/PR contents, screenshots, and commit metadata for private material.
- [ ] Review relay authentication, storage, transport, dependency risks and provider integrations; do not deploy production services from preview configurations.
- [ ] Confirm no signing keys, real environment files, private user data or personal paths are included.

## License and releases
- [ ] Confirm redistribution rights and GPL compatibility for every component, including OpenTune, ViVi, dependencies, fonts, icons, and media.
- [ ] Verify source revisions, modifications, license texts, notices, build instructions and corresponding source for every distributed binary.
- [ ] Verify the actual Windows, Android, iOS, macOS and Linux support matrix; keep unfinished builds labeled preview.
- [ ] Capture sanitized screenshots from real builds; use no private library or account data.
- [ ] Verify download hashes and signing status; publish only approved tested artifacts.
- [ ] Enable private vulnerability reporting and review Actions permissions and public contribution policies.

## Application metrics
GitHub download counts from the existing private repository are internal asset downloads, not unique users or public adoption. Do not claim external dependents or public traction without evidence. Report the project's actual scope and early stage.
