# IT administrator guide

EnJiin in a managed environment. Everything is one JSON policy file
(plus a registry-equivalent choice on Windows for discovery) - there is
no agent, no telemetry, and no traffic beyond the update feed and the
component catalog.

## The policy file

| OS | Path |
| --- | --- |
| Windows | `%ProgramData%\EnJiin\policy.json` |
| macOS | `/Library/Application Support/EnJiin/policy.json` |
| Linux | `/etc/enjiin/policy.json` |

Every value is optional; unset values leave the user's choice in place.
Policy always outranks user settings.

```json
{
  "schemaVersion": 1,
  "updateMode": "disabled",
  "updateChannel": "stable",
  "updateFeedUrl": "https://updates.internal/enjiin",
  "componentCatalogUrl": "https://mirror.internal/component-catalog.json",
  "componentMirrorUrl": "https://mirror.internal/artifacts/",
  "proxyUrl": "http://proxy.internal:3128",
  "offline": true,
  "stateRoot": "D:\\EnJiinData\\state",
  "componentsRoot": "D:\\EnJiinData\\components",
  "workspaceRoot": "D:\\EnJiinData\\workspace",
  "pinnedComponents": { "postgresql": "17.12.0" },
  "componentPaths": { "postgresql": "C:\\Program Files\\PostgreSQL\\17" },
  "catalogPublicKey": "<64-hex Ed25519 public key pinning the catalog trust root>"
}
```

- `updateMode`: `automatic` (download, apply on exit), `prompt`
  (default), `manual` (check only when the user asks), `disabled`.
- `updateFeedUrl`: an http(s) URL (a static mirror of
  `releases.*.json` + packages) or a local directory path - the
  air-gapped mirror.
- `offline`: blocks every outbound request (updates, catalog, component
  downloads). Pair with `components import` for air-gapped machines.
- `pinnedComponents`: forces an exact version; if it is not on the
  machine, it is acquired from the catalog (or the run fails clearly
  in offline mode).
- `componentPaths`: use a specific existing installation instead of
  discovery - outranks the user's setting.
- `catalogPublicKey`: pins which catalog signing key is trusted;
  release builds accept only this or the app's embedded key.

## Worked example: locked-down lab

1. Deploy the MSI machine-wide.
2. Write the policy:
   `"updateMode": "disabled", "offline": true, "componentPaths":
   {"postgresql": "C:\\Program Files\\PostgreSQL\\17"}`.
3. Result: no network use, no dialogs about updates; the managed
   database reuses the corporate PostgreSQL binaries for its private
   cluster and never touches the corporate server's data.

## Registry-based discovery (Windows, read-only)

EnJiin reads the EDB PostgreSQL installer's records
(`HKLM\SOFTWARE\PostgreSQL\Installations\*` -> `Base Directory`) to
find existing installations. It writes nothing to the registry.

## Data retention

Uninstalling keeps the state root, component store and workspace (the
uninstaller asks; default is keep). To wipe a machine: remove the
default locations from `docs/deployment.md` plus the policy file.
