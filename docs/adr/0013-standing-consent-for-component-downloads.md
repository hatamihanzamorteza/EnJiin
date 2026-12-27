# ADR 0013: standing consent for component downloads

## Status

Accepted (2026-12-27). You can override it: raise or lower the automatic
download ceiling, drop the size rule, or forbid automatic downloads
entirely through the machine policy.

## Context

The first-run wizard collects an explicit, ticked consent before any
component is downloaded (ADR 0012). After that, the startup
reconciliation used to download whatever was missing with no consent
rule at all: a new version of a heavy component could fetch hundreds of
megabytes on a metered connection the moment the app updated itself,
with no way for the user to have said no. R4 promises the update keeps
the heavy components and re-fetches a component only when a newer app
version needs a newer one - which means such re-fetches are rare and
small, and asking for them one by one would nag; but downloading
anything beyond what the user approved is not ours to decide.

## Decision

One consent record per component, written by the setup wizard to
`settings.json` the moment the user ticks a download box: the component
id, the **major version** approved, and the **exact size** approved. A
later launch may download that component again **without asking** only
when all of these hold:

- it is the same component id,
- it stays on the same major version,
- the download is no larger (in bytes) than the one approved,
- the machine policy does not force "ask",

and every such download reports visible progress (the startup log and
the diagnose output) plus a log line naming the standing consent.
Anything else - a new component, a different major, a larger download,
or a policy of "ask" - reports the component unusable with a message
that names the exact size, and the same wizard Components step reopens
through the recovery flow with the size shown.

The `--first-run --accept-defaults` command line counts as the consent
of the unattended flow (ADR 0012), and its wizard run records the same
standing consents. An explicit request - `EnJiin components install`,
the wizard's ticked boxes during provisioning - is consent by itself
and is never blocked; the standing-consent gate applies only to
downloads nobody asked for (startup reconciliation, `EnJiin diagnose`).

The machine policy can force the three modes: `allow` (never ask),
`ask` (never download without confirmation, even with standing
consent), `deny` (never download; existing installations and offline
import stay available).

## Alternatives considered

- *Ask every time*: safest for consent, but the app would nag about the
  one small, same-major refresh that R4 predicts - users learn to click
  through, which is worse than a recorded rule.
- *Unlimited automatic downloads after first consent*: what the code
  effectively did before; rejected because "I approved 400 MB of
  PostgreSQL 17" must not become "it downloaded 2 GB of PostgreSQL 18".
- *A fixed size ceiling for everyone*: simpler, but the user approved a
  specific download, not a category; the approved size is the honest
  ceiling.

## Consequences

- The settings file grows a `componentConsents` map; it contains no
  secrets, only ids, versions, sizes and timestamps.
- A component that grows between releases reopens the wizard once; the
  user re-ticks and the new size becomes the ceiling.
- The e2e proof gained the "update needs a newer component" scenario
  (scenario 8), driving the automatic path through `EnJiin diagnose`
  with a same-major, same-size stub.
- The size comparison is exact (`<=`): a single byte more re-asks. The
  e2e stub archives are padded to one fixed size so the proof cannot
  depend on compression luck.
