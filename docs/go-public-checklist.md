# Go-public checklist

Steps and decisions for making the repository public. Status is
recorded honestly; nothing is claimed done that is not.

## Licensing decision (made, needs the owner's signature-off)

The repository today is **proprietary, all rights reserved**
(`LICENSE`). Making the source public does **not** make it open
source: "public source" is a distribution choice, not a licence
grant. Anyone may read the code; only the licence governs copying,
modifying and redistributing.

Recommended options for the owner:

| Option | Effect |
| --- | --- |
| Keep proprietary (recommended default) | Public source for transparency; the licence forbids reuse. Releases remain usable for everyone (the PostgreSQL component is PostgreSQL-licensed independently). |
| Source-available (e.g. BSL/PolyForm) | Reuse after a change date or with conditions. |
| Permissive open source (MIT/Apache-2.0) | Anyone may reuse; commercial competitors too. |

Changing the licence requires the consent of every contributor (today:
one). Decide **before** attracting contributions.

## Security readiness

- [x] `SECURITY.md` with a private reporting path.
- [x] Secret scanning in CI (gitleaks) plus the completed full-history
      pattern scan (no tokens or private keys; noreply commit emails).
- [x] Supply-chain description (`docs/security/supply-chain.md`).
- [ ] Owner rotates the personal access token that was pasted into a
      chat (do this regardless of going public).
- [x] Catalog signing key pair generated, public key embedded,
      private key stored as the `CATALOG_SIGNING_KEY` secret
      (ADR 0010; rotation in the release runbook).
- [ ] Code-signing decision (accept unsigned for now, or configure
      Authenticode/Trusted Signing + Developer ID).
- [ ] Enable private vulnerability reporting on the repository.

## Repository settings (owner, UI actions)

- [ ] Branch protection on `main`: require the `ci` workflow to pass,
      require pull request reviews (at least 1), forbid force pushes,
      include administrators.
- [ ] Actions: set "Allow all actions and reusable workflows" or a
      curated allow-list; workflow permissions "read repository
      contents" default.
- [ ] Enable secret scanning + push protection (repository settings >
      Code security).
- [ ] Dependabot alerts (the `dependabot.yml` already exists).

## What works the moment the repository is public

- The update feed: `releases.latest/download/...` stops answering 404
  for clients once a release exists; every installed client picks it
  up on its next 4-hourly check.
- The default component catalog URL ditto.
- CodeQL starts running on every push (the workflow gates itself on
  the repository being public today, so CI stays green either way).
- Build-provenance attestation switches on (release workflow gates on
  repository visibility).

## Before the first public release

- [ ] Replace the placeholder icon set with real art
      (`scripts/make_icons.py` regenerates the current placeholder).
- [ ] Walk `docs/qa/phase2-e2e.md` (manual checks M1-M3 and the
      scripted scenarios).
- [ ] Add a real Linux catalogue artefact when a verified plain-archive
      source exists (see `catalog-sources.json` notes).
