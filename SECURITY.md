# Security policy

## Supported versions

| Version | Supported |
| --- | --- |
| 0.1.x (current) | yes |

## Reporting a vulnerability

Report vulnerabilities privately to the repository owner through
GitHub's private vulnerability reporting on this repository.

Please include:

- a description of the issue and its impact,
- reproduction steps or a proof of concept,
- affected components (API, desktop client, database, templates).

You will receive an acknowledgement within 7 days. Please avoid public
disclosure until a fix is released.

## Scope notes for the current release

- The application is a local, single-user desktop tool in this version;
  authentication and multi-user authorization are planned but not yet
  present. Do not expose the API publicly in this release.
- Database credentials shipped in `docker-compose.yml` and
  `appsettings.json` are development defaults and must be replaced in
  any real deployment.
- Generated workspaces contain your project data; treat
  `generated_projects/` as confidential content.
