# Changelog

All notable changes to Ashlar are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html). Commit messages follow Conventional Commits by convention (no commitlint hook or workflow enforces it); `scripts/changelog-snippet-for-release.sh` drafts release notes from the commits since the last `v*` tag.

At release time, on one commit: move the `[Unreleased]` notes under a new `[X.Y.Z] - YYYY-MM-DD`
heading, set `VERSION` to `X.Y.Z`, set `ci/published-version` to `X.Y.Z`, and set
`consumer-template/Directory.Packages.props`'s `AshlarConsumerPackageVersion` to `X.Y.Z`. Then tag
`vX.Y.Z` and publish a GitHub Release. **`release.yml` refuses the tag unless the first two agree**, and
the third is caught earlier, on every pull request — `VERSION`
stamps every assembly and package, and `ci/published-version` is what `consumer-template` pins a
stranger to, so a tag cut without it publishes a release nobody copying the template can install
(`assert_version_matches_canonical` and `assert_consumer_pin_matches` at tag time; the C6 lint,
which runs in cert-gate on every pull request, for the template). `ci/published-version` names
the version on nuget.org, which is why it trails `VERSION` between releases rather than leading it.

## [Unreleased]

### Security — YamlDotNet 18.1.2

- Update `YamlDotNet` from 13.7.1 to 18.1.2, the first version patched for GHSA-r5w3-c3gf-w53h
  (CVE-2026-142212): a self-referencing mapping key could end the process in `YamlStream.Load`.
  Ashlar's own loaders do not call `YamlStream`; only tests do. Restore now fails with NU1903 on
  the old version.
- Policies and manifests that were refused stay refused. On its own 18.1.2 would accept three shapes that
  13.7.1 did not, so `YamlGuard` now refuses them for both loaders: a block scalar that starts with an
  indented blank line (`|`, and `>` where a leading blank line is wider than the line after them); a
  mapping key that reads as null without a `:` marking it as a key (`{? null : b}`, `{null}`,
  `{a: "m", : }`); and an anchored last value in a flow mapping, where the anchor's name gets past the
  existing anchor rule (`{a: &-x b}`). Spellings such as `{null: Secret}` still load.
- A few unusual spellings used to load and are now refused. `{? null : b}` loaded when its `{` started a
  line or a list item; it is now refused everywhere. The new parser itself refuses, under a manifest key
  Ashlar ignores, an empty, `~` or `null` key in a flow-sequence pair (`x: [a, : b]`) and an explicit key
  inside an explicit key (`? ? a`), and in either file a stray second `}` after an anchored value.
- Text inside brackets that is indented less than its block is now a normal refusal. The parser throws a
  different exception for it, which used to escape both loaders. The parser's own wording inside "could
  not be parsed" refusals also changed.
- `YamlParserCompatibilityTests` holds the pinned version to results recorded on 13.7.1.

### Fixed — untrusted text on the operator's terminal (#492)

- `ashlar mesh lan` now prints each peer's name, fingerprint and address through the shared
  `UntrustedText` escaper instead of a hand-rolled `char.IsControl` filter. That filter matched only
  Unicode category Cc, so a LAN beacon name carrying a bidi override or isolate (U+202A–U+202E,
  U+2066–U+2069, U+200E/U+200F, U+061C) reached the terminal and could reorder the row. Terminal-
  actionable characters, C0/C1 controls included, are now shown as U+FFFD instead of being silently
  removed. Ordinary names, RTL scripts and emoji print unchanged. `MeshBeacon.TryParse` still accepts
  and rejects the same beacons.
- A symlink refusal from `pkg import`, `show`, `publish` or `pull` keeps its explanation
  and remediation however long the link target is. The target is bounded to 256 characters
  (`UntrustedText.ComponentMaxChars`) before the refusal is composed. Previously only
  the composed line was bounded, at 2,000 characters, which cut off "not a regular file" and the
  instructions after it.

### Fixed — readiness smoke receipts

- Keep native smoke evidence separately for net8.0 and net10.0 rather than overwriting each project's first TRX. Native and container smoke runs now reject missing, unreadable, empty or entirely skipped receipts immediately, preserving test failures and always-upload artifacts.
- Remove the full-platform readiness exemption from the repository's zero-test guard wiring check. Hermetic workflow tests cover all six project/framework invocations; these receipt tests do not replace actual platform execution.

### Fixed

- Reject invalid self-extension budget windows and negative extension limits when loading policies,
  including CLI show/set/verify. Duration parsing is bounded and nonthrowing; admission clock
  arithmetic clamps before year 1, and programmatic invalid budgets cannot bypass gate rejection (#477).

### Fixed — readiness container setup

- Verify actual Ubuntu/Debian/Alpine image identity and SDK/runtime families rather than trusting lane names. The Debian 12 image installs exact SDK 10 over the official Debian SDK 8 base because Microsoft has no Debian SDK 10 image.
- Treat partial apt indexes as failures, stop after bounded retries, and preserve installation errors. No network failure is silently accepted.
- Retain setup logs, failure/stall receipts and reproduction parameters, with build heartbeats and deadlines even when product tests never start.

### Fixed — gate-store lock ownership

- A failed stray-file cleanup now disposes the acquired gate-store lock immediately and
  preserves the cleanup exception instead of retrying it as lock contention. Successful
  initialization transfers the still-held lock to the writer. This does not change the
  documented same-user lock-path replacement limitation.

### Fixed — package import integrity

- Abort cleanup owns only forge rows atomically published by that import attempt. A local-id
  collision cannot reject an unrelated proposal, and post-publication failures retain ownership.

- Package imports now retain the verified package seal and sealer in a receiver-local receipt
  bound to the recorded proposal, outside the signed wire schema.
  A repeated identical package remains a no-op; a colliding proposal id with different content,
  signer, or no legacy receipt is refused before parking files, with both known origins named.
  Old and new package signatures stay wire-compatible; local/legacy collisions require a new proposal id rather than an
  unverifiable duplicate claim.
- All caught import failures attempt to reject every proposal parked by that attempt, including
  I/O and timeout faults before a durable gate decision owns the rows. Held/admitted rows remain
  available for recovery if receipt persistence fails. Cleanup failures remain visible. CLI imports and pulls distinguish
  node `ERROR` rows (exit 1) from package refusals (exit 65); batch pulls continue, and daemon
  summaries count node faults as errors. Process termination and an unavailable forge store can
  still prevent cleanup; a recorded admission is not rolled back by an import error.

### Security — YAML depth and runtime locking

- Manifest and policy loaders reject YAML deeper than 64 open mappings/sequences before recursive deserialization, with a reason rather than process termination.
- Gate stores and instance ledgers test runtime file-lock exclusivity once per process and fail closed when it is disabled, naming `DOTNET_SYSTEM_IO_DISABLEFILELOCKING`. The check does not certify every filesystem or defend against an actor who can replace the store lock file.
- Fresh-process regressions exercise extreme YAML, disabled locking and cross-process contention on both supported runtimes.

### Added — isolated code tasks

- Hosts can opt into `IIsolatedTaskRunner` with `AddAshlarIsolatedTasks`: one temporary
  Docker session per task, explicit argv/results, no network or host mounts, resource
  limits, bounded combined stdout/stderr capture and pre-execution inspection. Ordinary
  data classes and model routing are unchanged.
- Failed or cancelled session startup now attempts bounded cleanup; teardown cancellation
  is recorded without replacing the task outcome. Container isolation is not a complete
  security sandbox for hostile code. See [Isolated code tasks](docs/IsolatedCodeTasks.md).

### Security — remote execution and custom-CA TLS

- **Breaking hardening:** `/api/execution/run` rejects every nonempty `VolumeMounts` with 400,
  including paths under `Ashlar:Execution:AllowedVolumeMountRoot`. The legacy setting no longer
  enables mounts: a pathname check cannot prevent symlink substitution before the Docker daemon
  resolves the source. Omit mounts for remote runs, or use a trusted local execution workflow.
  Mount-free remote runs, remote image builds, and local Docker mounting are unchanged.
- Custom-CA gRPC connections preserve TLS hostname validation while replacing platform chain
  trust with the configured CA. A certificate for another host is no longer accepted merely
  because the configured CA signed it.

### Added — developer CI review workers

- Add user-invokable, operation-scoped dependency preflights and automatic checks for the reviewer, coordinator, repository-gate and developer-dogfood CI paths, with required/optional results and retained receipts. Broader runtime and deployment coverage remains separate.
- Repository gate tests now have per-check and overall deadlines, retained failure/stall logs, reproduction commands and explicit incomplete statuses in the required shell-lint job.
- Add independent read-only redundancy, efficiency, security and cost reviewers with bounded, SHA-bound advisory reports and a deduplicated verification queue. Model-driven fix writing, issues, approvals and releases remain disabled.
- Extend the existing standalone brick authoring journey with a real consumer edit/test cycle, cancellation checks and retained test receipts; reuse existing distribution builds.

### Changed — provider-aware and recollected release evidence

- Brick contract `1.4.0` checks each required context's app binding independently. Wrong-app failures
  are advisory, malformed or ambiguous provider identities stay unknown, and known failures remain visible.
- A detected PR change triggers one complete recollection. Earlier facts are discarded; another change
  or an unverifiable second attempt yields an unknown decision. Schema 1.0 adds optional collection-attempt metadata.
- The original evaluation remains frozen. Three additional public captures have separate pre-output
  AI review/adjudication; one original label has a separately retained user review. Readiness holds remain.

### Fixed — release-evidence evaluation findings

- Queued checks with null timestamps no longer crash collection. Check-run pagination retains
  partial results and verifies repository, commit, identities and counts before claiming completeness.
- Malformed PR identity cannot pass assurance, and observed PR changes prevent a stale `ready` verdict.
  Unverified check providers remain unknown in assurance; proven pending or missing requirements fail.
- The frozen 36-case evaluation retains original failures, separately reviewed labels and repaired runs.
  Its AI review and small selected sample do not establish customer outcomes or lift readiness holds.

### Added — read-only pull-request evidence

- The existing `github.blockers` brick and PR-blockers Action export schema 1.0 JSON and Markdown
  snapshots, retaining the legacy verdict and adding conservative scoped assurance. Unreadable policy,
  incomplete identities, unsupported rules and circular required checks cannot pass assurance.
- The MCP host can hold a read credential scoped to one repository, outside model-visible arguments.
  This restricts these GitHub bricks; it does not sandbox an agent's other tools or network access.
- `scripts/evidence-export.py` optionally signs exported evidence and audit bytes with Ed25519.
  Verification requires a previously trusted public key and an independently retained manifest hash.
  Signatures establish retained bytes and signer identity, not evidence truth or release authorization.

### Fixed — witness kinds and retained dogfood evidence

- Correctness and mutation judges share type-aware witness comparison, including JSON transport kinds;
  session comparison and loaded aggregate witnesses preserve kinds. Existing signatures are not revoked:
  prior records need recertification to establish these stronger semantics.
- Dogfood classification checks that cited record bytes still match their retained hash. Workflow outputs
  are passed as data to shell steps. Readiness documentation preserves the autonomy/design-partner hold.

### Added — a three-node private-mesh demo

- **`scripts/demo/private-mesh-demo.sh`** runs three nodes from `deploy/compose/docker-compose.private-mesh-demo.yml`.
  node-a seals and serves a brick package. node-b, which trusts node-a's key, verifies it and holds it until a person
  approves, then records that decision under its own key. node-c, which doesn't trust node-a, refuses it, and a copy
  edited after sealing fails verification. It runs the published 0.4.2 image by default and takes about 20 seconds.
  The walkthrough, `docs/PrivateMeshDemo.md`, also says what the demo doesn't show: the receiving node uses the
  origin's signed gate results and doesn't re-run the tests.
- **CI:** the readiness gate's Docker CLI image lane runs the demo on the image it builds from a pull request, so a
  change that breaks sharing between nodes fails `Readiness summary` and can't merge. Editing the image's entrypoint
  or the demo now triggers that lane too. Image publishing runs the demo on the pushed `sha-` image before `:latest`
  or a version tag moves. No CI job ran two nodes over HTTP before.

### Fixed — docs that overstated federation

- `docs/Federation.md` no longer says mTLS pairs with tailnet peers. Tailnet and LAN-multicast peers are always
  reached over plain `http://`, so mTLS needs `https://` entries in `ASHLAR_MESH_PEERS`.
- `docs/MeshPhase13DataPlaneFederation.md` no longer says the mesh lab gate runs on every PR; it has been
  manual-only since 2026-08-11.
- `docs/audits/2026-09-completion-roadmap.md` no longer says an accepted import installs under the canary; imports
  skip it.

### Added — privacy labels and the privacy rule (SPEC-010 PR 1)

- **`Ashlar.Abstractions.Security`: privacy labels, the privacy rule and the read set.** `PrivacyLabel` is a
  closed set of four labels, each naming where data must not go: `local-only` (anything outside the host boundary),
  `no-external-model`, `no-web` and `no-network-export`. `PrivacyLabelSet` holds zero or more of them, and the
  empty set, `none`, means no restriction. It has one canonical text form, the labels sorted ordinally by their text
  and joined by commas (`no-external-model,no-network-export`), and `TryParse` accepts only those sixteen strings. On
  a refusal both `TryParse` and `ParseOrLocalOnly` give `local-only`, so an unknown label name and text that does not
  parse fail closed, and `default(PrivacyLabel)` is `LocalOnly` too. JSON and TypeDescriptor carry a set only as its
  canonical string and refuse anything else, `null` included. `PrivacyRule.Decide` decides a send from a read set to
  an `EgressDestinationClass` in SPEC-010's order: `Host` is allowed; a read set holding `local-only` is refused
  (`LocalOnlyData`); an `Unknown` destination, or a class value the rule does not know, is refused
  (`UnknownDestination`); a read set holding the label that forbids the class is refused (`LabelForbidsDestination`,
  with the label in `ForbiddenBy`); anything else is allowed. The reasons are `EgressRefusalReason` values, pinned and
  only appended, and `default(PrivacyDecision)` is a refusal (`NoDecision`), not an allow. `ReadSet` is a subject's
  running union of the sets it has read, united atomically under concurrent `Observe` calls.

  Additive, with no behaviour change: nothing in the runtime calls these types yet, and the egress guard decides on
  security labels until SPEC-010 PR 3b. The new public API is `[Experimental]` under `ASHLAREXP002` and recorded in
  `src/Ashlar.Abstractions/PublicAPI.Unshipped.txt`. These are privacy checks at the egress boundary; they say nothing
  about what an agent's text output carries. The union laws, the text form and the converters, the full decision
  table (five destination classes against all sixteen label sets) and the read set are cert-gate tests, listed in
  `ci/cert-gate-assertions.md`. `scripts/mutations/spec010-privacy-labels.json` holds the mutations they were checked
  against, and `scripts/ci/verify-mutation-manifests-current.py` now reads `spec010-*.json` manifests as well as
  `spec007-*.json`.

## [0.4.2] - 2026-10-28

A patch release so the official MCP Registry can list the MCP brick host. Only its `.mcp/server.json` and package
README change. There are no code changes, no public API changes, and no change to what any deployment profile does
by default.

### Fixed — the MCP Registry name and `server.json`

- The MCP brick host's registry name is now `io.github.IanFrelinger/ashlar`, in the GitHub account's exact
  capitals, both in `.mcp/server.json` and in the `mcp-name:` line of `Ashlar.Mcp.Server.Host`'s package README.
  The registry matches names case-sensitively. A GitHub login grants only `io.github.IanFrelinger/*`, and the
  README line must repeat the name exactly. A publish of the lowercase `io.github.ianfrelinger/ashlar` from
  0.4.1 was refused with a 403.
- `.mcp/server.json` names NuGet by its v3 service index, `https://api.nuget.org/v3/index.json`, the only base
  URL the registry accepts for `nuget` packages, and moves to the current schema, `2025-12-11`. Neither change
  alters what an MCP client runs.

### Changed — docs

- `docs/benchmarks/blockers-accuracy.md` cites cli/cli#14816, since removed from GitHub, without a link (#892).
- `docs/RELEASE_RUNBOOK.md`'s MCP Registry step names the case-sensitive rule and the corrected name.

## [0.4.1] - 2026-10-27

A patch release. It ships `github.blockers` 1.2.0, which re-reads mergeability GitHub had not computed yet, and the
package README line the official MCP Registry checks before it lists the MCP brick host. No public API changes, and no
change to what any deployment profile does by default.

### Changed — package READMEs

- `Ashlar.Mcp.Server.Host`'s package README carries `mcp-name: io.github.ianfrelinger/ashlar`, the line the official MCP
  Registry looks for before it lists a server (#886). 0.4.0 cannot be listed. **Correction:** 0.4.1 cannot be
  listed either. The registry matches names case-sensitively, and this lowercase name is not the GitHub
  account's spelling. 0.4.2 fixes it.
- The repository README, which is packed into every package, leads with the D1 tagline and the 0.4.0 entry points
  (#883, #884), and says "tested", not "proven", for CI results (#887).

### Added — "what is blocking this PR?" accuracy study

- `docs/benchmarks/blockers-accuracy.md`: 44 real pull requests in 5 public repositories, graded against ground
  truth from GitHub's API at a recorded snapshot. The `github.blockers` verdict was right on 44 of 44. The brick
  found 21 of 111 true blockers (native Sonnet arm: 52), with 16 overcalls and no fabricated claims. Three brick
  findings (F1–F3) come from reading required checks and approvals only from admin-only branch protection.
  Harness, snapshot and raw runs in `tools/blockers-accuracy/`. A re-run on a second snapshot after the fix
  (`github.blockers` 1.1.0, #874) found 109 of 109 blockers with no wrong claims; the old brick found 19.
- `docs/benchmarks/blockers-accuracy-scale.md`: scale pass on 100 pull requests in 10 public repositories
  (including `IanFrelinger/Ashlar`), brick-raw only, same rubric. Verdicts 100/100, blockers 211/211, no wrong
  claims, $0 Anthropic spend. `score.py` strips #872 inline-code quotes on check names so brick reasons still
  match truth keys.

### Added — token benchmark follow-up arms

- `docs/benchmarks/token-benchmark.md`: against the official GitHub MCP server's tools the `github.blockers` brick
  cost 87–94% less on Sonnet 5.5 and 86–97% less on Haiku 5.5, same verdicts; a local qwen3:4b answered every
  brick-arm question correctly on CPU. Raw runs in `tools/token-benchmark/results/`.

### Added — `github.blockers` dogfood on Ashlar's own pull requests and releases

- `docs/benchmarks/blockers-dogfood.md`: the MCP brick host, built from master, answered for 11 Ashlar pull requests
  and 3 release tags; checked against GitHub's own view: 10 exact, 4 `unknown`, 0 wrong. All 4 unknowns are
  mergeability GitHub had not computed yet, hiding 3 merge conflicts and 1 branch behind master; a bounded re-read
  is the recorded follow-up. Haiku 5.5 and Sonnet 5.5 summaries of every answer, checked for verdict and links.
  `capture_brick.py` takes `--targets`; new `dogfood_summarize.py`.

### Fixed — `github.blockers` re-reads mergeability GitHub had not computed (1.2.0)

- When GitHub answers `mergeable: null` for an open pull request, the brick reads the pull request up to two
  more times, 2 seconds apart, before reporting mergeability as unknown. In the 2026-10-25 dogfood
  (`docs/benchmarks/blockers-dogfood.md`) all 4 unknown answers were this case, and they hid 3 merge
  conflicts and 1 branch behind its base. A re-read that fails keeps the first read's answer. Merged and closed
  pull requests are not re-read. Mergeability that is still uncomputed after the re-reads stays an unknown.

## [0.4.0] - 2026-10-25

### Changed — release-commit pin is 0.4.0

- `VERSION`, `ci/published-version` and `consumer-template/Directory.Packages.props`
  (`AshlarConsumerPackageVersion`) move to `0.4.0` together. Docs that name the current pin follow it.
  nuget.org and GHCR still serve `0.3.0` until `v0.4.0` is published, and `deploy/node.yml` keeps the `0.3.0`
  image digest until the post-release re-pin.
- Certification trust behaviour of the pin is unchanged from `0.3.0` (`src/Ashlar.Certification.Contracts`
  has no change since `v0.3.0`): `CertificationVerifyOptions.Default` and `.Strict` both set
  `RequireEd25519Signature` and a `MinimumSchemaVersion` floor.
- Owner-delegated decisions for this release are rows dated 2026-10-25 in the SPEC-007 decisions log.

### Added — new packages in 0.4.0

- `Ashlar.Bricks.GitHub`: the `github.blockers`, `github.pr-status` and `github.ci-status` bricks.
- `Ashlar.Mcp.Server.Host`: the MCP brick host as a .NET tool, runnable with `dnx Ashlar.Mcp.Server.Host`
  (MCP server name `io.github.ianfrelinger/ashlar`). Details under "MCP brick host" below.

### Changed — PublicAPI promotion review for 0.4.0 (runbook step 7)

- The six `PublicAPI.Unshipped.txt` files: `Ashlar.Abstractions` has the same 160 `ASHLAREXP002` lines as at
  `v0.3.0`, which stay in `Unshipped.txt` (owner decision 2026-10-13); the other five have only the header.
  No line moved.
- Stable API added since `v0.3.0` went straight into `src/Ashlar.Brick.Contracts/PublicAPI.Shipped.txt`:
  `BrickInput.TryGet<T>`, `BrickOutput.Get<T>(key, defaultValue)`, `BrickOutput.TryGet<T>`,
  `BrickInputValidation` (`ApplyDefaults`, `TryValidateRequiredInputs`, `ValidateRequiredInputs`) and
  `BrickInputValidationException`. `Ashlar.Core.Domain` (not API-tracked) gains `BrickTypeRegistration`.

### Changed — what 0.4.0 changes by default (runbook step 9)

- Nothing in egress. As in `0.3.0`, AirGapped and SecureWorkstation refuse disallowed egress by default;
  SecureWorkstation's break-glass is `ASHLAR_EGRESS_MODE=report`, and AirGapped ignores it.
- `Ashlar.Authoring` no longer brings `Ashlar.Hosting` (entry below): a host that calls `AddAshlar()` and
  referenced only `Ashlar.Authoring` adds `Ashlar.Hosting.Bundle`.

### Added — MCP brick audit records form a hash chain

- Each `MCP_BRICK_INVOKED` record, refusals included, carries a per-process `session`, `seq` (1, 2, …) and
  `prevSha256` (the SHA-256 of the previous record's detail), plus its `auditId` and time. Records are written one at
  a time, so file order is chain order, and each written record's hash is also logged. `McpBrickAuditChain.Verify`
  checks a trail and reports an edited, removed or reordered record; a record the server could not write shows as a
  gap in `seq`, not a break. The chain is unkeyed: it does not stop someone who can rewrite a session from the edit
  onwards (see the host README). Found by the MCP host adversarial audit (M2).

### Fixed — MCP brick host records what it refuses, and caps argument size

- The MCP brick host now records calls to tools it does not list and calls its policy gate denies
  (`IMcpRefusalAuditor`): an `MCP_BRICK_INVOKED` record with outcome `refused`, the requested name hashed and in
  printable form, and the `auditId` in the error the caller sees. Before, those refusals reached only stderr, and the
  error echoed the requested name whole. Found by the MCP host adversarial audit (M1).
- Brick-call arguments over `Ashlar:Mcp:Bricks:MaxArgumentBytes` (UTF-8 bytes, default 64 KiB, `0` turns the cap
  off) are refused and recorded before the brick runs, and `github.blockers` no longer echoes a refused URL in full
  (a 10 MB `url` produced a 10 MB error). Found by the MCP host adversarial audit (L1).

### Fixed — MCP brick host keeps every audit file

- The MCP brick host no longer deletes the audit records of all but its last ten server starts. Each start opens a
  new audit file and the file sink's default `MaxRotatedFiles` of 10 pruned the rest; the host now sets
  `MaxRotatedFiles` to `0`, which the file sink now reads as "keep every file". Operators who want pruning set a
  count explicitly. Found by the MCP host adversarial audit (H2).

### Fixed — MCP brick host: no record, no result

- The MCP brick host now withholds a call's result when its audit record cannot be written (unwritable directory,
  full disk), instead of returning it with an `auditId` that matches no record. The file sink confirms each MCP
  record after it is written and flushed (`IConfirmingBarrierAuditSink`), and `ConfirmedBarrierAuditLog` turns any
  sink failure into a tool error. Found by the MCP host adversarial audit (H1).

### Fixed — CI installs .NET from exact versions, not through aka.ms

- Every `actions/setup-dotnet` step (61 across the workflows and `actions/pr-blockers`) now pins exact versions
  (SDK `10.0.403`, `9.0.320`, `8.0.427`) instead of `X.Y.x` or `global-json-file`, and the test images under
  `.docker/` and `.devcontainer/post-create.sh` install the .NET 8 runtimes with `--version 8.0.33`, not `--channel 8.0`. A channel makes dotnet-install
  resolve the download through an aka.ms link; on 2026-10-25 those links redirected to a storage account answering
  409, and every job failed at "Setup .NET". An exact version downloads from builds.dotnet.microsoft.com directly.
  `scripts/ci/verify-setup-dotnet-pins.py` (run by `shell-lint`) keeps every pin exact, one per band, and requires
  the SDK pin to satisfy `global.json` under its `rollForward` policy, so `global.json` stays the source of truth.

### Fixed — `github.blockers` reads required checks and reviews without admin rights (1.1.0)

- Without admin rights the brick used to treat every failing or pending check as blocking, never named a missing
  required review, and missed required checks that had not run. These were findings F1–F3 of the accuracy study on
  44 real pull requests. It now reads the same requirements from sources that need no admin rights: the protection
  summary on `GET /branches/{base}`, the active rulesets on `GET /rules/branches/{base}`, and GraphQL `isRequired`
  and `reviewDecision`. A failing check that is not required is a note; a required check that has not run, and a
  required review that is missing, are blockers by name. Regression tests replay facts from the study's snapshot.
- Names and text read from GitHub (check and status names, status descriptions, reviewer logins, base ref, tag) now
  reach the Markdown `answer`, and the PR-blockers Action's job summary, as one inline code span each, capped and
  stripped of control characters; evidence links are kept only for absolute http(s) URLs. A fork's workflow or any
  integration with status access chooses some of that text, and it rendered before as live Markdown: headings, links,
  images, and instructions to a model. Check names in the `answer` are therefore backticked.

### Added — live token benchmark (D9)

- `docs/benchmarks/token-benchmark.md`: one `github.blockers` brick call versus a native GitHub API tool loop, live
  on the Anthropic API with caching on: 96–98% lower median cost and 3–5× faster on three workloads, same verdicts.
  Scope and limits are stated with the result. Harness, recorded inputs and raw runs in `tools/token-benchmark/`.

### Added — free "Ashlar PR blockers" GitHub Action

- `actions/pr-blockers`: a composite action that runs the `github.blockers` brick through the MCP brick host on the
  runner and writes the verdict, each blocker with its evidence link, and every unread fact to the job summary.
  No account, no key; it reads GitHub with the job's token. A run that gets no answer fails rather than reading as
  ready. Dogfooded by `.github/workflows/pr-blockers-action.yml` (advisory) and tested against a stub server by
  `tests/scripts/pr-blockers-action.test.sh`.

### Fixed — `ashlar new brick` restore hint

- The scaffold's `restoreHint` said a feed was required. It now says a plain `dotnet restore` is enough when the
  pinned `Ashlar.Authoring` version is on nuget.org, and names a local feed or a `ProjectReference` only for a
  version that is not (`NU1101`). Owner-delegated decision of 2026-10-25.

### Changed — `Ashlar.Authoring` no longer brings the host

- `Ashlar.Authoring` drops its dependency on `Ashlar.Hosting`. A net8.0 brick project's first restore on an
  empty cache goes from 144 packages and 998 MiB (0.3.0 from nuget.org) to 30 packages and 144 MiB, measured
  by `scripts/measure-authoring-restore-footprint.sh`. 67 MiB of both figures are the .NET reference packs that
  an empty net8.0 project restores too.
- `AddAshlarBrick<T>()` keeps its signature. It now registers a `BrickTypeRegistration` singleton (new, in
  `Ashlar.Core.Domain`), and the brick registry that `AddAshlar()` builds creates those types after the ones
  from `AddAshlarSdk(...RegisterBrick<T>())` and `AddAdaptationBricks`. It no longer adds an empty
  `AshlarSdkOptions`.
- Migration: a host that calls `AddAshlar()` and referenced only `Ashlar.Authoring` adds a
  `PackageReference` to `Ashlar.Hosting.Bundle` (the consumer template's host already has one).

### Fixed — portability-gate `run-mock-completes` red since #832

- `scripts/e2e-loop.sh` expected a plain mock `ashlar run` to exit 0. Since #832 a run where only the
  GenericAgent placeholder answered fails with `NO_WORK` (exit 2), on purpose. The scenario now claims that
  failure (`run-mock-no-work-fails`), and `run-mock-completes` sends a request carrying its own decomposition,
  so the offline echo routes it to the Planning agent and the run completes with no escalation.

### Fixed — first-run friction found by a fresh-agent pilot

- The `consumer-template/CONSUMING.md` quick start now compiles as written (its csproj lacked
  `ImplicitUsings`, so `Task` and `CancellationToken` failed with `CS0246`) and has a "Run it" step: a console
  runner that prints the brick's output, verified against 0.3.0 from nuget.org.
- `consumer-template/host/README.md` states the directory layout its csproj needs and gives a `curl` example.
- `Ashlar.Mcp.Server.Host/README.md` says how to run the server from a clone before it is on nuget.org, and
  names the audit file correctly (`mcp-brick-calls-<start time>.ndjson`, one per server start; it said `.jsonl`).
- `docs/AuthoringBricks.md` puts plain nuget.org first for a published version.
- `ashlar new brick`: the scaffolded test no longer carries an unreplaced `__brick name__` token (a CLI test
  now fails on any leftover token), and the generated README no longer lists raw template tokens.
- `github.blockers` adds a note counting the check runs and commit statuses it read when none is failing or
  pending, with the commit as evidence, so "no blocker" shows the checks were read. Its advice for an
  uncomputed mergeability no longer promises an answer "in a few seconds".

### Added — `github.blockers`: what is blocking a pull request or release

- `GitHubBlockersBrick` in `Ashlar.Bricks.GitHub` answers what is blocking a github.com pull request or release.
  Each blocker carries an evidence URL, and every fact it could not read (branch protection without admin
  rights, mergeability GitHub has not computed yet, a rate limit, unread pages) is reported as an unknown with
  the reason, never as "passed". Verdicts are `blocked`, `ready`, `unknown`, `merged` and `closed`.
- All three GitHub bricks now send through the egress guard (`EgressHttp.Wrap`, new inventory row `EG-HTTP-08`).
  The egress scanner recognises `new GitHubClient(`, so an unguarded Octokit client fails the egress
  conventions. `Ashlar.Bricks.GitHub` now depends on `Ashlar.Abstractions`.
- `github.pr-status` and `github.blockers` accept only `https://github.com` URLs; any other host was previously
  parsed and answered with data about api.github.com.
- The MCP brick host registers `github.blockers` (MCP tool `github_blockers`, exposed when allowlisted), so
  `dnx Ashlar.Mcp.Server.Host` answers "what is blocking this PR or release?" for any MCP client.
  `scripts/verify-mcp-brick-host-dnx.sh` exposes it and checks its refusal of an off-github.com URL and the
  audit record of that call.

### Fixed — `AshlarSimpleCli` could not execute a brick

- `CreateSimpleHost()` and both `brick.ExecuteAsync(...)` helpers resolved an `IExecutionContext` that no
  deployment profile registers, so every call threw `No service for type IExecutionContext`. The simple
  host now registers a default context (`AgentId` = `AshlarSimpleCli.SimpleCliAgentId`); a caller's own
  registration in `configureServices` replaces it.
- `PrintToConsole(includeAllOutputs: true)` printed a placeholder instead of the outputs; it now writes
  every value, and `WriteTo(TextWriter, includeAllOutputs)` does the same to any writer.
- `AshlarSimpleCliProdStyleTests` cover host creation, both `ExecuteAsync` overloads, `GetOrDefault` and output
  writing; `BrickOutputFormatters` is documented in `docs/SimpleCLI.md` ("Formatting outputs").

### Added — MCP brick host, runnable with `dnx`

- **`Ashlar.Mcp.Server.Host` is now a tool package** (`PackAsTool`, `PackageType` `McpServer`, `.mcp/server.json`
  stamped with the package version) and is packed by the release workflow. A .NET 10 SDK runs it with
  `dnx Ashlar.Mcp.Server.Host`. The package leaves out the local GGUF natives (`-p:AshlarMcpHostLocalModels=false`);
  builds from source keep them.
- **New `Ashlar.Mcp.Bricks`** (not a package of its own): `BrickMcpToolContributor` exposes bricks from
  `IBrickRegistry` that are listed in `Ashlar:Mcp:Bricks:ExposedBrickIds` as MCP tools, through the existing bridge
  (policy gate, concurrency limit, argument overrides). The tool schema comes from the brick's inputs; a call
  converts arguments as `POST /api/bricks/{id}/execute` does, applies defaults, refuses missing required inputs
  before the brick runs, and executes deterministically. Every call and every refusal writes one
  `MCP_BRICK_INVOKED` barrier audit record (brick id and version, outcome, duration, SHA-256 of the arguments and of
  the returned text; no values) to the configured audit sinks, and returns its `auditId`. Register with
  `AddAshlarMcpBricks(configuration)`.
- The stdio host registers `github.pr-status` and `github.ci-status` (exposed only when allowlisted) and writes
  brick audit records to `<LocalApplicationData>/ashlar/mcp-audit` by default. See
  `src/Ashlar.Mcp.Server.Host/README.md`.
- `scripts/verify-mcp-brick-host-dnx.sh` (run by the MCP/A2A gate) packs the tool as a release does, runs it with
  `dnx` from a local feed, and drives an MCP stdio session through a brick call and its audit record.

### Fixed — a hosted service that needs the brick registry hung host start

- `INCRCapabilitySnapshot` and `IPeerCapabilitySnapshot` were resolved by enumerating `IHostedService`. That builds
  every hosted service, and one depending on `IBrickRegistry` re-entered through `CapabilityRoutingBrick`, so
  startup recursed without ever throwing. Each poller is now one singleton that both interfaces forward to.

### Added — Package version diagnostics

- New `scripts/ci/verify-package-versions.sh` script to diagnose Central Package Management issues
- Auto-discovered by CI via `run-repo-gates.sh` to run on every pull request
- Scans all `.csproj` files for `PackageReference` entries without inline versions
- Reports missing packages with clear diagnostics: package name, referencing projects, and resolution steps
- Excludes packages with inline `Version` attributes (e.g., `Version="$(PackageVersion)"`)
- Provides colored, actionable error messages to help developers quickly identify and fix version conflicts
- Addresses Gap #7 from consumer validation: "Central Package Management errors don't suggest which packages are missing versions"
- Test coverage via `scripts/ci/test-verify-package-versions.sh`

### Added — Runtime validation for required brick inputs

- New `BrickInputValidation` extension methods in `Ashlar.Brick.Contracts`
- `ValidateRequiredInputs()`: Validates all required inputs are present, throws `BrickInputValidationException` if any are missing
- `TryValidateRequiredInputs()`: Non-throwing validation with out parameter for missing input names
- `ApplyDefaults()`: Automatically applies default values for missing optional inputs
- Addresses Gap #2 from consumer validation: "BrickInputDefinition has required field but no runtime enforcement"
- Enables brick authors to validate inputs before execution, preventing runtime errors from missing required parameters

### Added — Output formatters for BrickOutput

- New `BrickOutputFormatters` extension methods in `Ashlar.Hosting` for consistent output formatting
- `ToJson()`: JSON formatting with optional indentation
- `ToMarkdown()`: Markdown formatting with headers and structure
- `ToPlainText()`: Simple key-value plain text output
- `ToTable()`: Formatted table with borders and alignment
- Addresses consumer feedback about inconsistent output formatting patterns

### Added — GitHub integration bricks package

- New `Ashlar.Bricks.GitHub` package with common GitHub operations
- `PrStatusBrick`: Analyzes pull request status, reviews, and CI checks
- `CiStatusBrick`: Summarizes workflow runs and check runs for a ref
- Uses the new `TryGet()` pattern for optional parameters
- Integrated with Octokit for official GitHub API access
- Packed by the release workflow (`Ashlar.Bricks.GitHub` on nuget.org from the next release) and verified
  as a standalone consumer by `scripts/verify-github-bricks-package.sh` in the Distribution Matrix Gate
- The bricks are in the `Ashlar.Bricks.GitHub` namespace (was `Ashlar.Bricks.GitHub.GitHub` on master,
  never published); the package depends on `Ashlar.Core.Domain`, not `Ashlar.Infrastructure`

### Added — TryGet methods for BrickInput and BrickOutput

- `BrickInput.TryGet<T>(string key, out T? value)` and `BrickOutput.TryGet<T>(string key, out T? value)`
  provide idiomatic C# pattern for optional input/output reading. Returns `true` and sets `value` when
  the key exists and the type matches; returns `false` and sets `value` to `default(T)` otherwise.
- `BrickOutput.Get<T>(string key, T? defaultValue)` added for consistency with `BrickInput` (previously
  only `BrickInput` had this overload).
- Documentation in `docs/AuthoringBricks.md` shows when to use `Get<T>()`, `Get<T>(defaultValue)`, and
  `TryGet<T>()` for different error-handling strategies.

### Fixed — resource allocation arithmetic

- Use available capacity when planning preemption and retain existing reservations when
  a request cannot fit all resource dimensions.
- Reject negative resource requests and budget maxima; report finite zero utilization
  for zero-capacity budgets.

### Fixed — SDK registration examples

- Include the extension-method namespace required to compile `AddAshlarSdk` in
  the SDK quick start, brick authoring, and integration examples.

### Fixed — isolation between orchestration runs

- Isolate dependency outputs, progress history, health registrations, and resource reservation
  ownership when nested or concurrent calls reuse agent IDs. Keep aggregate resource budgets
  and live health monitoring across runs.
- Preserve progress counts before shutdown, return only the current run’s escalations, and
  avoid accumulating output subscriptions on a shared bus. Operator escalation history remains
  available across runs.
- Clean up failed runs with a bounded shutdown wait while preserving their original error.
  Agent code that ignores cancellation may continue after registration cleanup.

### Fixed — nuget.org post-push visibility poll budget for large packages (0.3.0-rc1)

- `0.3.0-rc1` pack-and-publish ([run 39885204425](https://github.com/IanFrelinger/Ashlar/actions/runs/39885204425))
  pushed every nupkg (OIDC `"Your package was pushed."` including `Ashlar.CLI.0.3.0-rc1`, ~121 MiB),
  then failed the flat-container visibility step after **40×15s** with only `Ashlar.CLI` still HTTP 404.
  Twenty-one sibling packages were already listed. `v0.2.0` had needed attempt **29/40** for the same
  CLI package. Defaults and the short-budget floor move **40 → 80** attempts (still 15s sleep) in
  `scripts/verify-nuget-org-packages-visible.sh`, `verify-nuget-org-package-visible.sh`,
  `verify-nuget-org-registration-versions.sh`, the sha256 post-push verifier, and
  `reusable-release-nuget.yml`. Docs: `PUBLISHING.md`, `GitHubRepoVariables.md`, `CiSecrets.md`.

## [0.3.0] - 2026-10-19

### Added — ReleaseSignOff / rollback / exceptions for the 0.3.0 cut

- `docs/production-readiness/ReleaseSignOff-v1.md` gains a v0.3.0 row for VERIFIED tip
  `f1e0193e1` (readiness run 39263145580). Rollback drill honesty note and non-High/Critical
  exception rows for dogfood/#759 shipping gaps land in the same closeout.
- Card #759 closeout retained abort-on-refusal under `FailurePolicy.Continue`; the owner accepted
  that existing behaviour on 2026-10-23 (SPEC-007 decisions log, Changed entry below and `docs/EgressInventory.md`).

### Changed — default egress is what 0.3.0 changes by default (runbook step 9)

- AirGapped and SecureWorkstation refuse disallowed egress by default (SPEC-007 4.11, #746).
  Full, Server, Edge and System stay in report mode unless opted into enforcement.
  The behaviour, including the host-registered `IEgressGuard` caveat on SecureWorkstation,
  is under "default egress enforcement" below.
- SecureWorkstation's break-glass is `ASHLAR_EGRESS_MODE=report`. It is read once at startup,
  logged at Warning, and stamped on every decision (`ModeBasis` `break-glass`).
- AirGapped ignores `ASHLAR_EGRESS_MODE` and every other lowering override.

### Changed — release-commit pin is 0.3.0

- `VERSION`, `ci/published-version` and `consumer-template/Directory.Packages.props`
  (`AshlarConsumerPackageVersion`) move to `0.3.0` together. Docs that name the current pin
  follow that pin. nuget.org and GHCR still serve `0.2.0` until `v0.3.0` is published; this
  change does not tag and does not add a ReleaseSignOff row.
- Certification trust behaviour of the pin is unchanged from `0.2.0`: `CertificationVerifyOptions.Default`
  and `.Strict` both set `RequireEd25519Signature` and a `MinimumSchemaVersion` floor, and `Strict`
  still requires a gate-emitted artifact and a certifier identity (`consumer-template/CONSUMING.md`).
- `[Experimental]` lines stay in `PublicAPI.Unshipped.txt`. The pin slice did not move API files.
  The promotion review is the next section: zero non-experimental lines moved.
- AirGapped and SecureWorkstation enforce by default. SecureWorkstation's
  `ASHLAR_EGRESS_MODE=report` break-glass is unchanged by the version pin, and
  AirGapped ignores that override (see "default egress enforcement" below).

### Changed — PublicAPI promotion review for 0.3.0 (runbook step 7)

- Reviewed the six `PublicAPI.Unshipped.txt` files (stable tier plus `Ashlar.Abstractions`).
  `Ashlar.Abstractions` has 160 lines, all symbols of the `ASHLAREXP002` surface. Those stay in
  `Unshipped.txt` (owner decision 2026-10-13). `Ashlar.Sdk`, `Ashlar.Client`, `Ashlar.Brick.Contracts`,
  `Ashlar.Authoring` and `Ashlar.Hosting.Bundle` have only the `#nullable enable` header. No
  non-experimental line moved into `PublicAPI.Shipped.txt`. The review did not tag and did not
  add a ReleaseSignOff row.
- cert-gate: `ExperimentalSecurityApiConventionTests.Every_unshipped_line_is_a_header_or_an_experimental_surface_symbol`
  fails if a later unshipped line is neither a header nor that surface.

### Changed — Claude controller launches pass `--safe-mode` (#790, #825)

- Every Claude launch from `tools/autonomy-controller` passes `--safe-mode`. The probe
  `probe-claude-isolation-report.json` (Claude Code 2.1.263) showed that flag keeps operator hooks,
  user skills, agents, slash commands and auto-memory out of fresh and resumed launches without
  dropping OAuth. `--bare` is not passed: it drops OAuth and would break the claude.ai funding route.
  Bundled skills and agents remain.

### Added — `scripts/ctx.py` for bounded repository queries (#814)

- `scripts/ctx.py` answers one orientation question per call: where a type or member is defined, its
  project and smallest solution filter, production and test references, a long document's outline or
  one section, decisions-log rows, and where a config variable is read. The C# index is cached under
  the git directory. `.agents/skills/ashlar-ctx/SKILL.md` and `CLAUDE.md` point at it.
  `tests/scripts/ctx.test.sh` runs in `scripts/ci/run-repo-gates.sh`.

### Fixed — D28 windowing for five unwindowed 7307 refusal Warnings (#805)

- `MeshAutoPullService`, `MeshDiscoveryService`, IDE model discovery (`IdeEndpoints`),
  `ImproveCommand` shared-adaptation broadcast, and `SelfExtendAdmissionBridge` auto-share now
  log refused egress through `EgressRefusalWarnings` (one event 7307 per site and reason per
  five-minute window, with a counted summary on dispose/expiry). `Ashlar.BackgroundAgents.HostRunners`
  is an `InternalsVisibleTo` friend of `Ashlar.Abstractions` for that window. API OTLP startup
  refusal remains one-shot by construction (Known limit). Twins cover the mesh pull and discovery
  loops. Documents: `docs/EgressInventory.md`.

### Fixed — one MEAI refusal audit through the unkeyed router (#760)

- A governed MEAI refusal under the default unkeyed router produces a single
  `denied`/`egress_refused` invocation audit. `EgressGuardChatClient` and an outer
  `AuditingChatClient` no longer both record the same refusal reference.

### Fixed — host opt-out startup Warning uses EventId 7308 (#758)

- `EgressHostClientPolicyActivator` logs each configured `ReportOnlyClients` name at event 7308
  `EgressHostClientOptOut` instead of reusing 7307. Operators filtering on 7307 no longer mix host
  opt-out announcements with refused-probe and health degrade Warnings. Documented in
  `docs/Configuration.md`, `docs/EgressInventory.md` and SPEC-007 PR 4.11 status.


### Added — SPEC-007 disposition index for routed-enforcement and 4.10b Known limits (#812)

- `docs/specs/SPEC-007-disposition-index.md` maps every inherited "Known limits of routed enforcement" bullet and
  each PR 4.10b Known-limits residual to a follow-up card, owner decision, or explicit retained/open disposition,
  with current-source evidence. It does not repair behaviour or accept release risk. `docs/EgressInventory.md`,
  the SPEC-007 status Known-limits paragraph, and `docs/DocsIndex.md` point at the index. #765 / #766 repairs stay
  cited as closed; bind-window and inbound-body residuals remain open/awaiting PR 5.


### Fixed — testing-strategy gate ignores comment-only ProdStyle-path diffs (#757)

- `scripts/ci/pr-testing-strategy-gate.sh` no longer demands a ProdStyle test delta when every
  change under a trigger path is a C# `//` / `///` / block-comment line. `[skip-prod-style]`
  remains for real code exceptions. Twin: `tests/scripts/pr-testing-strategy-gate.test.sh`.


### Changed — readiness runs API-host ProdStyle on net10.0 (#752)

- `ashlar ci verify` keeps the net8.0 `Category=ProdStyle` step and adds the net10.0 step whose filter includes the real API-host twins. Those twins compile only on net10.0, so a net8.0-only pass does not evidence AirGapped and SecureWorkstation refusing by default on that host. The release notes quote the net10.0 `Passed!` line from the verified run. No workflow sets `ASHLAR_EGRESS_MODE`.

### Fixed — CLI refusal exit codes and Docker sandbox classification (SPEC-007 PR 4.9b, #765)

- The CLI exits 77 for a propagated egress refusal and for a local refused decision a command catches or degrades. The invocation retains the refusal across its async work, prints its redacted message, and applies the same rule to direct process-exit handlers. Concurrent and later invocations do not inherit it. This includes optional refused probes; scripts that treated those commands as success must handle 77.
- Docker `run --network=none` with any volume or mount option remains a process export, preventing a socket, pipe or host-root mount from being treated as a Host sandbox. Named volumes are conservatively refused too; current production sandbox arguments need none.
- Operator initiator assignments are pinned to the three export files by a Roslyn certification convention. `docker exec` remains a documented fail-closed limitation, per the owner's 2026-10-14 answer. Remote refusals that had been erased into untyped result data are fixed in this version (cards #802 and #803).

### Fixed — gRPC and Fleet listeners respect restricted profiles (#766)

- On AirGapped and SecureWorkstation, the gRPC server host and Fleet.Host now refuse configured
  non-loopback listeners before bind and verify Kestrel's actual addresses after start, matching the API.
  Missing published addresses fail closed. Loopback listeners and unrestricted profiles still start.
  The existing code-listener bind-to-refusal window and unmediated inbound response bodies remain limits.

### Changed — the security and deployment-profile API ships `[Experimental]` (`ASHLAREXP002`)

- **Breaking for consumers, in effect.** The 23 public types SPEC-007 added to `Ashlar.Abstractions` after
  `v0.2.0` are now `[Experimental("ASHLAREXP002")]`: every public type in `Ashlar.Abstractions.Security` and
  `Ashlar.Abstractions.Security.Egress`, and `AshlarResolvedDeploymentProfileOptions`. Code that names one of them
  no longer compiles until it opts in, with `<NoWarn>$(NoWarn);ASHLAREXP002</NoWarn>` in the project or
  `#pragma warning disable ASHLAREXP002` around the use. No published release contained these types (`v0.2.0`
  shipped none of them), so only code built against an unreleased tree breaks. The owner decided this on
  2026-10-13 (SPEC-007 decisions log). What the id covers, and why: `docs/SdkCompatibilityPolicy.md#ashlarexp002`.
- The surface may change in any release, a patch included, without a deprecation window. `ASHLAREXP001` does not
  cover it: a project that uses both experimental surfaces opts in to both ids.
- **The opt-in covers code that names a type, not every path to the surface.** The attribute is on the types, so a
  member called on an instance that a non-experimental member handed out reports nothing:
  `record.EgressDecision?.Refused` on a `ChatInvocationAuditRecord`, or
  `TrustTierOrder.RecordLabel(a).Dominates(TrustTierOrder.CallerLabel(b))`, compiles with no opt-in. Code that
  depends on the members listed next depends on the experimental surface whether or not the compiler says so.
- **Not experimental (integrator decision):** the SPEC-007 public members of the Substrate packages stay Substrate
  tier, and are disclosed here.
  - **These name an `ASHLAREXP002` type in their signature or implement one of its interfaces.** This is the complete
    set: 21 entries in 5 assemblies, found by reflecting over every non-test assembly a build of `Ashlar.sln`
    produces. The scan read signatures, base types, interfaces and generic constraints; the other assemblies have
    none.
    - `Ashlar.AI.Pipeline`: `ChatInvocationAuditRecord.EgressDecision`; `EgressGuardChatClient`'s constructors and
      its `Request` property; `TrustTierOrder.RecordLabel` and `.CallerLabel`; the
      `ValidateAirGappedMeaiBedrockOptions` constructor.
    - `Ashlar.BackgroundAgents`: `DataSensitivityLabelBridge.ToDataLabel` and `.TryToClearance`; `RAGTool`, which
      implements `IEgressLabelledTool`, and its `ReportRead`.
    - `Ashlar.Infrastructure`: `AshlarInboundListenerPolicy.Refusal`; `LoggerEgressDecisionSink`, which implements
      `IEgressDecisionSink`, and its `Record`; the constructors of `AdaptiveProviderFactory`, `NcrCapabilityRouter`,
      `ValidateAirGappedRunPodOptions`, `ValidateAirGappedBrickHostOptions`,
      `ValidateAirGappedMeshLabWorkerOptions` and `ValidateAshlarInboundListeners`.
    - `Ashlar.Manifest`, inside the `Ashlar.CLI` tool package: `SkillComposition.Decide`.
    - `Ashlar.CLI`, a tool package: the `MeshServeService` constructor.
  - **These name no surface type, and are part of the same work.** Not exhaustive: these come from a lexical scan of
    SPEC-007's implementation commits since `v0.2.0` for public declarations they added to published assemblies, and a
    scan of that kind does not see an existing signature that changed. For example:
    - `Ashlar.Infrastructure`: `AddAshlarEgressGuard`; `EgressGuardOptions`; `EgressDecisionLoggerSubscription`;
      `EgressHttpClientBuilderExtensions.NeverFollowRedirects`; `AshlarInboundListenerOptions`;
      `AshlarInboundListenerPolicy.IsLoopbackEndpoint` and `.CollectEndpoints`; `AddAshlarInboundListenerValidation`;
      `Dispose` on `CompositeBrickRegistry`, `HttpRemoteBrickCatalog`, `MeshLabWorkerExecutorBackgroundService` and
      `ModelArtifactCatalogService` (4.8, #743), and on `ProviderFactory` (4.8b, #800).
    - `Ashlar.Hosting`: `AshlarHostingOptions.EgressMode` and `.Clearance`.
    - `Ashlar.BackgroundAgents`: `AgentCycleResult.EgressRefusals`.
    - `Ashlar.Runtime`: `CapabilityRegistry.Find`; `EndpointHealthMonitor.Dispose`.
    - `Ashlar.Manifest`, inside the `Ashlar.CLI` tool package: `AshlarPolicy.Clearances`; `PolicyClearances`;
      `ExtensionPackage.HighestLevel`.
  - The same list is in `docs/SdkCompatibilityPolicy.md#ashlarexp002`.
- The id and its help link are defined once, in the internal, non-experimental
  `Ashlar.Abstractions.Security.SecurityExperimental` (integrator decision: a public holder would put a stable line in
  `PublicAPI.Unshipped.txt`). The repo's test projects opt in in `Directory.Build.targets`. The 16 shipped assemblies
  that name a type of the surface, and so need the opt-in to build, opt in in their own project files. Four more,
  `Ashlar.Runtime`, `Ashlar.Mcp.Server`, `Ashlar.Transport.A2A.Server` and `Ashlar.Transport.Grpc.Server`, depend
  on the surface only through internal helpers of `Ashlar.Abstractions` and need none.
- cert-gate: `ExperimentalSecurityApiConventionTests` holds the decision. Every type of the surface carries the id
  and the link, every line of the API files that names the surface is owned by such a type, no other
  `Ashlar.Abstractions` type or member carries the id, and no member outside the surface hands out one of its
  types. `DiagnosticSuppressionConventionTests` now governs `ASHLAREXP002` suppressions as it does
  `ASHLAREXP001`'s, each id against its own symbols. It fails a reviewed project-file opt-in that no file of its
  project still needs, and an `ASHLAREXP002` declaration outside `src/Ashlar.Abstractions/`.
- `consumer-template/` and `samples/` need no change: none of them names these types.

### Fixed — refusal masking (SPEC-007 4.8b)

- A refused Ollama availability probe no longer becomes echo output or "provider not available".
  `ProviderBackedModel` throws the refusal itself, so `HotSwappableModel`'s caller receives it under
  `ashlar.model.prefer=deterministic`, under `ASHLAR_ALLOW_MOCK=1` and with neither. Until now the 4.8 sentence
  "unavailable-model fallbacks cannot turn them into echo success" held only for refusals thrown by the model call.
- Behaviour steps follow D23, per step. A refused probe counts as a skipped alternative. When no implementation
  produced output, the first refusal is the step's last error event: instead of "No available implementation",
  and also after a deterministic fallback failed for its own reason. It is appended unless the last error event
  written already carried it (judged from the written text), so a refused last attempt, or a no-output fallback
  that re-wrote its text, is not listed again. A refused attempt followed by a failing fallback lists it at the
  attempt and again at the end, and `IBehaviorExecutor.ExecuteAsync`'s `Errors` then names it twice. Under
  `FailurePolicy.Continue` later steps' errors follow, and `BehaviorExecutor`'s outer catch (a throwing outcome
  recorder or semantic cache, or cancellation, which wins by design) still ends the stream with its own event. A deterministic fallback that succeeds after a refusal completes the step at the event
  level (`StepCompletedEvent`, `BehaviorCompletedEvent.Success`). `IBehaviorExecutor.ExecuteAsync` still returns
  `Success = false` whenever any `StepErrorEvent` was emitted; that predates 4.8b.
- `OrchestrationHotSwappableModel`, which wraps every orchestration agent's model, rethrows a refusal instead of
  answering with its echo model under `ASHLAR_ALLOW_MOCK=1`. Without the flag it throws the refusal itself rather
  than a `ModelUnavailableException` around it.
- `PlanningAgent` (the planning, guide, assistant and wizard agents) rethrows a refusal instead of returning its
  canned recommendation. In an orchestration run that refusal becomes the generic `AgentExecution` escalation
  (`Orchestrator.cs:472-479`), not the `EGRESS_REFUSED` code. This fails closed.
- `SynthesisEngine` rethrows a refusal instead of returning its "Phased approach" fallback resolution. A refused
  synthesis now leaves `NegotiationProtocol.NegotiateAsync` (`NegotiationProtocol.cs:331`, called at
  `Orchestrator.cs:254`) and ends the whole `OrchestrateAsync` run before any agent executes
  (`Orchestrator.cs:520-531` rethrows). This fails closed.
- `ModelBackedMaterialIntelligenceService` and `ModelBackedVectorMapIntelligenceService` (opt-in through
  `ReplaceMapIntelligenceWithModelBackedDefaults`) rethrow a refusal instead of returning heuristic materials or the
  input passed through.
- `ProviderFactory` logs refused availability probes once per site and reason per five-minute window (event 7307),
  and flushes the suppressed count when it is disposed. It now implements `IDisposable`, and the kernel's DI
  container disposes the singleton. The `adapt` and `improve` CLI verbs dispose the service providers they build
  (card #809), so a verb finish flushes the suppressed-count summary; first-warning behaviour is unchanged.
- Card #809 (4.8b refusal/warning-lifecycle limits):
  - **Repaired:** `ProviderFactoryLocalExecutor` returns `EGRESS_REFUSED` with the redacted refusal message/ref
    for wrapped and unwrapped refusals (ordinary failures keep `local.execution_failed`).
  - **Repaired:** `adapt` / `improve` dispose their service providers so the probe Warning window flushes.
  - **Retained:** IDE health and onboarding status still report a refused probe as unavailable (`ProbeProviderAvailability`
    exists via #802/#815, but those endpoints still use `IsProviderAvailable`); `BehaviorExecutor` outer-catch
    cases (cancellation wins by design); a refusal listed twice in `Errors` after a failing fallback
    (D23 per-step ordering tradeoff, not #760).
- Still open (Known limits in `docs/EgressInventory.md`):
  - IDE health and onboarding status report a refused provider as unavailable (retained, card #809; Probe unused);
  - `BehaviorExecutor` outer-catch / double-listed refusal in `Errors` (retained, card #809).

### Fixed — workflow stress/optimize surface typed refusal results (card #802)

- Additive Substrate API: `IProviderFactory.ProbeProviderAvailability` returns availability plus an
  `EgressRefusedException` when the probe was refused (`ProviderAvailabilityResult`). `IsProviderAvailable`
  is unchanged. Recorded under `docs/SdkCompatibilityPolicy.md` (Substrate).
- `ashlar workflow stress` no longer reports success when every run was skipped because a refused probe failed
  preflight: refused runs are `egress_refused` failures. Other all-skipped preflight failures remain passed.
- `ashlar workflow optimize` names the refusal (including `ref=`) in its result path instead of
  "Provider unavailable."

### Fixed — workflow agent nodes throw a refused behaviour step (card #803)

- Additive Substrate API on `StepErrorEvent`: optional `Cause`, `RefusalErrorCode`, and `RefusalRef`.
- `BehaviorExecutor` attaches the typed refusal to step error events.
- `WorkflowExecutor.ExecuteAgentNodeAsync` throws that refusal (consistent with brick and cluster nodes) and
  otherwise honours `BehaviorCompletedEvent.Success` instead of always reporting success.
- Agent nodes now match the existing brick/cluster throw behaviour under Continue (card #803). The owner
  accepted the existing abort behaviour for card #759 on 2026-10-23; see the Changed entry below.

### Changed — a refusal at a brick or cluster node ends a workflow run under `FailurePolicy.Continue` (SPEC-007 4.8, disclosed in 4.8b; #759 closeout)

- Since 4.8 (#743), when every implementation of a workflow cluster step failed and one of them was refused, the
  refusal ends the whole workflow run, even when the cluster's `FailurePolicy` is `Continue`. `WorkflowExecutor`
  rethrows it from the cluster (`WorkflowExecutor.cs:391`), the node loop has no per-node catch (`:102-118`), and
  the run raises `WorkflowFailedEvent` and rethrows (`:136-140`). A brick node throws the refusal the same way
  (`:309`). This fails closed, and 4.8 did not record it.
- **Owner decision (card #759, 2026-10-23):** "Stop and document current behavior" retains the existing
  abort-on-refusal behaviour under `FailurePolicy.Continue`. #834 had retained it as an integrator decision
  on 2026-10-22; the SPEC-007 decisions log now records the owner's acceptance for review §10 (c).
  No runtime behaviour changes. Accepted limitation: `docs/EgressInventory.md`.
- That held for brick and cluster nodes only until card #803: an agent node now throws a refused behaviour step
  the same way, and otherwise honours `BehaviorCompletedEvent.Success`.

### Fixed — compat-gate Tier B expected an unconfigured pipeline run to succeed (#797)

- `compat-gate` had been red since #363. Its Tier B runs `scripts/kernel-gate-tier-b.sh`, which ran
  `ashlar pipeline run` with no adapter configured and expected `ok=true` and state `Completed`. Since #363 the
  default placeholder adapters fail closed, which `docs/ProductionReadinessGate-v1.md` §3.C.2 (written in #494)
  requires. From #363 until #522 (2026-09-05) that assertion could not hold under any caller. #522 added
  `ASHLAR_ALLOW_MOCK=1`, a CI stub mode in which the placeholders succeed, and from then on the script passed only if
  its caller exported it: `kernel-gate.yml` does, `compat-gate.yml` does not. Runs 34687917953 (2026-09-12) and
  36775242670 (2026-09-30) failed on it.
- `kernel-gate-tier-b.sh` and `scripts/ship-gate-tier-a.sh` now set `ASHLAR_ALLOW_MOCK` for every CLI run
  themselves. Without it, the run must fail closed, also with test hooks on, and a LiteDB resume must find its
  persisted source and stay `Failed`. A template whose root is a Hybrid stage must fail closed on the agentic
  placeholder too; before this, no leg reached it. With `ASHLAR_ALLOW_MOCK=1`, the run, the Hybrid fallback and a
  LiteDB resume must complete, on the stub's worker ids. `ship-gate-tier-a.sh` was not red, because it set the
  stub on every run. It never checked §3.C.2, though.
- The assertions live in `scripts/lib/pipeline_gate_assertions.py`. `tests/scripts/pipeline-gate-assertions.test.sh`
  runs in the required `shell-lint`. It drives the assertions with real CLI output, including the pre-#363
  fabricated success, and with one-field variants of that output, so that every check in the helper has an input
  it must refuse. `compat-gate.yml` now also triggers on the helper.

### Fixed — saved Claude workflows on a CRLF checkout

- `.gitattributes` keeps `.claude/workflows/*.js` LF on every checkout. With `core.autocrlf=true`, the Git for
  Windows default, they were checked out CRLF. The Workflow tool refuses a script that holds a control
  character, so a saved workflow such as `project-audit` could not be run by name.
  `tests/scripts/claude-workflows.test.sh` now asserts the attribute. `scripts/phase-end/check_workflows.js` now
  refuses a workflow that holds a control character other than tab and newline, which a CRLF fixture proves. To
  fix a checkout made before this change, run `rm <file> && git checkout -- <file>`.
- `tools/autonomy-controller/PILOT-PR4.md`, the throwaway file the PR 4 pilot merged (#777), is removed.

### Added — budgeted autonomy controller: task add --brief (card #776)

- `task add --brief <text>`: a short title, one line, not blank, at most 72 characters (anything else is a usage
  error, exit 2, with nothing written), that is the PR title and the commit subject of the task's controller-opened PR; the full
  `--title` opens the commit body and stays the worker's instruction. Without a brief both are the title, as
  before. The live run of 2026-10-11 (PR #775) opened a PR titled by the whole instruction.
- Ledger schema 3 adds `tasks.brief`: a schema-2 ledger is migrated in place on its first read-write open
  (additive, journalled `schema-migrated`), refused read-only until then, and `restore` accepts a schema-2 backup.

### Fixed — budgeted autonomy controller, PR 5 live-run findings (phase F)

The PR 5 live run of 2026-10-13 (ledger `ctl-pr5-live`, operated by the Codex agent on the owner's delegation:
PRs #786, #787 and #788 opened and closed unmerged, a second transfer refused with exit 6, card #776 parked at 26
of 36 turns) found these. Each code fix has tests that were observed red under a mutation of the fix.

- `tools/autonomy-controller/ashlar_controller/evidence.py`: evidence archives redact the account email: the
  `userEmail` of a Claude transcript's `session_context` attachment and its rendered copy, the Cursor manifest's
  `status_text`, and a safety net over every text member (keeping the commit-trailer address and the reserved
  test domain), each named in `MANIFEST.txt` and the `evidence-archived` row. Four of the six live-run archives
  held the address.
- `ashlar_controller/adapters/cursor.py`: the logged-in `cursor-agent status` text (`Logged in as <account email>`)
  is masked before it is stored or quoted, and a settled run keeps the last `result` event (`result_event`:
  subtype, is_error, duration_ms, session_id, request_id, token usage) as recorded data, never a charge.
- `ashlar_controller/adapters/claude.py`: the allowance is the binding (higher) rate-limit window, named in
  `raw.allowance_window`; the live run recorded 2 percent while the seven-day window stood at 69.
- `status` and `report` show the attempts the budget still permits (min(attempts left, floor(remaining /
  invocation ceiling))): the report printed `2/3 (1 permitted)` for a pool that could not fund another
  invocation. The Codex test fake prints the stdin line the real CLI prints under `DEVNULL`.
- README: the live run's record, the observed Codex, Cursor and Claude stream shapes, capped Claude runs charged
  ceiling + 1 (kept by the owner), the operator's deviations and known limits; `policy.example.json` names
  `composer-2.5` for Cursor.

### Fixed — budgeted autonomy controller, PR 5 pre-flight findings (phase F)

A pre-flight of the owner-run PR 5 live run, before any worker launched, found these in PR 5's code. Each fix
has tests observed red on the unfixed code and hand mutations killed.

- `task transfer` gains `--gh none|cli` and `--workspaces`. Without the PR lifecycle, a previous writer that had
  already completed was settled `done` with its work never committed, pushed or proposed, and the task was then
  re-queued on the new provider. Such a transfer is now refused (`transfer-needs-pr-lifecycle`); with `--gh cli`
  the run is proposed before the move. The transfer reconciles only its own task's runs, journals how each run
  was stopped, and reports `moved`.
- `ashlar_controller/adapters/_exit_recorder.py` (new) and `adapters/cursor.py`: every `tick` is its own process,
  so the exit code of a Cursor run was lost and a clean run settled `no-final-result` (or, when the model's text
  held a quota, rate-limit or network word, was queued again). The CLI now runs under a recorder that writes its
  exit code to the run directory; a finished run is never cancelled; the fake CLI's Windows race is fixed.
- `adapters/codex.py`: a `service_tier` in the operator's `config.toml` (on the probed host `priority`, "2x speed,
  increased usage") is refused before launch, since the policy's speed is standard and no standard value is
  observed. The operator's plugins (computer-use, browser, chrome), notify program and MCP servers are kept out
  of every run (`-c features.plugins=false`, `-c notify=[]`, `-c mcp_servers.<name>.enabled=false`): `-c
  mcp_servers={}`, passed since PR 5, was observed to remove nothing. Codex and Claude never cancel a run whose
  stream has ended (a reused pid would have been killed).
- `run cancel` gains `--adapter`; without it a live run was settled `cancelled` while its worker kept running. A
  cancel now waits for a run still exiting and never settles a completed writer unproposed. `run settle` refuses
  an already-settled run and `--stop-reason completed` of a writer; `readiness evaluate` leaves a task with an
  open PR to the PR phase.
- A failed commit, push or PR after a completed run is journalled `propose-failed` (no traceback; the task
  `needs-reconcile`), and nothing else launches until the operator resolves it.
- The dry run applies the tick's own dispatch rules; redirected output is UTF-8 (a non-cp1252 character in a
  blocker crashed `report > file`); a required check is judged by its newest run (GitHub lists runs newest
  first); a worker's own commits are folded into the controller's commit; commits and PRs name the worker and
  credit Claude only for a Claude run; evidence archives drop the Codex account identifiers from transcripts.

### Added — budgeted autonomy controller, PR 5 (Codex and Cursor adapters, bounded provider transfer)

- `tools/autonomy-controller/ashlar_controller/adapters/codex.py`: the Codex CLI (`codex exec --json`) headless,
  declaring only what a probe of `codex-cli 0.162.0-alpha.17.2` showed on 2026-10-12: the NDJSON event shapes,
  the thread id and `exec resume`, cancel then resume, `--output-schema`, the model id `gpt-6-astra` (the
  example's earlier candidate `sol` is refused with HTTP 400 on a ChatGPT login), a ChatGPT-login route check,
  no turn limit and no allowance figure. The bundled `~/.codex/.sandbox-bin/codex.exe`, which has no code-mode
  host beside it and cannot run a tool, is never selected.
- `ashlar_controller/adapters/cursor.py`: the Cursor agent CLI (`cursor-agent -p --output-format stream-json`)
  headless. The CLI was not logged in when probed, so it declares no capability beyond the route check,
  refuses to launch while `status` says `Not logged in`, charges the full reservation, and keeps a real run's
  output so the first logged-in run records the true shape.
- `task transfer <id> --to <provider>` (`Controller.transfer_task`): moves a task to another provider at most
  `limits.provider_transfers_per_pr` times (counted per budget pool from the journal, before any launch),
  after reconciling an uncertain launch and stopping and settling a running writer through its own adapter.
  The task, its PR row, its attempts and its budget pool are kept; a target in another unit is refused; the
  new provider never resumes another provider's session and gets a fresh clone and the compact handoff.
  `status`, `metrics` and the report show the transfers. `--adapter` is repeatable and accepts `codex` and
  `cursor`.

### Fixed — budgeted autonomy controller, PR 4 pilot findings

- `tools/autonomy-controller/ashlar_controller/lifecycle.py`: a launch that resumes a session stopped at the turn
  ceiling keeps the workspace that run was editing (journalled `workspace-reused`, with a continuation brief)
  instead of a fresh clone that discarded the edits; a missing or empty workspace is still cloned afresh. The PR 4
  pilot of 2026-10-11 redid a whole task this way (README, "Not in PR 4").
- `ashlar_controller/metrics.py`: the report prints a merged PR's state once (`PR #777 merged`, not
  `merged merged`); an outcome that differs from the state is still printed after it.
- README: the pilot's record and the one unexplained figure it produced (a resumed run's `num_turns` 48 under a
  12-turn ceiling, charged in full) under "What is unverified".

### Added — budgeted autonomy controller, PR 4 (operator controls, evidence retention, pilot)

- `tools/autonomy-controller/ashlar_controller/{metrics,evidence}.py` and the CLI: `status` names the evidence of
  each task's last run (run directory, manifest, stdout, stderr, transcript, workspace, archive) and the PR record
  from the ledger and the run directory alone; `report` renders the LLM-free Markdown status report; `metrics`
  gives counts and sums from the ledger (runs by stop reason, PRs by outcome, repair rounds, retries, usage by
  kind, with the estimated API value kept apart from turns); `backup <dest>` copies the ledger through the SQLite
  online backup API; `restore <source> [--replace]` refuses a schema it does not know and a live state it was not
  told to replace, swaps the file atomically, and the restored ledger is opened and verified before it is
  reported; `evidence archive <run>` tars the run directory with the run's ledger rows (never overwriting) and
  `evidence list` lists the archives. `pause`, `resume`, `provider disable|enable` and `run cancel` are proven to
  take effect at the next tick, including for a running repair (the round stays spent, the PR stays open and
  watched, nothing launches for the task). `status` picks the last run by insertion order.
- `ashlar_controller/adapters/claude.py`: the CLI's "Failed to refresh OAuth token: another Claude Code process is
  refreshing it ... usually transient" (observed in the live run of 2026-10-11, with no HTTP status) is classified
  `transient` and retried with backoff, not `auth-missing`; a 401 with the same words is still `auth-missing`.

### Added — budgeted autonomy controller, PR 3 (PR lifecycle and fresh context)

- `tools/autonomy-controller/ashlar_controller/{lifecycle,prs,gitops}.py`: the controller clones the current
  base onto `auto/<task>` for the worker, commits and pushes what the worker edited, opens the PR once (an
  existing record or an open PR for the branch is reused), observes the required checks **by head SHA**
  (`repos/<repo>/commits/<head>/check-runs`, so a green run on an earlier head never counts), merges on green
  with `--match-head-commit <head>` and records the merge SHA, runs at most `limits.repair_rounds` repair
  rounds as new runs (no resumed session) briefed only by a compact handoff of failure identities and
  evidence, treats a PR closed without a merge as `closed-unmerged` (never success), and starts the next task
  from the newest merge SHA with a compact handoff instead of the previous transcript. PRs are serial while
  one is open. PR events deduplicated by id trigger one idempotent observation; a repeated id does nothing.
- Schema 2 (`prs.branch/url/title`, `tasks.branch`, `runs.pr_number`) with an in-place, journalled migration
  from schema 1; the policy `pr` section (`repo`, `remote_url`, `base_branch`, `branch_prefix`,
  `required_checks`, `reference_checkout`) with defaults; `tick --gh cli`, `pr list|show|observe`,
  `event ingest --gh cli`; `status` shows the PR record.

### Added — budgeted autonomy controller, PR 2 (Claude adapter and bounded readiness)

- `tools/autonomy-controller/ashlar_controller/adapters/claude.py`: a live adapter over the installed Claude
  Code CLI (headless `-p --output-format stream-json --verbose --strict-mcp-config`, so the operator's
  claude.ai connectors never load into a worker), with a funding-route check before every launch (an
  `ANTHROPIC_API_KEY` in the environment or a non-`claude.ai` login refuses the launch instead of billing
  it), `CLAUDECODE` / `CLAUDE_CODE_*` stripped from the child environment, a manifest written before the
  spawn so an uncertain launch can be reconciled, the result classified into the exact stop reason, the
  CLI's `rate_limit_event` recorded as the subscription allowance in percent and `total_cost_usd` as a
  per-invocation estimated API value, and exact session resume (`--resume`) when a run stopped at the
  turn ceiling. Observed CLI shapes and what remains unverified are in the README.
- Budget: a fresh allowance in `percent` permits a launch iff the unused share of the window exceeds the
  interactive reserve fraction (turns cannot be compared with a percentage); the pool's own unit keeps the
  turn arithmetic.
- `tools/autonomy-controller/ashlar_controller/readiness.py`: parsers for the three gate commands, failure
  identities stable across timestamps, durations and paths, `run_gate` with no retry, one bounded fixer
  launch that falls back to a general-purpose run exactly once when the named agent role is missing, and
  `refuted` to detect a fix that left its failure in place.
- Controller: `invocation-ceiling-reached` requeues without touching the retry counter and the next launch
  resumes the session; `model-unrecognized` parks for a decision; `funding-route-mismatch` blocks on auth;
  a `LaunchRefused` from an adapter settles the run with its reason and releases the reservation; every
  usage observation a run reports is recorded by kind and session; `evaluate_readiness` applies a gate
  report through the same retry-once-then-park counter as a diagnosed run failure.
- CLI: `tick --adapter {fake,claude}`, `readiness run --gate <name> --workspace <path> [--task-id <id>]`,
  `readiness evaluate --task-id <id> --report <json>`. `policy.example.json` names `claude-sonnet-5`, an
  id the CLI recognises (the PR 1 candidate `claude-sonnet-5-5` is refused before any request).

### Added — budgeted autonomy controller, PR 1 (policy and durable state)

- `tools/autonomy-controller/`: a standard-library Python controller with an operator policy loaded from
  outside every checkout, SQLite state for tasks, budget pools, runs, events, usage observations and
  milestone posts, a single-writer lease that does not take over an expired holder until it is confirmed
  stopped, atomic launch reservations, cumulative per-task budgets shared by split tasks, event
  deduplication, recovery of uncertain launches, `status` / `pause` / `resume` / `tick --dry-run`, and a
  fake adapter. No live model call; the suite runs in `shell-lint` through
  `tests/scripts/autonomy-controller.test.sh`.

### Added — agent clearances and skill composition (SPEC-007 PR 5 first slice, #748)

- An agent's clearance comes from `ashlar.policy.yaml` (`clearances.default` and `clearances.agents`). A missing clearance is `Public`. A non-canonical clearance rejects the policy. `docs/Configuration.md` ("Agent clearances") documents the block.
- A host may only tighten that ceiling. `AshlarHostingOptions.Clearance` is met with the policy clearance; an unparseable host value fails closed to `Public`.
- A sealed skill declares its highest level on the package (`HighestLevel`). The seal covers it. The signed gate record does not. A missing level is `SystemHigh`.
- `SkillComposition.Decide` refuses composing a skill above the agent's clearance; no production composition path calls it yet, so a valid clearance changes no running behaviour. Inbound response bodies are not mediated by this change.

### Changed — default egress enforcement (SPEC-007 4.11, #746)

- AirGapped and SecureWorkstation enforce by default. Full, Server, Edge and System remain report mode unless
  opted into enforcement. SecureWorkstation's environment-only report break-glass (`ASHLAR_EGRESS_MODE=report`) is
  read once, logged at Warning, and stamped on every decision (`ModeBasis` `break-glass`); a host that registers its own `IEgressGuard` with another profile or `report`
  mode still lowers SecureWorkstation's HTTP and MEAI routes, without the latch or the Warning. AirGapped ignores
  lowering overrides and host guard modes cannot bypass its process floor.
- A refused factory-client send reaches the host as `EgressRefusedException`, which the host's outer generic catch
  sees. For the first hop, resilience handlers on that client (retry, circuit breaker) never see the send, because
  the guard handler sits outside them. A refused redirect hop is decided by the follower directly above the primary,
  so its `EgressRefusedException` passes back out through those handlers; it derives from `Exception`, not
  `HttpRequestException`.
- The other SPEC-007 entries in this version describe each PR as it merged: where they say report-only,
  report-only by default held until this change; opt-in refusal arrived in 4.7 (#742).
- Hosts can configure named factory client exceptions through `EgressGuardOptions.ReportOnlyClients`, including
  after `AddAshlar`. Decisions record `host-opt-out`; every name logs at startup. Ashlar-owned names fail boot,
  AirGapped ignores exceptions, and faults remain fail-closed.
- Seeded leak tests exercise real RAG, governed models, Bing, factory clients and a loopback redirect. They check
  refused sends, redacted observations, unknown labels, open reads, nested frames, host faults and child processes.
  Read-side clearance wiring and declassification remain later SPEC-007 work.

### Changed — explicit egress and operator exports (SPEC-007 4.9, #744)

- Explicit egress sites refuse before sending, writing or launching a child when policy enforces. Working-tree
  builds/tests remain network exports with `--no-build` or `--no-restore`; local Docker alone is not isolation.
- Named CLI file exports record `operator-verb` report mode through an internal initiator. Publish/share and
  runtime publishing still enforce; a policy refusal in `export`, `mesh export` or `pkg export`/`publish`/`share`
  returns 77 with a redacted reason and reference. Other verbs keep their own exit codes: an EG-PROC-09
  child-process refusal that no handler catches exits 1, `validate` reports a refused test process as a failed
  validation (2), and commands whose catch-all returns `UnexpectedError` exit 10.
  Refused native/cloud exports preserve an existing bundle; allowed replacements remove stale files.
- Refused mesh serving returns 404, discovery continues listening, and OTLP registers neither exporter.
  Auto-share keeps local admission, and refused promotion broadcast no longer audits a successful promotion.
  IDE remote errors use fixed text; optional discovery/pull diagnostics distinguish refusals from ordinary errors.
- Docker SDK references now match Testcontainers' existing Enhanced dependency, avoiding two incompatible
  assemblies with the same name; the test build no longer overwrites that assembly with the legacy fallback.

### Fixed — refusal propagation and remote surfaces (SPEC-007 4.8, #743)

- Policy refusals survive nested exceptions, provider probes and fallback chains. A successful independent
  fallback still wins; otherwise the first refusal reaches the caller. Refusals do not trigger transport
  retries or circuit-breaker failures, and unavailable-model fallbacks cannot turn them into echo success.
- Agent cycles record `egress.refused`, stop immediately on a model refusal, and stop after three refused
  tool attempts. Refused tools do not produce a signed delta or advance the world tick. Validation preserves
  completed results and records missing evidence without inventing failed tests.
- A2A, gRPC and MCP server errors expose only fixed refusal text and a random reference. Catalogs, health
  probes and hosted loops retain their degraded behavior with Warning diagnostics, five-minute suppression
  windows and counted summaries on expiry or disposal. Profile defaults remained report-only (until PR 4.11, #746).

### Added — opt-in egress refusal routes (SPEC-007 4.7, #742)

- HTTP sends, redirect hops and governed MEAI calls stop before the inner transport when their decision
  refuses under enforcement. A typed `EgressRefusedException` preserves the operator decision with a redacted
  local message. Host guard faults become fail-closed `NoDecision` results under process enforcement.
- Refusals appear at Warning with timed five-minute suppression summaries, EventSource event 2 and the MEAI
  invocation audit. DI fallback diagnostics distinguish failed resolution from a missing registration.
  Logging and audit faults cannot bypass refusal. Opaque redirects are diagnosed after the response and
  cannot undo a send already made by the transport.
- All profiles still defaulted to report (until PR 4.11, #746). Catch-all/remote refusal handling, explicit sites
  and the profile switch were left to SPEC-007 4.8, 4.9 and 4.11 (#743, #744, #746).

### Fixed — integrated security records and local repository checks

- Re-measured SPEC-007 after #738, #739 and #740: 2,148 production files, 149 outbound occurrences,
  67 inventory documentation rows, and 142 certification C# files. Corrected superseded PR references
  and source citations; the scan's non-vacuity thresholds are unchanged.
- The devtest image includes PyYAML, which the workflow and runner-pin repository checks require.
  Rebuild an existing cached image with `ASHLAR_DEVTEST_REBUILD=1 bash scripts/ensure-devtest-image.sh`.

### Fixed — SPEC-007 PR 4.10b inbound and hygiene hardening (#738)

- AirGapped/SecureWorkstation refuse port-only wildcard API listeners before binding and verify actual Kestrel
  addresses after start. Bare IPv6 and mapped loopback binds work; mesh serve keeps its explicit-bind fail-boot rule.
- AirGapped multi-frame vision rejects a cloud resolution before sending frames. The resolved profile's
  `PostConfigure` prevents ordinary later options configuration from lowering the captured profile.
- SecureWorkstation also detects direct SDK MCP HTTP registration. Added runtime twins and profile/MCP conventions.
- Recorded the post-bind window, composition snapshot, host-controlled options overrides, and Bedrock's
  boot/first-resolution validation timing; inbound response mediation remains PR 5.


### Added

- **SPEC-007 PR 4.5 / 4.5b: subject producers, still report-only.** Self-extend declares `agent:<id>` at
  `SystemHigh` around the cycle, admission and auto-share. Every tool call has an open read frame pinned at
  `SystemHigh`, implementing the owner’s 2026-10-06 rule; Scenario B records `SystemHighData`. The flow returns
  to the reported result only after in-order disposal, while work created inside the read keeps its pinned frame.
  `IEgressLabelledTool` receives a `ReadReporter` with only `Report`, so a tool cannot complete or end its own read.
  `RAGTool` reports canonical hit labels, empty results as `Public`, and custom or unknown levels as `SystemHigh`.
  Only the stores’ typed pre-read refusal counts as read-nothing; arbitrary exception messages cannot obtain that
  classification by copying its diagnostic. Governed targets other than `local:`/`cloud:` observe `SystemHigh`
  before each streamed update and on completion or fault, including synchronous policy denial. Production frame
  entries and labelled-tool implementers are pinned by convention facts. The changed reporting signature and
  new `ReadReporter` are recorded in `PublicAPI.Unshipped.txt`.

- **`Ashlar.Abstractions.Security`: Bell-LaPadula security labels and reference-monitor decisions.**
  `SecurityLevel` orders `Public < Internal < Confidential < Secret < TopSecret`, with the names and
  values of the primitive `DataSensitivityLevels`. `SecurityLabel` adds a set of compartments and a
  set of caveats to a level and forms a lattice under `Dominates`, `Join` and `Meet`, with `Public` at
  the bottom and a distinguished `SystemHigh` at the top. It has one canonical text form
  (`Secret//C:ALPHA,BRAVO//K:NOWEB`), `TryParse` accepts only that form, and on a refusal both
  `TryParse` and `ParseOrSystemHigh` give `SystemHigh`. That fails closed for a label on data, which
  only a `SystemHigh` clearance may read; a clearance or write destination that cannot be parsed must
  fall back to `Public` instead, and that is the caller's decision. JSON and TypeDescriptor carry a
  label only as its canonical string and refuse anything else, `null` included. `ReferenceMonitor`
  makes the two Bell-LaPadula decisions, `CanRead` (no read up) and `CanWrite` (no write down). Every
  refusal is an `AccessDecision` carrying an `AccessDenialReason` and a detail that names the offending
  level, compartments or caveats, and `default(AccessDecision)` is a refusal (`NoDecision`), not an
  allow. `HighWaterMark` is a session's running join of the labels it has read, joined atomically
  under concurrent `Observe` calls, and a write is judged against it.

  Additive, with no behaviour change: nothing in the runtime calls these types yet. The new public API
  is recorded in `src/Ashlar.Abstractions/PublicAPI.Unshipped.txt`, so it is not yet shipped. These
  are classification-style controls inside the runtime, not an accredited cross-domain solution. The
  lattice laws, the text form, the level parity, the monitor's decisions and the high-water mark are
  cert-gate tests, listed in `ci/cert-gate-assertions.md`.

- **Security-label bridges for the two existing sensitivity vocabularies.** `TrustTierOrder.RecordLabel`
  and `TrustTierOrder.CallerLabel` (`Ashlar.AI.Pipeline.Rag`) map a RAG trust tier onto a
  `SecurityLabel`, resolving the name through `TryRank` exactly as `RecordRank` and `CallerRank` do, so
  `secret`, `top-secret` and `" Secret "` keep their level rather than failing to parse as label text;
  a blank or unknown record is `SystemHigh` and a blank or unknown caller is `Public`.
  `DataSensitivityLabelBridge.ToDataLabel` and `TryToClearance` (`Ashlar.BackgroundAgents.DataSensitivity`)
  map an `IDataSensitivityLevel` by its `SensitivityValue` alone, never by its name, and fail closed per
  role. As data, no level or a value above 4 is `SystemHigh` and a value below 0 is `Public`; as a
  clearance, no level is `Public`, a value above 4 is narrowed to `TopSecret` (never `SystemHigh`) and a
  value below 0 is refused, because no label lies below `Public`. Both map the level only: every label
  they return has no compartments and no caveats, and the level flags (`AllowsExternalLLM`,
  `AllowsWebSearch`, `RequiresLocalOnly`, `AllowsNetworkExports`) are not carried. Whether the flags
  become caveats is left to a later change.

  Additive, with no behaviour change: nothing calls the bridges or the reference monitor, and
  `TrustTierOrder.IsAllowed`, `VectorDataRagService`'s search filter and re-index downgrade check,
  `DataSensitivityRegistry.CanAccess`, `RagSensitivity` and `DataSensitivityFallbacks` decide exactly
  as before. Over the bridged labels `ReferenceMonitor.CanRead` agrees with `IsAllowed` on every known
  tier and with `CanAccess` on every pair of values in 0 to 4, and is never wider anywhere. Outside 0
  to 4 it is deliberately narrower: data above 4 is `SystemHigh`, so even a custom level above 4 cannot
  read data at its own level, and a clearance below 0 is refused. Within range, the one intended
  difference is an unlabelled or unrecognised record, or unlabelled data: the bridges make it
  `SystemHigh`, which a `TopSecret` clearance may not read, where the legacy rules resolve it to the
  highest known level (`TopSecret` for the primitives) and serve it to a caller at that level. Both
  differences are pinned on both sides and are not wired in. A clearance name resolves through
  `ResolveClearance` before `TryToClearance`, so a registry floor below `Public` is refused rather than
  widened to `Public`. Both projects are substrate-tier packages with no `PublicAPI` files
  (`docs/SdkCompatibilityPolicy.md`), so this entry is the record of the new surface. The parity and
  the fail-closed rules are cert-gate tests, listed in `ci/cert-gate-assertions.md`.

- **`Ashlar.Abstractions.Security.Egress`: a report-only egress guard, its decision log, and a pinned
  inventory of every outbound path.** `IEgressGuard.Evaluate(EgressRequest)` decides whether the
  current label may be written to a destination and returns an `EgressDecision`. It classifies the
  destination by a table derived from the built-in `DataSensitivityLevels` flags: loopback,
  `localhost`, a `unix` or `npipe` socket and a declared `host:` name are inside the host boundary
  (`SystemHigh`), a model is an external model (`Internal`), web search is `Confidential`, a network
  export is `Internal`, and an unknown destination fails closed to `Public`. The current label is the
  join of the high-water marks of the ambient `EgressSubject` frames (see the SPEC-007 PR 4.4 entry
  below), or `SystemHigh` when there is none, and the decision is
  `ReferenceMonitor.CanWrite(current, destination)`. Every decision goes to the
  `Ashlar-Egress` EventSource and to each `EgressDecisionLog` subscriber, except one made on a
  thread that is already publishing a record (an egress that a sink or listener itself causes): that
  decision is returned to its caller and counted, but not published, so the pipeline cannot recurse.
  A record names the destination by scheme, host and port only, never its path, query or userinfo
  (since PR 4.1 a `file:` name is a path and is recorded as written), and it never carries the payload
  or the headers. `EgressGuard` never throws: a fault is recorded with `Fault` set and `Access` left at
  `NoDecision`. `EgressHttp` builds HTTP clients and handlers
  that evaluate every request without reading or buffering its content and return the inner response
  unchanged. On the netstandard2.0 asset, which .NET 5–7 apps resolve, only `SendAsync` is evaluated:
  that asset cannot override `HttpMessageHandler.Send`, so on a runtime that has one (.NET 5 or later)
  a synchronous `HttpClient.Send` or `HttpMessageInvoker.Send` through an `EgressHttp` client or
  handler is refused with `NotSupportedException` before anything is sent, by an internal hop under
  the guard handler (`SynchronousSendRefusedOnNetstandard20Asset`), and no decision is recorded for
  it; `EgressHttp.CreateDelegatingHandler` throws `PlatformNotSupportedException` there (SPEC-007
  PR 4.2). This holds in every mode. On .NET Framework, classic Mono and Unity nothing is refused,
  but the hop is there on every runtime that binds that asset, so code that walks a `Wrap` handler's
  chain through `DelegatingHandler.InnerHandler` stops at it.
  `docs/SdkCompatibilityPolicy.md` says full egress-guard coverage needs the net8.0 or later asset,
  and `EgressHttpNetstandard20TwinTests` (cert-gate) runs the netstandard2.0 build to show it.
  `AddAshlarEgressGuard` (`Ashlar.Infrastructure.Egress`) registers the guard, subscribes an `ILogger`
  sink that writes each decision at Debug under the `Ashlar.Egress` category, and puts the guard
  handler on every `IHttpClientFactory` client in the container with one `ConfigureHttpClientDefaults`
  call. `docs/EgressInventory.md` lists every path by which a request or data leaves an Ashlar
  process, each with an `EG-` id, and `ci/egress-inventory.tsv` pins every outbound site the source
  scan sees, by file and marker.

  Every listed outbound site that is not exempt is routed through the guard, report-only: nothing
  refuses, and the only new effect on a request is the decision recorded for it. HTTP clients go
  through `EgressHttp` or the factory handler (`AddAshlar`, and every other Ashlar member that registers
  a factory client, calls `AddAshlarEgressGuard` after the registration; the consumer SDK's
  `AddAshlarClient` is exempt, and the commercial Fleet registration is covered by Fleet.Host), MEAI chat
  targets through `EgressGuardChatClient`, and the mesh, file-export, process, socket, telemetry, web
  search and experimental Ollama proposer sites through an explicit `Evaluate` before the primitive.
  Each decision goes to the `Ashlar-Egress` EventSource, and
  to the Debug log under `Ashlar.Egress` wherever a logger subscription exists; no shipped
  `appsettings` turns that category on. What routing adds to a container and to a chat client's type
  is under `### Changed`. Because nothing produces a label yet, every decision about a destination
  outside the host reads as a refusal (`SystemHighData`); that is the report, not an enforcement. The
  new public API of `Ashlar.Abstractions` is recorded in `src/Ashlar.Abstractions/PublicAPI.Unshipped.txt`,
  so it is not yet shipped. These are classification-style controls inside the runtime, not an
  accredited cross-domain solution. The convention test that holds the inventory and its routes, the
  behavioural tests of the guard, the HTTP handler and the factory defaults, and the route twins in
  `Tests/Certification`, are cert-gate tests, listed in `ci/cert-gate-assertions.md`.
- **Egress subject frames nest monotonically, and reads are scoped (SPEC-007 PR 4.4).** A decision's
  current label is now the join of the high-water marks of every `EgressSubject` frame the flow is
  inside, live or disposed, not only the innermost one's, so a frame entered inside another can never
  decide below it; the record's basis still names the innermost live subject. A frame that was
  disposed first, such as a parent whose `using` ended while a fire-and-forget task it started is
  still running, still counts for that task, with no frame of its own or in the frames it enters, at
  its mark as it is when the task decides. A flow leaves a frame only by disposing its own head
  while that head is undisposed, and goes back to exactly the frame it was entered under, disposed
  or not, so a task handed a child scope, the flow that entered a frame another flow disposed, and a
  flow that disposes its own frames out of order all stay inside the frame they did not leave. Known limits, fail closed: such a flow's chain grows by one frame each
  time it repeats the out-of-order dispose, and what it reads later raises the subject's shared mark,
  so another session of that subject can decide higher. Neither arises on the flow that entered a
  frame and disposed it in a `using` block, in order, but work created and started inside that frame,
  such as a task or a thread, keeps it for as long as it runs, so what it reads later still raises
  the frame's shared mark. Work keeps the frames of the flow where it captured the execution context
  (a task, timer, registration or continuation where it is created, a thread or a
  `System.Timers.Timer` where it is started), so what a cold task created before the frame and
  started inside it reads never reaches the frame's mark. Enter a frame that way only: not inside an
  async helper, whose frame does not reach the flow that awaits it, and not across a `yield return`
  of an async iterator, whose body resumes on its consumer's flow, so after the first `yield return`
  the rest of the block decides at the consumer's frames and its reads never reach the frame's mark.
  Disposing a frame observes its mark into every frame it was entered inside, and the frame counts as
  live until it has. The new `EgressSubject.Observe(SecurityLabel)` joins a label into every frame on
  the chain at once, only raises, and does nothing with no frame. The new `EgressSubject.BeginRead()`
  returns a `ReadScope` for one read: disposed after `Complete()`, it observes the join of what was
  passed to `Report` (a `Public` report reads nothing), or `SystemHigh` if nothing was reported;
  disposed without `Complete()`, as when the read throws, it observes `SystemHigh` whatever was
  reported. `Observe` never satisfies a read scope. `AgentBus.PublishAsync` now starts every
  subscriber with no egress subject, inside a callback run by an internal
  `EgressSubject.RunDetached`, which puts the publisher's own frame back exactly when the callback
  returns or throws, before any exception filter of the publisher runs, so a subscriber's egress is
  no longer decided at the publisher's mark. Work created and started inside the callback keeps no
  subject; a task, timer, registration or continuation the publisher created and the callback starts
  or triggers keeps the publisher's frame, since each captures the flow where it is created, and a
  thread or `System.Timers.Timer` the callback created and the publisher starts runs in the
  publisher's frame, since it captures the flow where it is started. Still report-only. Until PR 4.5
  no production code entered a frame or began a read, so no recorded decision changed then; the agent
  producers are in PR 4.5. The new public API is in `src/Ashlar.Abstractions/PublicAPI.Unshipped.txt`,
  and the behaviour is pinned by cert-gate tests listed in `ci/cert-gate-assertions.md`.
- **A Claude Code cloud session sets docker up by itself.** A new SessionStart hook,
  `.claude/hooks/session-start.sh` (registered in `.claude/settings.json`), runs only when
  `CLAUDE_CODE_REMOTE=true`: it starts `dockerd` if it is not running, writes a session-local
  `docker` wrapper that gives containers the host network, the session's proxy and its CA bundle,
  and builds the devtest image if it is missing. A run that publishes ports, or names a network
  other than host, is left on its own network with no proxy, because host networking would discard
  its published ports. On a developer machine or in CI the hook exits at once and does nothing.
  `tests/scripts/session-start-hook.test.sh` tests it with fakes in `shell-lint`, which now also
  runs `bash -n` and `shellcheck` over `.claude/hooks/`.

- **`scripts/mutation-check.sh` runs the steps of a mutation check that follow the commit.** In a
  clone of a committed SHA (`--ref`, default `HEAD`) it replaces `--old` with `--new` (or
  `--old-file`/`--new-file` for multi-line text) exactly once and refuses 0 or 2+ occurrences, prints
  the diff as proof, runs the tests in the devtest container (red) and lists the ones that failed,
  restores with `git checkout`, requires an empty `git status --porcelain`, runs them again (green),
  and ends on one line such as
  `mutation hwm-join-dropped: KILLED red=failed:16/120 green=passed:120/120 ref=<sha>`. Exit 0 is
  KILLED, 1 is SURVIVED, and 2 is INVALID, which covers anything that would otherwise be misread: a
  red run that failed with no test summary (a build error is not a kill), a red run whose exit code
  and counts disagree, a red run that executed no test (none selected, or every one skipped, is not a
  survivor), a restore that left the tree dirty, or a green run that did not pass. Only a dotnet
  summary line at column 0, for an assembly the run announced, is counted. `--file` is a literal path
  to a regular file and a symlink is refused, so the source repository is never written to and a
  worktree works as `--repo`. With `--ref HEAD` it names every uncommitted or untracked change in
  `--repo`, since none of them is tested. A run made by the `ASHLAR_MUTATION_RUNNER` override says so
  and its summary line ends in `runner=override`. `tests/scripts/mutation-check.test.sh` drives every
  verdict through a stub runner, and the container path through a fake `scripts/test-in-container.sh`
  committed in its fixture, with no container and no dotnet; `shell-lint` runs it as a discovered
  repo gate.

### Changed

- **HTTP redirect boundaries hardened (SPEC-007 PR 4.3/4.3b).** `EgressHttp` follows only the same
  origin (scheme, host and port; P2), and factory clients follow across origins (P1). On both routes, Ashlar’s
  follower returns a remote redirect into Host or link-local unfollowed and record the attempted hop (owner O2, 2026-10-06).
  The follower preserves the primary's original setting and limit, resolves relative locations and fragments,
  refuses HTTPS-to-HTTP and non-HTTP targets, rewrites methods as the runtime does, clears `Authorization`,
  disposes intermediate responses, and checks cancellation before another hop. Each followed hop is decided.
  Credentialed, unknown, already-started or immutable transports retain their own redirects, so only a
  changed final origin can be reported afterwards. Composite and netstandard2.0 chains avoid duplicate
  followers. Factory binding restores a removed guard (7303), leaves normal logging scopes quiet, and warns
  once per unknown client/type on AG/SW (7304). Explicit no-follow policy follows the named client's request through shared primaries and existing followers without changing another client's policy. SNS clients use the configure-existing `NeverFollowRedirects`
  helper; Bedrock's `RuntimeConfig` disables SDK redirects. Real Kestrel, API and Fleet twins cover these paths.
  Decisions stayed report-only by default (until PR 4.11, #746); recording an enforcing guard's refusal did not
  stop a send until PR 4.7 (#742). See EgressInventory for custom-header, DNS, transport-ownership and post-send limits.
- **AirGapped stays on local execution, and AirGapped and SecureWorkstation inbound listeners must bind loopback (SPEC-007 PR 4.10).**
  The egress guard was still report-only (by default until PR 4.11, #746). Responses on inbound connections are not mediated until PR 5's CanRead
  at the server seams. What this release enforces at boot and at routing:
  - On AirGapped, a remote routing reason (overnight, VRAM, compute class, queue depth) runs locally, with the
    reason `AirGapped: remote execution unavailable; running locally (<reason>)`. An explicit peer-network-only
    request throws and is not sent to a peer or to RunPod. On Full, an overnight job can still select remote.
  - `AdaptiveProviderFactory` on AirGapped does not try OpenAI or Azure, for LLM calls or single-image vision.
    A local resolved provider is tried alone. A non-local resolved name adds neither cloud provider.
  - Boot refuses, on AirGapped only, a non-empty `BrickHost:RemoteCatalogBaseUrls`,
    `Ashlar:RunPod:EnablePeerNetworkRouting=true`, `Ashlar:MeshLab:WorkerExecutor:Enabled=true`, and
    `Ashlar:Meai:Bedrock:Enabled=true`. The same flags still boot on Full.
  - The ollama.com catalog `Enabled` defaults to false on AirGapped when that key is unset. An explicit value
    still wins. The Full default stays true.
  - MCP over HTTP fails boot on SecureWorkstation. Stdio still boots. AirGapped still refuses an enabled MCP
    server. Hosts select HTTP with `WithAshlarHttpTransport` (it registers the marker, then `WithHttpTransport`).
  - On AirGapped and SecureWorkstation, API urls (`ASPNETCORE_URLS` and `Kestrel:Endpoints:*:Url`) and mesh serve
    must bind loopback or boot fails. `127.0.0.1`, `localhost` and `[::1]` succeed; `0.0.0.0`, `+` and `*` fail.
    Bare `::1` was refused by URI parsing in PR 4.10; PR 4.10b adds support.
    PR 4.10 allowed an empty configured URL list. PR 4.10b also checks port-only configuration and verifies
    actual bound addresses; missing or empty published addresses fail closed on AG/SW. Mesh serve reads `ASHLAR_MESH_SERVE_BIND`;
    unset on these profiles is any-interface and fails boot rather than being rewritten. When PR 4.10
    merged, the gRPC server host and `Ashlar.Commercial.Fleet.Host` were outside this rule and not yet
    wired. Both are wired in this version (#766, #811), before the 0.3.0 tag (SPEC-007 decisions log,
    2026-10-13).

- **Egress records that could read Host for a remote peer now name where the data goes (SPEC-007 PR 4.1).**
  Still report-only: the guard refuses nothing. The records below change, and one HTTP client changes
  behaviour.
  - **Behaviour change: the default MEAI Ollama client no longer follows redirects.** `OllamaHttpChatClient`
    built from `MeaiPipelineOptions` (the default `local:ollama` inner client) now turns `AllowAutoRedirect`
    off. A 3xx from the Ollama endpoint fails the call with an `HttpRequestException` instead of re-sending the
    conversation to wherever `Location` points, which no egress record named. An Ollama behind a redirecting
    proxy must be configured with its final URL. A client built with the `HttpClient` constructor is unchanged.
  - Mesh serve (EG-MESH-03) records the pulling peer as `mesh-peer:<ip>` (`mesh-peer:unknown` with no
    address), which is never read as a URL, so it is a network export whatever the IP. A loopback peer was
    recorded as Host, but a local TLS terminator, `ssh -R` or a localhost tunnel delivers every remote puller as
    loopback.
  - The MEAI guard layer (EG-MDL-01, EG-MDL-02) records the destination the inner client names,
    `ChatClientMetadata.ProviderUri`, instead of deriving it from the target key. A custom inner client under
    `local:ollama` is recorded where it dials, and one that names no URI as `meai:local:ollama`, an external
    model; a `cloud:bedrock:*` client that names none keeps the configured region's endpoint, as before.
    `local:onnx` records nothing only when its inner client is the in-process `LlamaSharpChatClient` (a
    type check), so a custom `local:onnx` client is now recorded. The default registrations record what they did.
  - A destination name that starts with `file:`, in any case, is a path: it is recorded as written and never
    read as a URL, and a `file` URI is never Host. An export or shared directory spelled `//127.0.0.1/…` or
    `//localhost/…` (EG-MESH-07, EG-MESH-08 and every other file site) is recorded as a network export, and its
    record keeps the path, as every other file site's does.
  - An Ollama model whose id ends in `-cloud` or `:cloud`, in any case, is recorded as an external model at
    `https://ollama.com`, because the local daemon relays it there: on the MEAI route, from the call's
    `ChatOptions.ModelId` or else the inner client's default model, and by `OllamaProvider`, which records one
    more EG-MDL-07 decision before it sends such a chat.

- **Every Ashlar host now reports its outbound requests to the egress guard (SPEC-007 PR 3b).**
  Report-only: the guard refuses nothing, and each change below adds a decision record, not a refusal.
  - `AddAshlar` calls `AddAshlarEgressGuard` after its own `AddHttpClient`, so every `AddAshlar`
    container (the API, the CLI host and its daemon, Fleet.Host, the MCP and gRPC server hosts,
    `AddAshlarFramework` and the consumer template's host) puts `EgressGuardHandler` in front of every
    handler the client's own configuration adds (only the factory's logging scope handler sits outside it), on
    every `IHttpClientFactory` client, the host's own and third-party clients included, and the OTLP
    exporters' clients when an endpoint is set. Those containers also gain the guard's registrations:
    a marker, `IEgressGuard` (`EgressGuard.ProcessDefault`, added with TryAdd), the decision logger
    subscription, the `EgressDecisionLoggerActivator` hosted service (it does nothing but subscribe)
    and one `IConfigureOptions<HttpClientFactoryOptions>`. Each send costs one `Evaluate`, and each
    handler-chain build one `IEgressGuard` resolve. The primary handler, `BaseAddress`, `Timeout`,
    default headers, handler lifetime and disposal are unchanged.
  - `AddRunPodCapabilityRouting`, `AddNodeCapabilityRuntimeWindows`, `AddNodeCapabilityRuntimeMacOS`,
    `AddNodeCapabilityRuntimeLinux`, `AddModelArtifactCatalog` and, when the worker is enabled,
    `AddAshlarMeshLabWorkerExecutor` call it after their own registrations too. A container that calls
    one of them without `AddAshlar` now also gets `AddLogging`, the hosted activator and `IEgressGuard`;
    it already had `IHttpClientFactory` from its own `AddHttpClient`. With the MeshLab worker disabled
    nothing changes.
  - Every keyed MEAI chat client's outermost type is now `EgressGuardChatClient`, a new public sealed
    type in `Ashlar.AI.Pipeline`, which has no PublicAPI baseline. `GetType()`, `is` checks and
    `GetService(typeof(DelegatingChatClient))` now see it first. It records one decision per call
    (`local:onnx`, in process, records none; PR 4.1 narrows that to the in-process LLamaSharp client, above),
    synchronously and before PolicyGate's audit record, with a destination fixed when the keyed client
    is built (since PR 4.1, an Ollama `-cloud`/`:cloud` model is recorded at `https://ollama.com` per
    call instead), and it swallows an exception from a host `IEgressGuard`.
  - `NativeBundle.StageApp` (public, in the `Ashlar.CLI` tool package) takes a third parameter, `site`,
    the decision's site. Its two callers, `NativeBundle.Stage` and `CloudBundle.Stage`, pass
    `EG-FILE-01` and `EG-FILE-02`.
  - `Ashlar.Commercial.MeshDirector` references `Ashlar.Abstractions` for `EgressHttp`. Its net8.0
    output gains `Ashlar.Abstractions.dll` and app-local `System.Text.Json` and `System.IO.Pipelines`
    10.0.12 (`System.Text.Encodings.Web` 10.0.12 was already there), so its JSON request bodies and
    pretty-printed output now run on System.Text.Json 10 instead of the shared framework's 8.
    `MeshDirectorJsonOutputCharacterizationTests`, committed before the reference, shows both
    byte-identical.

- **The egress guard resolves a mode (SPEC-007 PR 4.6). Every profile still reported, and the guard
  refused nothing (until PR 4.7, #742, and PR 4.11, #746).** Mode plumbing only: no route acted on the mode
  until PR 4.7, and AirGapped and SecureWorkstation kept reporting until the switch (PR 4.11, #746), so until
  then an `enforce` record said what would have been refused, not that a send stopped. The netstandard2.0 asset's refusal of a synchronous
  `Send` (PR 4.2, in the `Ashlar.Abstractions.Security.Egress` entry under Added) is the runtime's,
  not the guard's, and holds in every mode.
  - `EgressDecision` gains `ModeBasis` (what decided `Mode`: `profile:<profile>`, `override`,
    `override-ignored`, `profile:unrecognised` or `fault`), `Refused` (`Mode` is `enforce` and `Access`
    does not allow the egress) and `Ref` (a random 64-bit reference, 16 hex digits). `Mode` is now
    `report` or `enforce`. The `Ashlar-Egress` event 1 appends `modeBasis`, `refused` and `ref` after
    `fault`, and its version goes from 0 to 1; no field is renamed or reordered.
  - `EgressGuard`'s constructor takes a second optional parameter, `egressMode`, and
    `AshlarHostingOptions` gains `EgressMode`, which can only raise the mode and is never bound from
    configuration. The mode setting existed but no route acted on it until PR 4.7 (#742), and every
    profile defaulted to `report` until PR 4.11 (#746); an unreadable mode value, a profile that is none of the six, and a fault while resolving
    the mode fail closed to `enforce`. A guard built with a profile never reads the environment.
    `EgressGuard.ProcessDefault` reads the deployment profile once per decision and records the value
    it resolved the mode from.
  - **`AddAshlar` registers its own guard.** `IEgressGuard` in an `AddAshlar` container is now a guard
    built with the strictest deployment profile noted in the process (the one `AddAshlar` resolved,
    unless an earlier `AddAshlar` noted a stricter one) and the process's mode, in place of
    `EgressGuard.ProcessDefault`. A `ProcessDefault` registration is replaced, including one an
    `AddAshlarEgressGuard` call made before `AddAshlar`, and so is the guard an earlier `AddAshlar`
    registered in the same service collection; a host's own guard is kept. `AddAshlar` also adds one
    hosted service, which logs the mode line at start (`Ashlar.Egress`, event 7302 `EgressMode`) for
    the guard it composed, and a process whose mode is not plain `report` writes that line to standard
    error once. When a host's own guard is the container's guard, the line does not describe it.
  - **Behaviour change: the strictest deployment profile noted in a process wins.** After
    `AddAshlar` has resolved AirGapped, a later `AddAshlar` with another profile in the same process no
    longer lowers `ForbidsRemoteProtocolEgress` or the profile's `DisplayName`, so the MCP and A2A
    option validators stay on AirGapped, and `ProcessDefault` and the later container's own guard
    decide under AirGapped. SecureWorkstation is replaced only by AirGapped. Among the other profiles
    the last one still wins. A host outside this repository that composes two profiles in one process
    will see it.
  - `Ashlar.Abstractions` grants `InternalsVisibleTo` to `Ashlar.AI.Pipeline`, for the refusal surface
    in PR 4.7. The new public API is in `src/Ashlar.Abstractions/PublicAPI.Unshipped.txt`.
    `EgressModeResolutionTests` and `EgressModeProcessBindingTests` pin the mode table and the two
    bindings in cert-gate, and `ProcessGlobalEnvironmentConventionTests` now treats composing
    AirGapped or SecureWorkstation, raising the mode and the reset seam as process-global writes, and
    pins every file that names the reset seam or a member that writes the noted profile or the mode
    latch outside their rules.

- **`Ashlar.CLI` references its test projects only on request.** Unless a build passed
  `-p:IncludeTestProjectReferences=false`, the CLI compiled `Ashlar.Tests.Domain`,
  `Ashlar.Tests.Application` and `Ashlar.Tests.Infrastructure` (and through them, on net10.0,
  `Ashlar.API` with its MCP, A2A and AWS ingress projects) into every build, pack and publish. The
  references are now opt-in with `-p:IncludeTestProjectReferences=true`. NuGet packages do not
  change, because the release pipeline already passed `false`; source builds and the CLI container
  image no longer carry the test assemblies.
- **The devtest image takes the ASP.NET Core 8 runtime from Microsoft's runtime image.**
  `.docker/Dockerfile.devtest` used to run `dotnet-install.sh`, which downloads from
  `builds.dotnet.microsoft.com`, so the image could not be built where only the container registry
  is reachable. It now copies the two 8.0 shared frameworks out of
  `mcr.microsoft.com/dotnet/aspnet:8.0-noble` in a multi-stage build; the result is the same SDK 10,
  real 8.0 runtime and `jq`, and nothing environment-specific (no CA, no proxy) is baked in.

### Removed

- **The product scaffolds, the HTTP demo clients and `Ashlar.Lite` are parked.** Removed from
  master: `products/` (the workstation, cluster, cloud and native scaffolds, `Ashlar.Tests.Products`
  and `products/Ashlar.Products.sln`) with its `products-gate` workflow; the three `docs/demos/`
  clients with `Ashlar.Demos.sln` and `make build-demos`; and `src/Ashlar.Lite`. Nothing on the
  certified-change path referenced them. They are preserved on the `archive/parked-2026-10-03`
  branch, and `docs/ProjectTiers.md` says how to restore one.

  No published package goes away and no public API changes. `Ashlar.Lite` was never on nuget.org;
  its one method, `AddAshlarLite(url)`, called `AddAshlarClient(url)` from `Ashlar.Client`, which
  stays. `AddAshlarWorkstation()` lived in the workstation scaffold, so the docs now spell out what
  it did: `AddAshlarProfile(AshlarDeploymentProfile.SecureWorkstation, o => o.TrustEnabled = true)`.
  `DistributedContractTests` still run, unfiltered, with the rest of `Ashlar.Tests.Contracts` in
  the readiness lanes.

## [0.2.0] - 2026-10-01

### Breaking

- **`CertificationVerifyOptions.Default` is fail-closed, and was not in 0.1.x.** At `v0.1.2` it was
  literally `new()` — no schema floor, no required signature, no pinning. It now sets
  `MinimumSchemaVersion = TrustLoopSchemaVersion` and `RequireEd25519Signature = true`. **Any
  certification record a 0.1.x consumer holds that is schema-v1, or signed with HMAC only, is
  refused after upgrading**, through the same code path and with the same public shape as before.

  This entry exists because nothing else would have told you. The change is invisible to
  `PublicApiAnalyzers` — the property's declaration is unchanged, only the value it is initialised
  to — so no `PublicAPI.*.txt` line moved and no signature broke. It is a behavioural break wearing
  an unchanged API, which is the kind this project's own compatibility policy asks to be written
  down (`docs/SdkCompatibilityPolicy.md`, "Breaking change process", step 2).

  **Migration, exactly.** `CertificationVerifyOptions.Legacy` is `new()` today — byte-for-byte the
  preset `Default` used to be — so a consumer who needs the old behaviour during migration passes
  `Legacy` explicitly and gets precisely what they had. That is a documented downgrade and it is
  marked INSECURE in its own XML docs: it accepts a record whose Ed25519 signature was stripped and
  whose schema was downgraded, which is the attack the floor closes (`certification-evidence.md`,
  limitations 7 and 8). The supported path is to re-mint records through the trust loop and stay on
  `Default`.

  Kept rather than reverted because fail-closed is the correct default for a verifier: a trust
  product whose default preset accepts unsigned records has a default nobody should use.

- **A removed gate-record signature is corruption, and the STORE decides it (SPEC-006 S-6).**
  `GateStore` now decides whether a record with no signature is a *stripped* one from the store's
  other verifying records and a signed activation marker at `.ashlar/gate-signing.json` — never
  from the record itself — and refuses it through the same fail-closed path as a forged one.
  Before this, anyone who could write `.ashlar/gates/` could strip a real admission's signature, or
  hand-write an unsigned `Admitted` record, and it counted toward the self-extension budget. A
  signature must now also be from a key this machine's key material vouches for (`operator.pub`,
  `trusted/*.pub`), so re-signing under a forger's key is caught too. `ashlar keys init` activates
  signing in the project it is run in; `ashlar gates sign-activate` does it for a project set up
  later; `ashlar gates` prints the store's posture above the listing. A store that has never been
  signed behaves exactly as before.

  **Grandfathering is now a list the operator signed, not a date.** The activation marker carries,
  inside its own signed bytes, an `(id, canonical sha256)` inventory of every unsigned record on
  disk at the instant the operator activated, and an unsigned record is readable afterwards only if
  that inventory names it *and* its canonical bytes still hash to the pinned value. The previous
  rule compared a record's `DecidedAt` against a floor derived from the store's own records — and
  on an unsigned record `DecidedAt` is written by whoever wrote the record. An attacker never had
  to strip anything: they could write a brand-new unsigned `Admitted` record dated one second below
  a floor they could read off the store, and it was grandfathered, counted toward the budget, and
  displayed by `ashlar gates` as a decision nobody made. The hash is over the canonical form, never
  the file's bytes, so a reformat or a `text=auto` line-ending change cannot brick an adopted store.

  **Both operator verbs now print what they are about to bless, before the success line.**
  `ashlar keys init` and `ashlar gates sign-activate` print how many unsigned records they are
  grandfathering and how many of those are `Admitted`. **Read that number.** It is the only control
  on the grandfather mechanism and every other part of S-6 is downstream of it — a record planted
  in `gates/` before you activate is blessed permanently and spends self-extension budget, and that
  count is your one chance to object. Both verbs also say, as their own sentence rather than folded
  into a success line, when they replaced a signing marker this machine does not vouch for.

  **Three things got stricter, and each can refuse a store that read fine yesterday.** (1)
  `GetAsync` is now exactly as strict as `ListAsync`: a single-record read resolves the same posture
  over the whole directory instead of reading one file, so one corrupt, stripped, re-signed, renamed
  or duplicated record anywhere under `gates/` refuses `gates --show` of an *unrelated* record, the
  `--admit` pre-flight, package gathering and import dedup. That is the contract, not a regression —
  while the two funnels disagreed, `GetAsync` returned a stripped, state-flipped record that
  `ListAsync` beside it refused, and `gates --admit` reads through `GetAsync`, so it signed tampered
  content under the operator's key. It also resolves by the id *inside* the record rather than by a
  file name. When two files hold one id — only possible in a store that has never been signed —
  the file **named** for that id answers, never whichever the directory happens to enumerate
  first. `ParseAllAsync` now imposes ordinal order by path, because `Directory.EnumerateFiles`
  guarantees none and `gates --admit` reads through this path, so a planted file sorting first
  under an honest record's id could otherwise make that proposal permanently undecidable with
  nothing overwritten. A never-signed store is otherwise unchanged: copies still list and still
  count. (2) A record file must be
  named for the id inside its own signed bytes (`{id}.json`): the id is signed, the file name is
  not, and the budget counts files, so one admission copied to two more names used to read as three.
  (3) Activation refuses outright if any record file already violates that — before writing
  anything, while the store still reads and the files can still be moved — because a marker minted
  over such a store would refuse every later read and `--repair` would re-mint the same broken set.

  **Marker format break.** A `.ashlar/gate-signing.json` written by an earlier build of this branch
  carries no inventory and is refused **by name** on every read, not with a JSON error and not
  reinterpreted — reading a missing inventory as "grandfather everything" is the forgery the
  inventory exists to stop.
The remedy is **`ashlar gates sign-activate --repair`**, which re-mints the inventory over the
  store as it stands while keeping the original activation instant. The type is branch-local and
  unreleased, so nothing is owed a migration; what is owed is that the refusal names the remedy,
  and it does.

  **Read this before upgrading a node that ever ran keyless and later gained a key:** its store is
  *half-signed* — records decided after the first signed write, without a key, are now refused as
  stripped by every keyed reader, so `gates`, `AdmittedInWindowAsync` and the background-agent
  report fail closed on it, and a keyless process (a container, a CI runner, another service
  account) can no longer write into it at all: `ProposeAsync` throws naming `ashlar keys init`.
  That is the store doing its job, not an outage. The remedy for the *writer* is a key
  (`ashlar keys init`, or `ASHLAR_KEY_DIR` pointing at the operator's key directory). **The remedy
  for a half-signed history is `ashlar gates sign-activate --repair`**: it enumerates the unsigned
  records, pins each one by its canonical hash into a marker your key signs, dates the marker at
  the earliest instant the surviving signatures already prove rather than at now, and prints the
  count and the admitted subset so you can refuse the number before it lands. **An earlier version
  of this entry told you to *archive* the offending records out of `gates/`. Do not do that — it
  was wrong.** Removing records is the budget forgery this change exists to stop: every removed
  admission raises the remaining self-extension budget by one, because the budget counts what is
  present, and removing a *refused* record lets the same proposal be made again and admitted. The
  kernel's own refusal messages now say so, and a keyed write into a store whose marker went
  missing refuses rather than quietly re-blessing whatever is left.

  Pinned in cert-gate by `GateSignatureExpectationTests`,
  `GateRecordReadFunnelConventionTests`, `GateStoreAnchorProvenanceConventionTests` and
  `GateSignatureResidualTests`. **Recorded residuals** live in SPEC-006 §4 S-6 — fourteen of them,
  each with a test that performs the attack and asserts the store does *not* catch it, except two
  that say why no honest test can exist. The ones to know before you deploy: an actor who strips
  *every* signature **and** deletes the marker leaves no anchor in the state root at all, so the
  store reads clean for **every** reader — there is **no keyed-reader advantage**, because a keyed
  reader holds public key material and not a memory of this store, and an earlier note here claimed
  otherwise; the trust root is a directory and nothing signs it, so a `.pub` dropped into
  `trusted/` makes a forged signature pin; a record planted *before* you activate is blessed
  permanently; deleting a record still raises the budget and also erases a recorded refusal, until
  SPEC-003's chained ledger exists; and one misnamed file in `gates/` holds a store permanently
  un-signable.

- **`VERSION` is `0.2.0`.** The minor moved rather than the patch because signed bytes changed: #592
  gave every `double` one canonical decimal form across all three target frameworks (the
  netstandard2.0 asset under Mono had been writing different digits from net8.0/net10.0), and the
  canonical payload is what every certification signature is computed over. Both golden corpora
  changed with it. #621 compounds it: a host supplying a brick signer now mints composition records
  under its own key rather than the committed dev key. A record minted under `0.1.2` and the same
  record minted now are not byte-identical, so `0.1.3` would have mislabelled a compatibility break
  as a safe patch for anyone holding stored signed records.

- **Limitation 9 is CLOSED.** *(This entry was written earlier the same day as "closed in part"; the operative half closed later on 2026-09-13. The composition signer now takes the injected brick signer as its key holder and delegates the MAC to it, and the shipped DI registration supplies that signer, so a host that configures a real key mints composition records under it with no host code change. No key material crosses the boundary: neither type exposes a key accessor. Pinned by `CompositionSignerKeyThreadingTests` and `CompositionSignerKeyPathConventionTests` in cert-gate; the last detection residual closed the same day: the gate now compares its two signers at construction and warns when they were built independently — reference identity only, never a refusal, and exempt when both are on the committed dev key.)* The original entry follows.

- ~~**Limitation 9 is closed in part, and the record now says which part.**~~ **SUPERSEDED by the entry above, the same day.** Kept because it is the provenance of the partial close, not because it is current. It read: `CompositionCertificationRecordSigner` honours an explicit `hmacKey` ahead of the environment and the committed dev constant, and computes its honesty flag from the supplied key rather than from no argument — pinned by `CompositionCanonicalPayloadGoldenTests`, which derives the expected HMAC independently under an explicit key. This shipped with no changelog entry, so the closure had no release-facing provenance until then. It then said *"the operative half is still open"* — **that is no longer true**: the injected brick signer is now the composition lane's key holder and the shipped DI registration supplies it, so a host passing a real key to the brick lane mints composition records under it. That unblocks SPEC-006 S-4's migration path for the composition lane; **S-4 itself is not met** — it requires the committed dev-HMAC default to be removed, and it is still the fallback when no key is configured. Read this bullet as history.

- **Compiler references refuse unavailable inputs.** Caller-supplied missing, blank, directory or
  non-managed paths fail with the offending path before emitting a candidate. Default references
  skip unusable discovered files, repair partial sets from the platform list and refuse a missing
  named framework assembly. The eager check reads the metadata header: a CLR directory alone
  does not establish readability. Certification controls cover real native PE images, non-PE
  files, managed images with damaged metadata signatures, partial defaults, valid fallback and
  successful compilation using a declared dependency.

- **Validation honors caller filters.** The caller's expression now narrows the default sweep,
  preserving the Stress and DockerOptional exclusions even when it contains OR conditions.
  Malformed grouping is refused before any project build. Build/test paths, framework values and
  filters are passed as individual process arguments.

- **Background-agent RAG configuration refuses unsupported stores.** Enabled RAG accepts only
  `in-memory` (ignoring case and surrounding whitespace). Missing providers and names such as
  `sqlite`, `postgres` and `qdrant` fail during loading, spec building and direct registration,
  before an existing registration can be replaced. Built-in storage remains host-wide and
  ephemeral; the example no longer promises a SQLite database. Certification controls cover
  all three entry points, disabled RAG, and real default-service indexing and retrieval.

- **Analyzer samples require usable references.** The shared analyzer test helper refuses unavailable
  explicit anchors and incomplete framework sets, reads PE and metadata headers before accepting discovered DLLs,
  and lets a valid framework file replace an unusable app-local candidate. Required certification
  tests exercise the actual helper source, including native PE refusal, corrupt managed-header
  refusal and fallback, and compiled sample output. A present metadata directory alone does not
  establish that its header can be read.

- **AI Pipeline changes reach the existing automatic test routes.** Kernel Gate and full platform
  readiness now include both the AI production and test trees in their PR/push routing, including
  nested files and shared build inputs. Kernel Tier A already runs the net8.0 Release AI suite;
  native readiness already runs it through `ci verify` and `validate`. The required certification
  convention checks the path semantics, readiness list parity and the direct Make invocation.
  `build-core` already compiles the AI library transitively and is unchanged.

- **Commercial CI coverage records the existing validation sweep.** Native readiness already
  builds and runs all three commercial test projects. Ownership now records that route; a required
  convention checks discovery and commercial project closure, and native readiness checks/uploads
  internally consistent project/TFM receipts. No duplicate suite or fixed test-count floor is added.
  The receipt check establishes observed execution, not full test-selection completeness.

- **Cancellation smoke checks observe the operation they exercise.** Framework cancellation is
  explicit and checked against the pending task's token and canceled state. Peer failover waits
  for the executor's real timeout cancellation before checking the healthy peer's exact output;
  the fallback has a seconds-scale request budget and a separate outer bound fails a missing timer.
  These replace the competing timers and 40 ms fallback deadline exposed by native macOS CI.

- **Pipeline run identity is exclusive.** A destination run ID is created atomically before any
  executor is invoked. Reusing an existing ID now fails with guidance to use a fresh ID; resume
  still copies an existing source into a new destination, including interrupted runs. This closes
  the stale whole-run overwrite without merging outputs or failures from different executions.
  Both stores use the same transforming port, and LiteDB keeps creation inside one transaction.
  The persisted schema is unchanged. Certification assertions and lifecycle tests cover rejected
  duplicates, successful progress, coherent output, concurrent creation and source-preserving resume.

- **Progress and diagnostic markers moved from stdout to stderr** (`[progress]`, `[complete]`, `[NN%]`). **Breaking for anything that scraped stdout for them.** They were written to the same stream as the `--format-json` document and bracketed it, so `--format-json --verbose` produced output no JSON reader could parse — under exit 0, a green light over a broken pipeline. stdout is now the document; stderr carries the narration, which is what `--format-json`'s own help text already promised.
- **`--format-json` is now refused, loudly, by commands that have no JSON rendering** — `verify`, `policy show`, `policy set` — instead of being accepted and silently ignored. **Breaking:** those invocations now exit 1 with an explanation on stderr where they previously exited 0 and printed prose. The shared helper locates the option by **alias**, never by name: System.CommandLine strips the leading `--` from `Option.Name`, so the `o.Name == "--format-json"` test spelled elsewhere in the tree matches nothing and reports "no JSON asked for" on every invocation. `docker`, `test portable` and `test multi-env` still carry that test and still ignore the flag — deliberately untouched here; the helper exists so they can be moved onto it.

- **SPEC-006 S-7 — a signed gate record now names the store it belongs to, and older readers cannot read it.**
  `GateRecord` and `GateSigningActivation` gained `StoreId` (`src/Ashlar.Manifest/Admission/GateStore.cs:59`,
  `GateSigningActivation.cs:79`): 128 random bits of store identity, carried **inside the signed bytes**. A reader
  refuses a record whose `StoreId` disagrees with the store it was loaded from, before that record can anchor, be
  counted toward an admission window, or be read as a decision. That closes a record being lifted from one store
  into another and still verifying.
  **Backward compatible:** `CanonicalJson` omits nulls, so a pre-S-7 record — which has no `StoreId` — still
  verifies unchanged.
  **Forward incompatible, and this is the part to plan around:** `GateRecord` has no extension-data member, so a
  pre-S-7 binary DROPS `StoreId` on deserialize and recomputes different bytes. It reports a post-S-7 store's
  records as carrying a signature that does not verify, and a post-S-7 package as an altered verdict. **A mixed
  0.1.x / 0.2.0 fleet will therefore read legitimate records as forgeries** — upgrade readers before writers, and
  do not diagnose that as tampering. SPEC-006 records the same warning at `docs/specs/SPEC-006-keys-and-signing.md`
  ("New artefacts are therefore unreadable to older readers").

- **`UnitTestFrameworkBridge` is no longer public API of `Ashlar.Infrastructure`.** It was a `public static class`
  packed and published in v0.1.0, v0.1.1 and v0.1.2 — and calling it never worked. `Ashlar.Infrastructure`
  references xunit as `PrivateAssets=all; IncludeAssets=compile`, so the type compiled against xunit, the nuspec
  declared no xunit dependency, and no xunit assembly was packed: a consumer who called it received a
  `FileNotFoundException` for xunit.core instead of a result. **Migration: none is possible and none is needed** —
  there is no configuration under which the old surface returned an answer. A convention gate now refuses any
  public type in a packed assembly that reaches a compile-only package.

- **41 types in `Ashlar.Infrastructure` stopped being public.** That assembly ships — both
  `scripts/pack-ashlar-hosting-graph.sh` and `scripts/pack-ashlar-runtime-graph.sh` pack it — so a
  consumer who referenced one of these by name will no longer compile against `0.2.0`.
  **This is permitted, and this entry is what makes it permitted.**
  `docs/SdkCompatibilityPolicy.md` places `Ashlar.Infrastructure` in the **Substrate** tier, whose
  promise is not that the surface holds but that a change to it is never silent: *a change to a
  substrate package's public surface is permitted in a minor release; making one silently is not.*
  The assembly is absent from the stable-tier table and carries no `PublicAPI.*.txt`, so this record
  is the whole of the disclosure — which is why it enumerates what moved and why, rather than noting
  that something did. The supported way in is unchanged: the stable packages' entry points
  (`AddAshlar`, `IAshlarClient.InvokeAsync`, the authoring base types).
  **Migration:** none. Nothing that ships lost a capability; only the visibility of the type changed.
  IL analysis proposed 52 candidates that no other assembly referenced; the compiler rejected 9 (one,
  `LiteDbDocumentMapper`, is used at 12 sites the analysis could not see) and two documented SDK
  composition entry points — `AddObservationCore`/`AddObservationInfrastructure` and
  `AddRollbackInfrastructure` — were withdrawn by hand, because a DI extension method's in-repo
  reference count is expected to be zero and is evidence of nothing. A convention gate now refuses
  any non-public `*ServiceCollectionExtensions` in a packed assembly.

### Added

- **Validation requires test evidence.** A clean exit without a result file no longer creates a
  passing test. Explicit empty selections remain valid and contribute zero tests. Missing, malformed
  or inconsistent TRX evidence is reported as an `EvidenceErrors` entry and fails validation without
  changing observed test counts. The CLI preserves project evidence errors and empty-selection
  reasons in human output. The non-runnable TestKit helper is excluded from discovery.

- **Consumer-template trust boundary.** The copied host and its documentation explicitly state
  that it executes an unverified brick. The consumption guide distinguishes package restore,
  source/artifact verification and loading the verified bytes. Certification tests cover the
  disclosure and verifier/activator composition; they do not claim packaged host integration.
  The external-product path scan now fails on scan errors as well as forbidden references, with
  positive, refusal and error controls run by the required shell-lint check. The project index also
  lists the two existing certification package samples, restoring the onboarding docs guard.

- **`FileBarrierAuditSinkTests.WriteAsync_CreatesDirectoryWhenMissing` waited for the wrong thing**, and turned master's Full Platform Readiness Gate red (run 34687917934, `Expected collection not to be empty`). It waited on `Directory.Exists(missingDir)` and then asserted about the FILES inside that directory — but the sink creates the directory and *then* writes into it, so the wait returns during the gap and the assertion reads an empty directory. Every sibling test in the file already does this correctly, through `WaitForMinimumLinesAsync`, which polls the thing it is about to assert; this one was the exception. The wait is now the same predicate as the assertion, on the file-level `IoWait` its siblings use rather than a separate 10 s, and the directory is asserted as a *consequence* of the file arriving rather than as a proxy for it. `WaitUntilAsync` also takes a description, because `condition should complete within timeout` tells a reader of a CI log nothing about which of this file's several waits gave up. Proved by pointing the new wait at a prefix nothing writes: it now fails with `timed out after 00:00:20 waiting for an audit file to appear under the directory the sink had to create` instead of an assertion failure somewhere downstream. The race itself is timing-dependent and was not reproduced locally — the evidence is the CI failure, the read of the two orderings, and the eight-test class passing 5/5 after.
- **The certifier's compile check was judged against whatever the host had loaded; it is now a declared reference set.** `RoslynExtensionCompileCheck` (A2) and `RoslynPostApplyVerification` (A4) each carried a byte-identical private `BuildReferenceSet()` that enumerated `AppDomain.CurrentDomain.GetAssemblies()`. Loading is lazy and order-dependent, so the set was a function of the process's history rather than of the code under test, and it was wrong in BOTH directions — not the fail-closed one the class docs claimed. A proposal naming a framework type nothing had touched yet was refused; a proposal naming a type the host had loaded for its own reasons, *including types in the certifier's own assembly*, compiled clean. The check's own first invocation loads Roslyn, so proposal #1 and proposal #2 in one process could disagree about identical bytes. Measured on the real types in the devtest container: the ambient set was 13 references against 173 shared-framework assemblies the host was launched with, and four of nine sample sources flipped verdict on nothing but warmth. Both copies are replaced by one `CertifierReferenceSet` composed from the shared framework read off `TRUSTED_PLATFORM_ASSEMBLIES` — narrowed to the framework directory AND to entries that exist on disk — plus the brick-authoring anchor types, which are now declared once and shared with `BrickCertificationProjectLoader.DefaultCompilationReferences()` so the three stages judge against one surface. Built once per process and shared by both stages, so A2 and A4 cannot disagree about what they compiled. Following #605's `AnalyzerReferenceSet`, with two departures stated in the type: the node's own output directory is NOT part of the set (for a test project that is the sample's intended compile surface; for a deployed node it is whatever shipped beside the host, and including it is what let a proposal reference the certifier's internals), and the absent-platform-list case is a measured runtime branch rather than an assumption a shipped certifier may not make. Every verdict now carries the identity of the set that produced it — `refs: N, set <digest>` — so two nodes that disagree can be told apart from their signed records rather than only by an unexplained rollback. **Scope of the claim:** the A4 verdict decides commit versus rollback with no policy knob; the A2 `build` course gates admission only when the operator's policy lists `build` in `selfExtend.gatesRequired`, and is recorded on the signed append-once record either way. `CertifierReferenceSetTests` pins the positive control (four framework types a bare host does not load), the A2/A4 agreement, the superset relation against what this host actually loaded, the refusal of a proposal naming the certifier's internals, and each published-host refusal; `CertifierReferenceSetConventionTests` freezes where a reference set may be built inside `Ashlar.Infrastructure` at IL level, with both directions and a live sacrificial site driving its classifier. **Not done here, deliberately:** the ambient copy in `src/Ashlar.Tests.Application/Tests/Autonomy/RecursionDisciplineTests.cs` (another project, another gate, its own anchor decision — named in the convention test's stated lens rather than quietly swept in); converging `GateEmittedArtifactCompiler`, whose emitted bytes are hashed into the record and pinned by golden corpora; and giving A2/A4 the implicit usings a brick project has. That last one is worth stating precisely, because it is the measurement that shows the anchors are right rather than merely declared: the repository's own brick template — the canonical shape of `brick`, the only kind the envelope lets a node add — was refused with 19 errors on a cold host because `Ashlar.Brick.Contracts` was not loaded. Against the declared set it compiles, once the seven usings its csproj gets from `ImplicitUsings` are supplied; without them it fails on four missing `using` directives and no unresolved Ashlar type. The references are fixed; reproducing a project's implicit usings in a standalone compile is a separate decision, left open.

  **Measured, per host, because the numbers are not portable.** Windows, net10.0, Microsoft.NETCore.App 10.0.12: the declared set is **177** references (`set 0b0c1b`) - 172 managed assemblies in the framework directory plus 5 anchor assemblies - against **105** in an ambient set built in the same process. Linux, devtest container: the ambient set measured **91** (net8.0), and the declared set **165** (net8.0) / **173** (net10.0) before the framework half was corrected. Two figures printed in the first draft of this entry are withdrawn rather than reconciled: "13 references" (that was one test's ambient set, not the gating host's) and "173 shared-framework assemblies" offered as a net8.0 count (173 is net10.0; net8.0 measured 165). Nothing in the suite asserts a count, for exactly this reason - every assertion is a relation, a named assembly, or a driven refusal.

  **Four things the first version of that helper got wrong, all found in review and all now measured.** (1) It narrowed `TRUSTED_PLATFORM_ASSEMBLIES` to entries whose directory was the framework directory. That list is *resolved*: one path wins per assembly identity and an app-local copy beats the shared-framework copy, so every framework assembly a deployment overrides from NuGet was dropped **entirely** rather than substituted with the framework copy on disk beside it. On net8.0 that was `System.Text.Json`, `System.Text.Encodings.Web`, `System.Diagnostics.DiagnosticSource` and `System.Threading.Channels` - `Directory.Packages.props` pins the first ahead of the 8.0 framework and the other three travel with it - so `System.Text.Json.JsonSerializer.Serialize`, which a brick project referencing `Ashlar.Authoring` builds without complaint, was recorded as a compile error **about the proposal**. The framework half is now the directory listing; the platform list is still read, but only as evidence that this is a framework-dependent host. (2) The only floor was an emptiness check, so a **trimmed** framework directory - the one shape every other guard passes - proceeded on whatever the trimmer left and then refused every non-trivial proposal with unresolved-type diagnostics naming the proposal. Measured: two framework paths composed to three references and proceeded. The floor is now `RequiredFrameworkAssemblies`, nineteen assemblies named because they have shipped in `Microsoft.NETCore.App` on every platform since .NET Core 3.0, and checked against the **composed set** rather than against the path list. (3) The claim that the app output directory is excluded held only for a framework-dependent host: under a self-contained (non-single-file) publish `typeof(object).Assembly.Location` is *inside* the app directory, so reading that directory would have pulled `Ashlar.Infrastructure` and `Microsoft.CodeAnalysis` into the set. That shape is now refused by name. (4) `catch (BadImageFormatException)` around `MetadataReference.CreateFromFile` never fires - measured on Windows, that call returns a reference for a native `.dll` and for a text file renamed `.dll`, and `AssemblyMetadata.CreateFromFile` does the same - so a non-managed entry became `CS0009: PE image doesn't contain managed metadata`, once per compilation, on a verdict about someone's proposal. Thirteen native `.dll`s sit in the 10.0 framework directory on Windows; the check now reads the PE headers eagerly with `PEReader.HasMetadata`. Reverting that one guard alone reddens **eleven** tests, because with the framework directory as the source every compilation then fails.

  **The anchors were also too narrow, which is the half that refused legitimate work.** `docs/AuthoringBricks.md` says the `Ashlar.Authoring` package brings `Brick`, `BrickInput`, `BrickOutput`, `IExecutionContext` and `IBrickExecutor` plus host registration; its csproj reaches those through five assemblies. Anchoring only `Ashlar.Brick.Contracts` refused four sources a brick project builds - `IBrickExecutor`, `IServiceCollection`, `ILogger<T>` constructor injection and `BrickRuntimeSpec` - each of which would have earned a FAILED `build` course on the signed record and, on the A4 side, a rollback off the node. `SelfExtendAuthoringAnchors` now names a type in each of the five. **Narrowed deliberately, and said so:** `Ashlar.Authoring` itself (which declares `AddAshlarBrick<T>()`) and `Ashlar.Hosting` are *not* anchored, because `src/Ashlar.Hosting/Ashlar.Hosting.csproj` has a `ProjectReference` on `Ashlar.Infrastructure` - naming a type in either from inside `Ashlar.Infrastructure` is an assembly-reference cycle, resolving them by file name beside the host is the app-output-directory mechanism this type refuses, and skipping them when absent is the silent partial set it refuses. So a proposal containing host-registration code is refused by A2; that is tolerable only because the envelope lets a node add a `brick` and nothing else, and host registration is not part of a brick. Both halves are pinned so the boundary cannot become an accident. `BrickAuthoringAnchors` stays at the original three and is still what `BrickCertificationProjectLoader.DefaultCompilationReferences()` consumes - asserted, not assumed - so `GateEmittedArtifact` bytes and every golden corpus are untouched. One claim is withdrawn rather than restated: that a brick project *cannot* compile source naming the certifier's internals. Measured from the built package, `Ashlar.Authoring` depends on `Ashlar.Hosting`, which depends on `Ashlar.Infrastructure`, so it can. The property the set has is declaredness - the same bytes get the same verdict on the CLI, an API host and a node - not reachability.

  Built once per process and shared by both stages, so A2 and A4 cannot disagree about what they compiled; every verdict carries the set's identity (`refs: N, set <digest>`), and two successive proposals in one process now have to record the same one. A host that cannot supply a declared set makes `Shared` throw, the throw propagates, and the callers record it as `compile check errored` / `canary errored` - fail-closed AND never readable as "the proposal does not compile". **Scope of the claim:** the A4 verdict decides commit versus rollback with no policy knob; the A2 `build` course gates admission **only when the operator's policy lists `build` in `selfExtend.gatesRequired`** - `AdmissionGate.Decide` walks that list and consults nothing else - and is recorded on the signed append-once record either way. `docs/RunningASelfExtendingNode.md` stated the wide version ("a change that does not compile ... is never admissible") and now states the conditional one, with the YAML an operator needs to make it true. `docs/HowGatesGoQuiet.md` gains a thirteenth entry, **"the guard is written, it compiles, and it cannot fire"**, because two of the four faults above are that shape rather than any shape already on the list: a `catch` for an exception the call does not throw, and an emptiness check standing in for a floor. Both are invisible to reading and settled by one probe, so the rule is that every guard gets an input that reaches it and then gets mutated so it cannot fire — which is now question 8 in that file's checklist. `CertifierReferenceSetTests` pins the positive controls, the A2/A4 agreement, the framework-directory set relation, the app-local-override mechanism, the superset relation against what this host loaded, the documented authoring surface, the host-registration boundary, the chain's narrower anchor list, the non-managed-entry drop and each published-host refusal; `CertifierReferenceSetConventionTests` freezes where a reference set may be built inside `Ashlar.Infrastructure` at IL level, with both directions and a live sacrificial site driving its classifier. Both are listed in `ci/cert-gate-assertions.md` per that file's Rule 2, which the first version of this change did not do. **Not done here, deliberately:** the ambient copy in `src/Ashlar.Tests.Application/Tests/Autonomy/RecursionDisciplineTests.cs` (another project, another gate, its own anchor decision - named in the convention test's stated lens rather than quietly swept in); converging `GateEmittedArtifactCompiler`, whose emitted bytes are hashed into the record and pinned by golden corpora; and giving A2/A4 the implicit usings a brick project has. That last one is worth stating precisely, because it is the measurement that shows the anchors are right rather than merely declared: the repository's own brick template - the canonical shape of `brick`, the only kind the envelope lets a node add - compiles through the real A2 check once the seven usings its csproj gets from `ImplicitUsings` are supplied, and without them fails on four missing `using` directives and no unresolved Ashlar type. The references are fixed; reproducing a project's implicit usings in a standalone compile is a separate decision, left open.
- **Two more places where reflection-based serialization was fail-OPEN, both on the certification path, both now refusals.** #584 and #589 fixed the signing payload; these are the input-hash and determinism producers beside it, and they degrade the same way. Reflection-based serialization does not fail loudly under a trimmed or ahead-of-time publish — it can return an empty or short payload with no exception, or throw `NotSupportedException` when it is disabled outright. **(1) `CertificationGate.BuildInputs` caught that exception, logged a warning, and minted the certificate with NO WITNESS INPUT AT ALL.** The witness input is the record of what was judged; neither `Default` nor `Strict` requires it (they require `gate-emitted-artifact` and `certifier-identity`), so such a record verifies cleanly downstream and no consumer can tell it binds nothing about the specification it was judged against. The trigger is publish mode alone. It now refuses at mint time with a `CanonicalOutputException` carrying the serializer failure, the precedent #584 set for bytes nobody can vouch for. **(2) `BrickOutputSerializer.ToCanonicalJson` feeds an EQUALITY comparison** — the determinism leg runs a brick twice and compares the two strings — so two *different* outputs that both degrade to `{}` compare equal, the leg reports deterministic, and the certificate records a check that never ran. `BrickOutput` holds arbitrary `object` values set by brick code, so there is no closed type set a source generator could cover and reflection cannot be removed; instead the payload's SHAPE is established before the bytes are returned. The invariant is the top-level property count, which is value-independent and fixed by the dictionary handed to the serializer, re-read with `JsonDocument` — reflection-free, so it still works in exactly the configurations where the serializer does not. `CanonicalOutputShapeGuardTests` pins both, including a positive control and a case proving two different outputs do not serialize alike; the guard is exercised directly against payloads a test host cannot make the serializer emit, the same shape `CanonicalPayloadGuardTests` uses and for the same reason. **Still open:** `SessionEnvironmentInputs` serializes `SandboxSpec` and `SessionAttestation` by reflection for its sandbox-spec and attestation input hashes; those are fixed types, so a source-generated context would make them trim-safe, and that is a separate change.
- **`docs/EmbeddingVersionStamp.md`** — a design, not an implementation, for stamping a stored embedding with the generator that produced it. It is the item #582 deferred in writing ("If a persistent store is ever wired up for real, a version column is the right thing to add then, alongside a migration"), so the document has to say what changed; three things did, and the sharpest is that the generator #582 named is not the one that ships. `AshlarKernelRegistrar` phase 13b overrides `IRAGService` unconditionally, so both hosts search `InProcessChunkCollection` through a **Microsoft** `IEmbeddingGenerator` that Ashlar cannot add a member to, behind two `DelegatingEmbeddingGenerator` decorators — a design that only moves Ashlar's own interface leaves the live generator unstamped. It settles the migration in detail, because that is the part that is cheap on paper and expensive in a released schema: `rag_vectors` is created with `CREATE TABLE IF NOT EXISTS` and there is no migration mechanism anywhere in the assembly, so adding a column to the statement is a silent no-op on an existing file and the reader then throws "no such column" at search time; and SQLite rejects `ALTER TABLE ADD COLUMN` with `NOT NULL` and no default on a non-empty table. It also records two things found while checking premises rather than trusting them: `RAGConfig.VectorStoreProvider` is validated non-empty and then never read to select a store, so a config declaring `"sqlite"` is accepted and silently served an in-memory one; and `src/Ashlar.AI.Pipeline/` is in neither of the readiness gate's two path lists, so a change to the generator that is live in every host fires no lane that runs its tests.
- **`UnstableHashKeyConventionTests`** — the frozen inventory of every production `.GetHashCode()` call that is not implementing an equality contract, in the namespace `cert-gate` runs, so a seventh site has to be argued for in a diff a reviewer sees. `string.GetHashCode()` is randomized per process, and the resulting failure is always silent: a cache that never hits looks exactly like a cache that is cold. Six such call sites had accumulated across five files in four assemblies with nothing to slow them down — nothing in `.editorconfig`, `scripts/`, or any workflow bans the shape, and #582's golden constants protect its two generators and nothing else. Three rows remain, each carrying a written verdict on the member itself saying why in-process is sufficient there and exactly what would overturn it: the synthesis cache (an `AddSingleton` registration a consumer can replace with a Redis-backed one, and a 24-hour TTL that already assumes a durability the in-memory store cannot provide); the schema grouping (a dictionary local to one method — where a stable hash is *not* what is wrong, since the hash branch is nearly dead and the key is taken over raw text, so two spellings of one schema already split); and the composition cache (where the real bug is that the derivation is not on the port, so no caller can construct a key that hits). Four facts, not two: a new offender fails, a stale row fails, the classifier is driven directly against a sample carrying both shapes — because both of the first two are satisfied by a classifier that has quietly stopped recognising anything — and the walk's REACH is asserted separately, because all three of those reason about files the walk handed them and none can notice a tree it never entered. That classifier control earned its place twice during development, rejecting a fixed-line-window exemption that laundered an unrelated call sitting under a legitimate override, then an ordering bug that did the same thing one line closer.

- **`docs/HowGatesGoQuiet.md`** — ten ways a check in this repository has stopped answering while still looking like it was, each with the instance that produced it and the fix that closed it: a workflow file invalid at dispatch (zero jobs, no check posted to the PR); a non-required gate going red on `master` after the merge; a `paths:` filter that omits the file the lane reads; a check asserting on an exit code rather than output; a check pointing at a path that does not exist and recording that as a finding; a gate that skips itself when a dependency is missing; a convention test carrying one of its two facts; a verifier refuting on a lens that cannot see the defect; a test that compiles the source where the user compiles the package; and the mute. Linked from `docs/CiGateInventory.md` (which says what exists) and `ci/cert-gate-assertions.md` (which says what the required check carries). It ends with five questions to ask before trusting a gate — the fourth being **mutate and measure**, because this repository has shipped a fix that did not fix the thing twice — and one worked example of a queue note whose premise did not survive being checked.
- **`scripts/test-in-container.sh`** — the bash sibling of `scripts/test-in-container.ps1`, plus the one thing the PowerShell version cannot do: run an **arbitrary** command in `/repo`, not only `dotnet test`. Most of what the container is actually used for is a solution build, a probe script, or a loop that runs one suite ten times to see whether it is flaky, and a `dotnet test` filter cannot express any of those. Same mechanics as its sibling — read-only mount, inner clone (so no Linux `bin/obj` reaches the host tree), the shared `ashlar-nuget-packages` volume — with `--dirty` to carry uncommitted work in as a binary patch plus a tarball of untracked files, and `--repo` for a second clone. **It documents the harness artefact in the file itself**: every build here prints two SourceLink warnings about the inner clone's `origin` being `/src-mirror`, they are absent in CI, and a warning *count* taken from this harness is therefore two higher than the same build in CI — grep the text, never the count. `_handoff/readiness/HARDWARE-BRINGUP.md` gains the usage and loses a stale note claiming four scripts still set `DOTNET_ROLL_FORWARD=LatestMajor`; none of them does.
- **`Dogfood Continuous Proof` could not have proved anything, in three independent ways.** #596 made the file valid YAML, so it started for the first time — and the first run showed the rest. (1) **The readiness check pointed at a file that has never existed**: `src/Ashlar.Infrastructure/Certification/CertificationVerifyOptions.cs`, where the type actually lives in `Ashlar.Certification.Contracts`. So it always took the not-found branch, the canary sweep was always SKIPPED, and the workflow wrote a `GAP` row saying Strict was not ready while master had required the signature for weeks — understating the product, into a ledger that gates a marketing claim. A missing file is now a hard failure of that step rather than a GAP row: a fault in the check and a fact about `Strict` are different things, and conflating them is what kept the wrong path invisible. (2) **The ledger step pushed straight to `master`**, which is a protected branch with five required contexts, strict mode and `enforce_admins`; the bot got a 403, and granting `contents: write` would only move the refusal to branch protection. The row is now published — as a patch artifact and a job summary — for a human to land in a PR, which is how every row in `docs/dogfood-ledger.md` actually arrived. `permissions: contents: read` is now stated rather than inherited. (3) **The sweep is an explicit stub** that returns 1 unconditionally, so the row it produces now says that in words instead of `Sweep exited with code 1`.
- **`Runtime Portability Gate` and `Dogfood Continuous Proof` have never run once, and `shell-lint` now refuses the shape that silenced them.** Both files are rejected by GitHub at dispatch: the run is created, marked failed, contains **zero jobs**, and is named after the file path rather than the workflow's own `name:`. **No check run is posted to the pull request**, so `gh pr checks` lists nothing and a PR looks clean — an advisory, path-filtered gate in that state is invisible twice over. Seven runs each, going back to the day each file was written, while three CHANGELOG entries described what the portability lanes executed. Two distinct faults: `runtime-portability-gate.yml` reads `${{ runner.temp }}` from a **job-level** `env:` block in all three jobs, and the `runner` context is only available from inside a step (the workdirs now come from `RUNNER_TEMP` through `$GITHUB_ENV` in a first step); `dogfood-continuous-proof.yml` passes a multi-line commit message to a single `git commit -m` whose continuation lines start at **column 0**, which terminates the enclosing `run: |` block scalar (now repeated `-m` flags, which git joins with a blank line between them, so the message keeps its paragraphs). `scripts/ci/verify-workflow-context-availability.sh` parses every workflow file and fails on any `runner.`, `steps.`, `job.` or `env.` reference above a step — with `jobs.<id>.outputs` excluded, because that is evaluated after the steps run and reading `steps.*.outputs` there is the only way job outputs are ever written — and on any file it cannot parse at all, which is how the second fault surfaced. It runs in **`shell-lint`**: unfiltered, required, and the workflow whose own header says it exists so parse-level breakage never has to wait for a weekly gate. PyYAML is deliberately not optional there — a check that skips itself when a dependency is missing is the same failure it exists to catch.
- **A third lane in `runtime-portability-gate.yml`: `mono-netstandard20-consumer`.** `scripts/ns20-canonical-bytes-probe.sh` has existed since #585 and **nothing in CI has ever called it** — while netstandard2.0 is the leg that has actually diverged, twice: the verifier contradictions closed by #585 (4 of 7 ns2.0 verdicts contradicting net8.0) and the decimal form of doubles closed by #592. A probe nothing runs is a measurement nobody has taken. netstandard2.0 is not a runtime, so there is nothing to run tests “on”; the lane does what the script always did — builds the shipped ns2.0 assets of `Ashlar.Certification.Contracts` and `Ashlar.Certification.State`, publishes a `net472` consumer against them, and **executes** that consumer under `mono:latest` against the same `canonical-payloads.golden.json` and `transition-entry-hashes.golden.json` the xunit golden suites read. Five sections: canonical payload bytes, certified transition entry hashes, verifier parity with net8.0, the `StateLogVerifier` options overload, and unknown schema versions. **The script now re-reads its own transcript**, in the shape `scripts/portability/net9-probe.sh` already used: it requires a `runtime: Mono` line (a probe that reports `not Mono` measured a different target entirely), all five section `PASS:` lines by their exact text, no `FAIL` lines, a per-case `OK` count above a floor, and a zero exit from the container — so a consumer that exited 0 having checked nothing is a failed run. Measured locally before wiring: 32 per-case checks across 5 sections on `mono:latest`, and with one section's `PASS:` line suppressed the script fails on the missing name. `scripts/ns20-canonical-bytes-probe.sh` is added to both `paths:` lists — it does not live under `scripts/portability/`, and without that line the job would exist and never fire. **Advisory**, like its two siblings: path-filtered so it cannot be required, and no `continue-on-error`, so a red run is a real netstandard2.0 regression.
- **The packed `Ashlar.Certification.Contracts` is now gated on its behaviour, not just on its existence.** Every certification test in this repository compiles `src/`; a consumer compiles a `.nupkg`. Those are different artifacts and nothing compared them — so "`Default` and `Strict` are fail-closed" was a claim about the source tree, asserted nowhere about the thing people install. The release workflow already verified a great deal about the packages (that they exist, that their SHA-256 matches the manifest, that a sample restores and builds against them, that nuget.org serves the bytes that were pushed) and **none of it could tell whether the verifier inside them still refused anything**. `docs/samples/CertificationTrustConsumer` is a consumer that takes a `PackageReference` — never a `ProjectReference`, which would re-answer the question the repository already answers — and prints a transcript of 18 assertions per target framework on `net8.0` and `net10.0`: the five strictness fields of each preset read individually; an HMAC-only record minted with the package's own committed development key refused by `Default`, by `Strict`, and by the overload that names no preset; a schema downgrade, an unknown schema version, a content-hash mismatch and a stripped signature each refused with their own failure code; and three controls — the bound asset matches the consumer's own target framework (read from `deps.json`, because the build copies the selected asset into the output folder and by run time every asset looks alike), the HMAC fallback still reports itself through `UsesDevKey()`, and **one record is trusted**, so a package that refused everything could not pass by refusing. `scripts/verify-packed-certification-trust-behavior.sh` reads that transcript rather than the exit code — it requires `RESULT=OK`, an exact `ASSERTIONS_RUN` count, and each assertion by name, so a *deleted* assertion is a failure rather than a shorter green run. It runs in `security-gate` on every pull request touching the library, the samples, the pack scripts, the root build props, `VERSION` or the release workflow (a packaging change alone can move the answer without touching `src/`), and **twice** in `reusable-release-nuget.yml`: against the packed feed before any push, and against nuget.org after.
- **`docs/samples/CertificationPresetProbe` + `scripts/probe-published-certification-presets.sh`** — the same reading, by reflection, for **any** published version. The typed consumer above will not compile against a version whose API surface differs from today's, and a compile error is a refusal but not a reading; reflection turns a missing member into a line of output (`PRESET Legacy=ABSENT`). It reports and never fails, which is what makes it usable on releases that predate a change rather than only on the one being built.
- **`SchemaVersionFloorTests.Presets_PinEveryStrictnessField`** — the source-side half, in `cert-gate`. `Strict_RejectsRecordWithoutEd25519` already covered `Strict` behaviourally; what nothing read was the fields themselves — `Default`'s schema floor, `Legacy`'s openness on all four — and `IsStrict_ReflectsConfiguredStrictness` is no substitute, because `IsStrict` is an OR over five independent flags and four of them can move without it changing. Each preset field is now pinned by name.
- **`ProcessGlobalEnvironmentConventionTests` blocks the third repeat of the same environment-variable race.** Every test source file that mutates a process-global environment variable and declares facts must carry a `[Collection(...)]` or sit in a frozen inventory of the 22 that do not; a stale row fails too, so the list can only shrink honestly, and a third fact freezes the three collection definitions that do not set `DisableParallelization` so that "joined a collection" cannot decay into a decorative marker. It lives in `Ashlar.Tests.Infrastructure.Tests.Certification`, the only namespace `cert-gate` selects, and is hermetic: pure file reads, with the same nested-checkout pruning as `TestOwnershipConventionTests`. **And the fourth instance was already in CI, intermittently red.** `A2AServerRoundTripTests.Failed_agent_execution_surfaces_as_a_failed_task_result` fails with "Enabled=true is not permitted under the AirGapped deployment profile" whenever the scheduler interleaves it with `ValidateAshlarA2AServerOptionsTests`, which writes `ASHLAR_DEPLOYMENT_PROFILE` and restores it in a `finally` — restoring does nothing about the window. Seen on `master` (`c138f312`) and on an unrelated branch, which is what an intermittent cross-class race looks like: it lands on whichever pull request happens to be running when the scheduler interleaves them. **This is the same defect the MCP client suite already fixed**, in the same variable through the same validator shape (`src/Ashlar.Mcp.Client.Tests/DeploymentProfileEnvironmentCollection.cs`); the A2A server suite was its untreated twin. Both classes now share a `DisableParallelization` collection and the row leaves the frozen inventory, which is the only honest way that list shrinks. The convention test gains the remark that **it sees writers, not readers** — a class that only reads the variable, usually by building a host whose options validator reads it, cannot appear in a scan of this kind, and it is the half that actually fails.
- **Product split scaffolds** under `products/` (workstation, cluster, cloud, native) and framework distributed contracts (`ExecutionEnvelope`, `ResultEvidence`, `ITaskScheduler`, `INativeExecutionHost`).
- **`AshlarDeploymentProfile.SecureWorkstation`** — local trust, agents, RAG, and observation without runtime transport. `AirGapped` remains the slim offline profile. Under AirGapped, MCP client, A2A, and MCP server are all refused. Under SecureWorkstation, MCP client and A2A refuse enablement; local MCP server remains allowed.
- **`products-gate`** runs extractable product scaffolds plus `DistributedContractTests`.
- **`Runtime Portability Gate`** (`.github/workflows/runtime-portability-gate.yml` → `scripts/portability/net9-probe.sh`) — the first 9.0.x runtime pin anywhere in CI. `Ashlar.Certification.Contracts` ships `netstandard2.0`, `net8.0` and `net10.0`; a net9.0 consumer has no asset of its own, so NuGet binds it to `lib/net8.0` — an asset every gate had executed on 8.0 and 10.0 and never on 9.0. The probe packs the contracts with the SDK from `global.json`, publishes a net9.0 consumer of the nupkg **outside** the repo (so NuGet's asset selection, not a `ProjectReference`, is what gets measured), asserts that `lib/net8.0` binding from the consumer's `deps.json`, and then **executes** it on a real 9.0.x runtime: the process must be on 9.x (a silent roll-forward onto 10.x would test nothing new), all five golden canonical payloads must be byte-identical (the probe is the third reader of `canonical-payloads.golden.json`, next to the xunit golden test and the ns2.0 probe — one constant, three readers), a v2 record must mint and verify with HMAC **and** Ed25519 (NSec's `net8.0` asset and its libsodium native load on 9.0 — measured, not assumed), and Default/Strict/pinned verdicts plus every tamper code must match what net8.0 and net10.0 return. Execution rather than compilation on purpose: CI had compiled the ns2.0 asset in three places and caught nothing until a probe ran it. **Advisory**: path-filtered (so it cannot be a required context), not `continue-on-error` (a red run is a real runtime regression), weekly schedule because `setup-dotnet` floats the 9.0.x/10.0.x patch. Locally, hosts without a 9.0 runtime split it as `--build-only` then `--run-in-docker` (`mcr.microsoft.com/dotnet/sdk:9.0`).
- **A second lane in the same workflow: `trim-aot-canonical-bytes`** (`.github/workflows/runtime-portability-gate.yml` → `scripts/portability/trim-aot-canonical-bytes-probe.sh`). `dotnet build` exercises exactly one of the ways a host may publish, and the canonical signing payload and the certified transition entry hash have to come out byte-identical under the others — that is why both producers are written field by field rather than serialized. The probe landed with #589 as a script that nothing in CI ran; it is now a four-job matrix (`trim-partial`, `trim-full`, `trim-full-reflection-on`, `aot`; `fail-fast: false`, so one red mode does not hide the other three), each publishing a minimal certification consumer authored **outside** the repo, self-contained `linux-x64` on net10.0, and **executing** the published binary against the same `canonical-payloads.golden.json` and `transition-entry-hashes.golden.json` the xunit golden suites read. Each job reports the publish mode, the runtime, the trim/AOT analysis warning count and the per-section results to the step summary, and uploads the probe log and the publish log. **A job goes green on what the published binary printed, not on what it returned.** The script re-reads each run's output and requires `PROBE PASS`, all three section verdicts, and one `OK` payload line per case in `canonical-payloads.golden.json` — counted from the corpus, so a corpus that grows without the lane following it fails too. A binary that exited 0 having checked nothing, or one that printed `PROBE FAIL` and exited 0 anyway, is a failed job; `scripts/portability/net9-probe.sh` already reads its own log for the same reason. The configuration name is a closed vocabulary of the four above and the number of configurations that actually ran is counted, so a typo or a rename in `matrix.configuration` fails the job rather than skipping all four checks and reporting success over an empty log.
- **The probe gained a negative half, and the lane would have promoted a weak gate without it.** As written it asserted only that the right bytes came out, which a build whose verifier had been trimmed into unconditional agreement would also pass. Each published binary must now also refuse: a signature altered by one bit and a signature over other bytes (`signature-invalid`), a content hash that no longer binds (`content-hash-mismatch`), a schema version that selects no payload lane (`schema-version-unknown`, and `CanonicalPayloadException` at mint), a proposer supplying one parameter key twice, and each of NaN and the two infinities — twelve refusals, plus a deliberately mutated expectation fed to the byte comparison so the comparison itself is shown to be live. The empty-corpus guard extends to the new block: a probe that checks nothing is not a passing probe. This is the shape `scripts/portability/net9-probe.sh` already used, for the same reason.
- **Both `paths:` lists gained the two entries that would have made the lane quietly inert.** The trim/AOT consumer `ProjectReference`s `Ashlar.Certification.State` and reads `transition-entry-hashes.golden.json`, and neither was in the filter, so a change to the transition builder or its corpus would not have fired the workflow — and the lane would have looked healthy by never running. **Advisory, deliberately:** not added to `required_status_checks`, and no `continue-on-error` anywhere, so a red run is a real publish-mode regression. The step comment repeats why the publish properties live inside the generated consumer csproj and must never become `-p:` switches: a `-p:` is an MSBuild global property, it flows into the referenced multi-targeted projects, the netstandard2.0 leg then refuses to build (NETSDK1124 / NETSDK1207), and the configuration under test is never reached — the lane would go green having measured nothing.

- **An operator can turn on Ed25519 pinning for certification records, and say which keys are trusted.**
  `CertificationTrustPolicy` (`src/Ashlar.Certification.Contracts`, packed into the hosting graph) reads two new
  operator variables, both documented in `docs/Configuration.md`:
  `ASHLAR_CERT_TRUSTED_ED25519_KEYS` pins the set of public keys a record may be signed with, and
  `ASHLAR_CERT_PINNING_REQUIRED` makes a record without a pinned signature a refusal rather than a warning.
  With neither set the behaviour is what 0.1.x did, so this is opt-in; a template that renders
  `ASHLAR_CERT_PINNING_REQUIRED=` with nothing substituted is treated as unset rather than as off.

### Changed

- **`Microsoft.NET.Test.Sdk` 18.5.1 → 18.9.0 and `xunit.runner.visualstudio` 3.1.5 → 4.0.0, re-landed after #574 reverted them — and the bisect says only one of the two was ever implicated.** One container run per cell, same commit, same filter, judged on printed banners: 18.5.1/3.1.5 `Passed! — Failed: 0, Passed: 56`; **18.9.0/3.1.5 `Failed! — Failed: 7, Passed: 49`**; 18.5.1/4.0.0 `Passed! — Failed: 0, Passed: 56`; **18.9.0/4.0.0 `Failed! — Failed: 7, Passed: 49`**. Test.Sdk alone is sufficient and necessary; the xunit adapter major is innocent, and there is no interaction term. The failing 7 are the whole of `SelfRecursiveRegistrationAnalyzerTests`, each on CS1069 for `System.IServiceProvider`, which 18.9.0 causes only by no longer loading the assembly that carries it — see the reference-set fix below. Nothing about the packages is wrong, and nothing in the repository pinned them: `global.json` admits the SDK, the Test.Sdk trio moves in lockstep, `xunit` stays 2.9.3, and `xunit.runner.visualstudio` 4.0.0’s only nuspec dependency is scoped to `net472`, which nothing here targets.
- **The brick scaffolding template no longer drifts away from the central pins.** `samples/templates/brick/__BrickName__Brick.Tests` sets `ManagePackageVersionsCentrally=false` — correct, because scaffolded output is standalone — so the previous central bump left it on 18.5.1 / 3.1.5 and the repository was handing users a runner no gate here had ever run. Both pins move with this change, and `ScaffoldedTemplatePinConventionTests` freezes the agreement in both directions: the next central bump fails until the template moves with it, and if the template ever opts into central management the comparison itself fails rather than passing on nothing left to compare. Measured working rather than assumed: with the central pins reverted in the container and the template left at the new ones, that test is the single red in an otherwise green 2396-test run.
- **Every lane that runs `Ashlar.Tests.Infrastructure` now sits ABOVE the per-test timeouts inside it, and the rule is derived rather than listed.** The first pass at this raised two lanes — `ValidationServiceAdapter` and `CiCommand`’s ProdStyle step, 120s → 720s — and froze them with a check that compared `TestTimeouts`’ literal `int` fields against a hard-coded inventory of those same two files. Both halves were blind by construction, and **twenty-two** lanes were sitting in the blind spots. A deadline written as a numeric literal is not a `TestTimeouts` field: `RuntimeStudioBlackBoxSmokeTests` carries three `[Fact(Timeout = 300_000)]` and `RuntimeStudioBlackBoxPlaygroundTests` three `[Fact(Timeout = 600_000)]`, so the widest deadline the validate sweep can select was never 480s but **600s**, and 720s was 1.2x it rather than the 1.5x the entry claimed. A lane outside those two files was outside the inventory: `make test-prod-style` runs byte-for-byte the same filter as the `ci verify` step at 120s, `scripts/kernel-gate-tier-c.sh` runs a live CI lane at 120s, `make test` sweeps the whole solution at 120s, and the readiness gate — the lane that produced both macOS host kills — ran 180s over those 300_000 ms literals. All twenty-two are raised; `validate` / `ci verify` goes to **900s**, the ProdStyle lanes to 720s, the readiness smoke steps to 450s.
- **`LaneBlameWindowConventionTests` replaces the two-file inventory with a derivation, in the `Certification` namespace so cert-gate runs it.** It reflects over every `[Fact]`/`[Theory]`/`[OptInFact]` in this assembly for the deadline — whatever spelling the number came in — and parses every `dotnet test` invocation in the `Makefile`, `scripts/`, `.github/workflows/` and the three CLI lanes that build their arguments as C# strings for the window, then evaluates each lane’s own `--filter` (a real recursive-descent pass over the vstest grammar, `&` binding tighter than `|`) against the reflected set. Required: window ≥ 1.5x the widest deadline the lane selects. A new lane is covered the day it is written. Three positive controls keep it from passing by finding nothing — an inventory floor, a scan floor naming five files it must still reach, and a proper-subset assertion on the evaluator — and anything it cannot parse (an unresolvable window, an unmodelled filter property) is a hard failure rather than a clean result. Its one blind spot is stated in the test rather than papered over: reflection reaches only the framework the suite runs under, so a lane pinned to the other TFM is left to the run that happens there; cert-gate runs net8.0. Interpolations in C# are deliberately **not** resolved — an unresolved project is in scope and an unresolved filter is the whole suite, because both guesses in the other direction make the requirement looser. `TimeoutConventionTests` keeps the narrower facts it always had. **Landed with `[coordinated-integration]`**, the token `layer-boundary` documents for a change that must span both layers: the two windows are literals in `application/src/Ashlar.CLI/Commands/`, while the guard that freezes them has to live in `src/Ashlar.Tests.Infrastructure` because that is where `cert-gate` — the required check that carries the merge-blocking conventions — runs. Split across the boundary, either the guard lands without the fix and turns that required check red on a finding it cannot act on, or the fix lands on an `application/*` base that refuses `src/` changes so the guard cannot follow it. The application-side diff is two literals.
- **Docs** — product-split, operator env-var tables, protocol, licensing, and CI inventory distinguish `AirGapped` from `SecureWorkstation`, drop the `Ashlar.Client` product-consumption overclaim, and document `products-gate` / `DistributedContractTests` ownership.
- **The published pin moves to 0.2.0.** `ci/published-version`, `consumer-template/Directory.Packages.props` and every consumer doc that names a feed version now say `0.2.0`; GHCR `nexo-cli:0.2.0` is the operator tag (`deploy/node.yml` pins by digest and is re-pinned after publish, since the digest cannot be known before it). The three hand-pinned restore samples move to `System.Text.Encodings.Web` **10.0.12** to match this graph — `tests/scripts/sample-pin-alignment.test.sh` now covers all three rather than one, because the two nuget.org restore samples run *after* `dotnet nuget push` and a stale pin there reds a release whose packages are already public. The v0.1.2 `release.yml` pack-and-publish job timed out on nuget.org index lag after a successful push; visibility/registration polls now default to 40×15s (and raise a shorter repo-var budget) so this tag does not fail the same way.
- **`OllamaProvider` no longer loads the model manifest in its constructor**; call `InitializeAsync` (or rely on lazy refresh via `ValidateModel`/`CheckHealth`). `ProviderFactory` warm-up is asynchronous and bounded to 5 s (#567).
- **The canonical certification payload is now pinned byte-for-byte, and a degenerate one is an error rather than an input.** Those bytes are the message every certification signature — HMAC and Ed25519, v1 and v2 — is computed over, so they are the whole basis on which a signature written yesterday still verifies today. They were produced by reflection-based `System.Text.Json` and checked by nothing: `ci/cert-gate-assertions.md` listed "v1/v2 record bytes are frozen" as a merge-blocking assertion while only the v1 lane had a byte pin, and v2 — the shape every live minter emits — had none. **Reflection-based serialization does not survive trimming or ahead-of-time publishing**, and under those publish modes the payload can serialize to the empty object `{}` or lose properties with no exception, no warning, and nothing in the calling code able to tell: it hashes whatever it was handed. Measured across the publish matrix, the same source produced correct bytes, a throw, or `{}` depending only on the target framework and trim settings — which is not a property that can be reasoned about, only asserted. `canonical-payloads.golden.json` now pins both lanes fully populated, both lanes minimal, and an escaping case, and `BuildPayload` refuses to return a payload that is not its lane's exact property-name sequence. Degeneracy is defined as shape rather than size on purpose: no ignore policy is configured, so every declared property is emitted for every record whatever its values — a legitimate minimal certificate is 276 bytes carrying all 13 v1 names as nulls — which makes size useless as a signal and the name sequence a value-independent invariant of the payload type. The check re-parses with `JsonDocument`, which is reflection-free and therefore still works in exactly the configurations that break the serializer, and it catches a reordering as well as an emptying: a reorder loses no information but changes the bytes, which would silently invalidate every signature already written. **Signing propagates the refusal** — a crash at mint time is the correct outcome for bytes nobody can vouch for — while **verification refuses without throwing into its host**: `VerifySignature` returns false and `CertificationTrustVerifier` reports a new `payload-not-canonical` failure code (and `payload-unbuildable` when the record's own JSON cannot produce a payload at all), built before the signature comparison and unconditionally, because a comparison over bytes whose shape has not been established is not a result worth reporting. **Cross-target equality is now measured rather than assumed.** `Ashlar.Certification.Contracts` ships `netstandard2.0`, `net8.0` and `net10.0`, and the ns2.0 target exists for external consumers; a target that serialized these bytes even slightly differently would recompute a different message and refuse certificates the others accept. `scripts/ns20-canonical-bytes-probe.sh` builds the shipped ns2.0 asset, publishes a `net472` consumer against it and executes that under Mono, checking the **same** checked-in corpus the xunit golden test reads — one constant, two readers, because two independently typed copies would drift and the equality claim would evaporate with them. All five payloads are byte-identical on net8.0, net10.0 and the ns2.0 asset under Mono 6.12. The corpus restricted doubles to exactly representable values deliberately, because decimal formatting of arbitrary doubles was not yet identical across those three targets; the entry below closes that and extends the corpus with the values that were not. The probe is a script, not a CI leg: netstandard2.0 is not a runtime, so there is nothing to run tests "on", and until a workflow calls it this is a repeatable local measurement rather than merge-blocking coverage. **Not yet covered:** other canonical-bytes producers in this tree are not yet pinned or guarded.
- **Every target framework now reaches the same verdict for the same certification record, and a signature a target cannot evaluate is refused rather than skipped.** `Ashlar.Certification.Contracts` ships `netstandard2.0` for external consumers, and that asset has no Ed25519 implementation (NSec ships `lib/net8.0` only). Its `CertificationTrustVerifier` never read `Ed25519Signature`: under options that did not *require* a signature — `Legacy`, or any custom options with `RequireEd25519Signature` false and no pinning — a record carrying an Ed25519 signature that does not verify fell through to the content-hash check and was TRUSTED, while the net8.0 and net10.0 assets refuse the same bytes with `ed25519-signature-invalid`. Measured on the shipped netstandard2.0 asset under Mono against the golden corpus: the two admitted records carrying an Ed25519 placeholder that is not a signature over anything came back TRUSTED under `Legacy` before this change and are refused with the new `ed25519-signature-unverifiable` code after it; the HMAC-only shapes of every admitted record are TRUSTED before and after. The presence test and the key-missing test now sit outside the target-framework fence, so "present" means the same bytes on every target and `ed25519-key-missing` is reported identically; only the evaluation differs, and where it cannot run the record is refused at the same position in the check sequence (after the HMAC, before the content hash), so a multi-fault record reports the same code everywhere. `ed25519-verification-unavailable` keeps its meaning — strictness was requested that this build cannot deliver — and now fires only for an absent signature. **Behaviour change for netstandard2.0 / .NET Framework consumers:** a dual-signed record verified under `Legacy` on that asset was trusted and is now refused; the set of records that asset trusts is a subset of what net8.0 trusts (HMAC-only records), never a contradiction. No in-repo caller is affected: every production caller is net8.0+ and passes `Strict`. `VerifierParityTests` pins the net8.0 side against the same corpus the probe reads, so the subset property is asserted from both sides against one set of bytes.
- **`StateLogVerifier.Verify` gains an overload that takes `CertificationVerifyOptions`; the existing signature is unchanged and still means `Strict`.** The verifier hardcoded `CertificationVerifyOptions.Strict`, and Strict requires an Ed25519 signature — which the `netstandard2.0` asset of `Ashlar.Certification.Contracts` cannot evaluate. On that asset the state-log verifier therefore could never return a trusted verdict (every transition was `behavior-cert-untrusted` with `ed25519-verification-unavailable` inside), with no configuration escape. The new overload places `options` last and non-optional, because the existing overload takes an optional `string? hmacKey` in the slot a nullable options parameter would otherwise occupy and a literal `null` argument must keep meaning "no key"; the existing signature delegates to it with `Strict`, so no caller changes and no default changes. A null options instance is refused (`verify-options-missing`) in the verifier's own refusal convention rather than defaulted — a verifier that was not told how strict to be must not guess. The overload does not widen what the netstandard2.0 asset can trust: a certificate that carries an Ed25519 signature is refused there under every options instance (see the entry above), so only HMAC-only certificates ever verify on it, and the set it trusts stays a subset of what net8.0 trusts. Measured under Mono on the shipped netstandard2.0 assets with `scripts/ns20-canonical-bytes-probe.sh`: a one-transition log bound to an HMAC-only certificate is refused through the existing signature (`behavior-cert-untrusted: ed25519-verification-unavailable`) and trusted through the overload with `Legacy`; the same log bound to a certificate carrying an Ed25519 signature is refused through the overload with `Legacy` (`ed25519-signature-unverifiable`). `AttestedStateLogBindingTests` pins the net8.0 side: the two signatures yield identical results under Strict, Legacy trusts an HMAC-only log Strict refuses, and null options are refused.
- **An unknown certification schema version is now an error on both the signing and the verification paths, not a guess.** `CertificationRecordSigning.BuildPayload` selected the v2 payload lane on `SchemaVersion is not null`, so a record stamped 3, 7 or `int.MaxValue` was serialized in the v2 shape with that number emitted verbatim — and, because `MinimumSchemaVersion` only says "at least this new", cleared the floor of 2 that `Default` and `Strict` apply. Only null (v1) and `TrustLoopSchemaVersion` (2) select a lane now, through one `IsKnownSchemaVersion` used by both paths so they cannot disagree. Signing propagates the refusal as a `CanonicalPayloadException` — the same vehicle a degenerate payload uses, loud at mint time — while every verification path refuses without throwing: `VerifySignature` and `CertificationRecordEd25519.VerifySignature` return false, `CertificationRecordSigner.Verify` returns false (so a stored record carrying such a version no longer loads), and `CertificationTrustVerifier` reports a dedicated `schema-version-unknown` code rather than `payload-not-canonical`, because that code is documented as the serializer degrading under trimming or ahead-of-time publishing (a deployment fault) and an unknown version is a record fault. Precedence is floor first, so an explicit 0 or 1 under `Default` still reports `schema-version-below-floor`. **Byte-neutral for every valid record:** the null and 2 branches are untouched, `canonical-payloads.golden.json` is unchanged, and the golden tests pass against it as-is; measured on the netstandard2.0 asset under Mono, all five payloads are still byte-identical and a record stamped 3 or `int.MaxValue` is refused there with the same code. No in-repo writer mints any version other than null or 2 (`CertificationGate`, `LoadRefusalRecord`, and every test fixture were checked); a record with another version, however it came to be, was previously accepted by a floor and is now refused everywhere. `UnknownSchemaVersionTests` pins every path.
- **The canonical bytes behind every certification signature and every attested state log are now written rather than serialized, so a trimmed or ahead-of-time publish emits the same bytes a plain build does.** The canonical payload is the message every certification signature — HMAC and Ed25519, v1 and v2 — is computed over, and the certified transition entry hash is what `StateLogVerifier` recomputes for every entry in an attested state log. Three producers built them with reflection-based `System.Text.Json`: `CertificationRecordSigning.BuildPayload` (an anonymous type on the v1 lane, a private positional record on v2), `CompositionCertificationRecordSigner.BuildPayload` (a twelve-member anonymous type, live behind `CompositionCertificationGate`), and `CertifiedTransitionBuilder` (a five-member anonymous type). **Reflection-based serialization does not survive trimming or ahead-of-time publishing.** #584 said so and added the shape guard that turns the failure into a refusal, which is the right outcome for bytes nobody can vouch for — but a refusal is still a host that cannot mint or check a certificate. Measured before this change in the devtest container (SDK 10.0.400) on self-contained `linux-x64` publishes that were actually **run**: under `PublishTrimmed` with `TrimMode=partial`, with `TrimMode=full`, and under `PublishAot`, the payload threw `InvalidOperationException` ("Reflection-based serialization has been disabled for this application"); on net10.0 with `TrimMode=full` and `JsonSerializerIsReflectionEnabledByDefault=true` the v1 anonymous type serialized to the empty object and the guard reported it verbatim — `Expected 13 properties [...] in that order; got 0 []`. Under a trimmed publish the payload could serialize to an empty object, and bytes that back a signature must never be silently empty. All four configurations now emit the golden bytes.
- **All three producers write their payload field by field with `Utf8JsonWriter`**, from name constants the shape guard reads as well, so the byte order is the statement order in one method and the canonical form is a property of this repository rather than of whichever `System.Text.Json` build a consumer resolves — `Ashlar.Certification.Contracts` and `Ashlar.Certification.State` ship `netstandard2.0`, `net8.0` and `net10.0`, which are three different serializer builds behind one "canonical bytes" claim. **`Utf8JsonWriter` still does the encoding, deliberately**: compact output; the default JavaScript encoder with its uppercase `\uXXXX` (so `+` in a Base64 hash is escaped and `/` and `=` are not); the `"O"`-format UTC timestamp as a **string**, never the writer's own `DateTimeOffset` overload, which emits `+00:00` and trims trailing fractional zeros; the literal `null` at every level rather than an omitted property; and — at that point — `WriteNumber(double)`, so each target kept its own decimal form. Choosing one decimal form was named there as a different change; it is the entry below.
- **Byte-neutral, and the golden corpus is the acceptance test.** `canonical-payloads.golden.json` is unchanged by this work. All five payloads are byte-identical, byte-length-identical (435 / 276 / 1213 / 391 / 565) and SHA-256-identical: on net8.0 and net10.0 over three consecutive runs each (141 certification tests per run, all green); on the shipped netstandard2.0 asset executed under Mono 6.12; on the .NET 9.0.20 runtime through the packed nupkg bound to `lib/net8.0`; and on net10.0 published `PublishTrimmed`/`TrimMode=partial`, `PublishTrimmed`/`TrimMode=full`, the same with reflection explicitly re-enabled, and `PublishAot` — each self-contained `linux-x64`, each **run**, each with **zero** `IL`/`AOT`/`TRIM` analysis warnings.
- **The two producers that had no byte pin at all now have one, pinned before they were changed.** `composition-payloads.golden.json` (populated, minimal, escaping, mutant-id ordering) and `transition-entry-hashes.golden.json` (genesis, chained, escaping) sit beside the brick corpus in the same shape with the same regeneration ritual, pinning the payload string, its UTF-8 byte length and its SHA-256 — and, for a transition, the Base64 entry hash a caller can observe through the public API. Both were landed against the unchanged implementations first, so the de-reflection had an oracle rather than an opinion. The composition payload's `BuildPayload` and the transition builder's canonical form became `internal` so the pins can see the bytes; going through a signature or a hash instead would report "it moved" rather than which byte moved it. `scripts/ns20-canonical-bytes-probe.sh` gains the transition entry hashes as a fourth check on the ns2.0 asset, and a new `scripts/portability/trim-aot-canonical-bytes-probe.sh` publishes and runs the four trim/AOT configurations above. `scripts/ns20-canonical-bytes-probe.sh` stays a repeatable local measurement that no workflow calls; the trim/AOT probe now runs as the advisory `trim-aot-canonical-bytes` lane (see Added). One thing a corpus cannot pin on its own is which comparer orders a sorted sequence, because ids that read like real mutant ids collate the same way under ordinal and culture rules; the composition corpus gains a case whose ids do not, and `CanonicalPayloadEmitterTests` gains the two the brick lane needs — the mutant-id lists and the `kind`-then-`id` input order.
- **`EnsureCanonical` stays, and its meaning changes.** It is no longer detecting a serializer degrading under a publish mode — no input to the writer can produce another name sequence — so it is a post-condition on the writer, which is exactly what a mistyped name or a swapped pair of write statements would trip. Two names earn it on their own: camel casing lowercases a leading **run**, so the spellings are `brickId` (not `brickID`) and `ed25519PublicKey` (not `ed25519publicKey`), and a one-character slip in either changes every signature in that lane. The composition payload gains a post-condition of the same shape; the transition builder deliberately does not, because `StateLogVerifier` answers with a refusal code rather than an exception and compares the hash rather than the payload, so there is nowhere for one to land — its byte pin is the check.
- **Two narrow behaviour changes.** A proposer that supplies the same parameter key twice now raises `CanonicalPayloadException` where the removed intermediate dictionary raised `ArgumentException`: a JSON writer does not reject a duplicate property name, and a payload carrying one describes no single record. The new exception is the one every verification path already catches, so verification refuses (`payload-not-canonical`) instead of throwing into its host. Reaching it needs a custom `IReadOnlyDictionary`; a real `Dictionary` cannot produce it. And `CompositionCertificationRecordSigner.Verify` now catches `CanonicalPayloadException` beside `FormatException`, so that lane refuses where the brick lane already refused instead of throwing.
- **Still not covered.** Two producers still reach the signed v2 payload through a reflective serializer, and this work changes neither. `SessionEnvironmentInputs` computes `CertificationInput.Hash` by serializing the sandbox spec and the attestation reflectively; `CertificationGate.BuildInputs` (`src/Ashlar.Infrastructure/Certification/CertificationGate.cs:380`) does the same for `request.Witness` and hashes the result into the `witness` input, on the live minting path. `CertificationInput` entries are written **inside** the signed v2 payload, so for either of them a trimmed publish would still produce different signed bytes end to end, for that reason rather than this one. `BrickOutputSerializer.ToCanonicalJson` and `WitnessRunner.CanonicalizeObservation` (witness comparison, not signed) are the same shape. None of them is pinned, guarded or changed here.
- **Two dead `SixLabors.ImageSharp` references are gone from the consumer graph.** `Ashlar.Tools.Dev` declared `SixLabors.ImageSharp` and `SixLabors.ImageSharp.Drawing`, and nothing in the repository uses either — a grep over every `.cs` file finds no using, no type name, not even a comment, and there is no `#if`-guarded or reflection-by-string use to find. They still reached every consumer, because `Ashlar.Tools.Dev` is a `PackageReference` of the `Ashlar.Hosting.Bundle` metapackage: measured, the `Ashlar.API` publish carried 3 `SixLabors` assemblies before this change and 0 after, and the reference consumer host carried them too. The two `PackageVersion` entries in `Directory.Packages.props` go with them so no orphan pin is left behind.

- **A double in the canonical payload is now one chosen decimal form, at one width, on every target — negative zero included.** `WriteNumber(double)` hands the decimal form to whichever formatter the target ships, and the three targets `Ashlar.Certification.Contracts` builds for do not agree. Measured through `BuildPayload` in the devtest container: the shipped `netstandard2.0` asset under Mono 6.12 writes 1/3 as `0.33333333333333331`, 0.007 as `0.0070000000000000001` and 1e-7 as `9.9999999999999995E-08`, where net8.0 and net10.0 (byte-identical to each other on all 18 values probed) write `0.3333333333333333`, `0.007` and `1E-07`. Negative zero diverges in the other direction: net8.0/net10.0 emit `-0`, the ns2.0 asset emits `0`, because Mono's formatter drops the sign of `-0.0` under `"R"`, `"G17"` and the default alike — the sign bit is still observable there (`BitConverter.DoubleToInt64Bits(-0.0)` is correct), only the formatter loses it. These bytes are the message every certification signature is computed over, so a record carrying a non-zero double was signed differently depending on which framework loaded the signer, and a record signed on .NET 10 would not verify against the ns2.0 asset. Since the payload is written rather than serialized, the decimal form is a local decision rather than a serializer behaviour, and it is now made: **17 significant digits on the invariant culture** (`ToString("G17", CultureInfo.InvariantCulture)`), written through `Utf8JsonWriter.WriteRawValue` with input validation left **on**, in both the brick emitter (`CertificationRecordSigning`) and the composition emitter (`CompositionCertificationRecordSigner`). What the width does not fix is the rounding of an exact tie at the 17th significant digit; that residual is stated in full two bullets below.
- **Why G17, and what was rejected on measurement rather than on theory.** Round-trip fidelity is not negotiable for bytes that back a signature, and 17 significant digits is the width at which a binary64 always survives the round trip — a width, not a heuristic, so nothing about it can drift. Every one of the 22 values probed (0, -0, 0.5, 0.25, 1/3, 0.007, ±1e-7, 0.1, `double.Epsilon`, 1e-323, 1e23, 2^53+2, 1e16, 1e21, `MaxValue`, `MinValue`, 1/7, -0.007, 1e-5, 1e-4, 123456789.123456789) formatted G17 to **character-identical** text on net8.0, net10.0 and the ns2.0 asset under Mono, and re-parsed to the identical bit pattern on all three. `"R"` was rejected outright: Mono's `"R"` is not .NET's — 1/3 is `0.33333333333333331` against `0.3333333333333333`, 1e16 is `1E+16` against `10000000000000000`, `double.Epsilon` is `4.94065645841247E-324` (15 significant digits) against `5E-324` — so it would have left the exact divergence it was meant to close, and its meaning changed at .NET Core 3.0 besides. A fixed format was rejected on fidelity: `F17` of `double.Epsilon` is `0.00000000000000000`, the value simply gone, and `F17` of `MaxValue` is a 309-digit integer string; no fixed fractional width spans 10^-324 to 10^308. A hand-written shortest-round-trip ladder (walk G1..G17, take the first precision that re-parses to the same bits) was measured and does work on all three targets — it is the runner-up, and it produces friendlier numbers — but it makes the canonical bytes depend on the **parser** agreeing at every precision as well as the formatter, costs up to 17 format-and-parse cycles per double, and does not actually reproduce .NET's shortest form anyway (`1E+16` for 1e16). One formatter call that only has to agree with itself is the smaller claim — smaller, not empty: at an exact tie it has to agree with the *other* targets' formatters as well, which is the residual the next bullet states.
- **What the chosen width does not fix, measured rather than discovered later.** 17 significant digits is a WIDTH, and a width does not say which way to break a value that falls exactly halfway between two 17-digit decimals — that rounding is still the target formatter's, and the targets break such a tie in opposite directions: Mono 6.12 away from zero, net8.0 and net10.0 to even. Worked case, inside `escapeRate`'s documented 0.0-1.0 range: `0.500003814697265625` (= 0.5 + 2^-18, exactly representable) is written `"escapeRate":0.50000381469726562` on net8.0 and net10.0 and `"escapeRate":0.50000381469726563` on the shipped `netstandard2.0` asset under Mono — same width, different bytes, different signature. Both texts re-parse to the identical bit pattern on their own runtime, so no value is lost; what differs is the bytes, which is the whole of the claim. **No corpus case is such a tie, deliberately** — one would turn `scripts/ns20-canonical-bytes-probe.sh` red over a divergence no producer in this tree can reach (`escapeRate` is survivors over mutants, `durationSeconds` a measured elapsed time) — so `CanonicalDoubleRepresentationTests` pins the value and both known forms instead, and `CertificationRecordSigning.WriteNumberOrNull`, SPEC-006, `CONSUMING.md` and both corpus `_readme`s carry the same qualification. Closing it means deriving the digits from the bit pattern in the emitter rather than asking a formatter for a width: that would move the bytes of every awkward double again, so it is stated here rather than slipped in.
- **Both zeros collapse onto `0`, deliberately, and that is the decision most likely to be "fixed" back.** Forcing `-0` everywhere makes the three writers agree and leaves the system disagreeing: measured under Mono, both `double.Parse("-0")` and `JsonDocument`'s `GetDouble()` on `{"x":-0}` return `+0.0`, while net8.0/net10.0 recover `-0.0` — so a record file written with `-0` yields `+0.0` when an ns2.0 consumer loads it, that consumer re-emits `0`, and the two legs compute different bytes from the same record. Collapsing is stable through emit, read and re-emit on every target, because nothing anywhere has to preserve the sign of a zero. What is given up is the sign bit of zero alone: `-0.0 == 0.0` in IEEE-754, no precision is lost, and no production path can produce `-0.0` in the first place (`escapeRate` is `(double)survivors / total` with `survivors == 0`, which is `+0.0`). The emitter comment says so in those terms.
- **NaN and the infinities are now refused as a canonical-payload fault rather than thrown into the host.** JSON has no number for them, so refusal *is* the canonical answer, and all three targets already refused — but through `ArgumentException` out of `Utf8JsonWriter`, which `CertificationRecordSigning.VerifySignature` does not catch (it catches `FormatException` and `CanonicalPayloadException`) and therefore threw into any caller using it directly; `CertificationTrustVerifier` survived it only through a catch-all and reported `payload-unbuildable`. They are refused explicitly as `CanonicalPayloadException` now, the same vehicle the duplicate-proposer-key and unknown-schema-version refusals use, so `VerifySignature` returns false and the trust verifier reports `payload-not-canonical`. Leaving `skipInputValidation: false` on the `WriteRawValue` call is a second, independent guard: the validating overload re-reads the text as a JSON number on every target, accepting `1E+21` and rejecting `NaN` identically on all three.
- **Migration: this changes the bytes of any record carrying a double that is not exactly representable, and of any record carrying negative zero — and no record in this tree carries either.** Verified rather than assumed. Exactly three sites sign a certification record, and all three reach the signer with `escapeRate` at zero or null: `CertificationGate` and `CompositionCertificationGate` sign only the ADMITTED record, which is reachable only past a rejection on `EscapeRate > 0`, and `LoadRefusalRecord` never assigns it. `durationSeconds` cannot carry a value at all — no production code populates `Attempts`; every assignment of an attempt list is in tests. The three signed records committed to the tree (`samples/certified-brick-reuse/Ashlar.Certified.DamageResolver/certification-record.json`, `spikes/portability/generated/certification-record.json`, `spikes/portability/generated/error-summary-extractor.json`) each carry `"escapeRate": 0` and no attempts, so all three keep their exact bytes and their existing signatures. FAIL records from the gate *do* carry an awkward escape rate (1/3 for one survivor in three) — they are never signed, and the trust verifier reports `record-unsigned` before it ever builds a payload. The invariant therefore holds by the gate's control flow, not by any type constraint, which is exactly why it is pinned in the corpus now rather than trusted.
- **The corpora grow; nothing already pinned moves.** G17 of 0, 0.25 and 0.5 is `0`, `0.25` and `0.5` on all three targets, and those are the only double values any corpus held, so all five `canonical-payloads.golden.json` cases, all four composition cases and all three transition cases keep their exact payload strings, byte lengths and SHA-256s — re-measured, not asserted. Four brick cases and two composition cases are **added**, carrying the values that were not exactly representable: `v1-legacy-awkward-double` (0.1 on the lane with no attempts array), `v2-awkward-doubles` (1/3 as `escapeRate`, 0.007 and 1e-7 as `durationSeconds`), `v2-zero-signs` (`-0` and `+0` in both fields, all emitting `0`), `v2-double-extremes` (`double.Epsilon`, 1e23 — where a shortest form and a 17-digit form are different text — and `double.MaxValue`), plus `composition-awkward-double` and `composition-zero-signs`. `CanonicalDoubleRepresentationTests` pins the reasons a corpus entry cannot state: the form for each value in all three double-bearing fields, the round trip back to the identical bit pattern, the zero collapse, the non-finite refusal on both lanes and through the verifier, and independence from the ambient culture's decimal separator.
- **Measured on every target the change can reach, and one it cannot.** All nine brick payloads are byte-identical and SHA-256-identical on net8.0, net10.0 and the shipped `netstandard2.0` asset executed under Mono 6.12 (`scripts/ns20-canonical-bytes-probe.sh`), and on net10.0 published `PublishTrimmed`/`partial`, `PublishTrimmed`/`full`, the same with reflection re-enabled, and `PublishAot`. **The gap, stated rather than implied:** the ns2.0 leg is the one that diverged, and at the time of this change no workflow ran Mono — `scripts/ns20-canonical-bytes-probe.sh` was a repeatable local measurement, not CI coverage. **Closed later in this same cycle** by the `mono-netstandard20-consumer` lane described above, which executes that probe under `mono:latest`. After this change the awkward-double cases are checked in CI by xunit on net8.0/net10.0 and by the new trim/AOT lane on net10.0, all of which already agreed; pinning them on the ns2.0 asset stays a local run until a workflow executes it. The parity claim is measured on Mono 6.12.0.182 specifically, which is what `mono:latest` ships; the same asset can be loaded by a .NET Framework host this tree cannot execute.
- **An unfiltered `ashlar validate` / `ashlar ci verify` fails a discovered test project that executes zero tests** - including an all-skipped, all-Stress or all-DockerOptional project. The failure is an evidence error, so no test count is invented; the same result reaches `POST /validate` and the director's RunValidation option. A caller-supplied filter that selects nothing still passes. A test project made only of `[NotOnCiFact]` / `[OptInFact]` tests needs one fact that runs without the dependency.
- **cert-gate refuses a newly skipped certification test.** The TRX `total` counts skips, so the existing floor let one through; `scripts/cert-gate-skip-guard.sh` pins `total - executed` to `scripts/cert-gate-skipped.baseline`, which fails in both directions. `cert-gate-summary.sh` no longer exits 0 on a missing TRX.
- **A pinned `dotnet test --filter` that selects nothing fails its lane.** `scripts/ci/zero-test-guard.sh` follows 91 invocations; `scripts/ci/verify-zero-test-guard-wiring.py` (required `shell-lint`) refuses one without a guard. security-gate Tier B, application-gate Tier C and compat-gate Tier A had each been passing on zero tests.
- **`Readiness summary` says whether any platform ran** - `verified`, `partial`, `not-verified` or `failed` - instead of printing ALL PLATFORMS PASSED when every lane was skipped, and publishes it as a `Readiness verdict` annotation. `scripts/release/readiness-verdict-for-sha.sh <sha>` reads it and exits 0 only for a VERIFIED read from GitHub; the release runbook requires it before tagging (step 9).
- **The readiness trigger covers the whole build closure of the suites it runs.** The routing gap left open in 0.2.0 (see the 0.2.0 notes) is closed: 41 directories added across #684 and this change, and `ReadinessClosureConventionTests` (cert-gate) fails naming any closure directory either path list misses. Files read through MSBuild property functions are not traced.
- **Required checks run on pinned runner images.** cert-gate, build-core, shell-lint, lychee and every `Readiness summary` lane now run on `ubuntu-24.04`, `macos-26` or `windows-2025-vs2026`, the images their `-latest` labels resolved to on 2026-09-30, so GitHub's move of `ubuntu-latest` to Ubuntu 26.04 from 2026-10-19 (shellcheck 0.11, Python 3.14) cannot change them without a pull request. `scripts/ci/verify-required-runner-pins.py` (required `shell-lint`) refuses a floating label in any job of those five workflows unless a `# runner-pin: allow <reason>` comment sits on the label's line.
- **cert-gate refuses a suppression that switches off public-API tracking or hides a deprecation.** `DiagnosticSuppressionConventionTests` fails any suppression of RS0016, RS0017, RS0026 or RS0027, and a CS0618 or ASHLAREXP001 disable that does not name the symbol it is for with a reason. A project-wide disable of either (`NoWarn`, `WarningsNotAsErrors`, an analyzer-config severity) needs a reviewed entry; eight existing pragmas are grandfathered by exact text.
- **`background-agent rag index` requires `--sensitivity`.** Without it, or with an unknown level, it exits 1 and indexes nothing; it used to store every file as Public. Re-indexing a document at a lower label is refused (files earlier in that run are already indexed): remove it, or `rag clear`, first. **`rag search` without `--max-sensitivity` searches at Public**; it searched at TopSecret and returned the whole corpus. It reports the clearance it applied (a `Clearance:` line, a `clearance` field in JSON) and refuses an unknown level.
- **Library behaviour.** `new CloudSanitizationProxy()` with no content filter blocks every non-air-gapped prompt; it passed every prompt through. `TrustTierOrder.Rank` is `[Obsolete]`: use `RecordRank` for a label and `CallerRank` for a clearance (a consumer building with `TreatWarningsAsErrors` breaks). `VectorDataRagService.IndexAsync` stores an omitted tier as unlabelled rather than `"Public"`, `ChunkRecord.TrustTier` defaults to `""`, and `DataSensitivityMarker` reports unmarked data as the most restrictive level.

### Fixed

- **The caller-side half of the LiteDB lost update is closed by removing the shape from three ports, not by asking five callers to remember a precondition.** #602 made every read-modify-write INSIDE a store one transaction and said plainly what it could not reach: a caller that reads through one store method, decides, and writes through another, with the database opened and closed in between. Nine such sites were named. Eight are now closed and one is documented open. **`IMeshTaskRegistry.UpdateAsync(MeshTaskState)` and `IFleetNodeRegistry.RegisterOrUpdateAsync(MeshFleetNodeState)` are gone.** In their place, `UpdateAsync(string taskId, Func<MeshTaskState, MeshTaskState?> transform)` and `RegisterOrMergeAsync(string peerId, Func<MeshFleetNodeState?, MeshFleetNodeState> merge)`: the store reads the document inside its own write transaction, hands it to the caller's function, and writes what comes back, so every precondition is evaluated against the row that is about to be overwritten. Returning `null` from a task transform declines, which surfaces as `MeshTaskUpdateOutcome.PreconditionFailed` and writes nothing. There is no unconditional overload left, so the compiler finds any attempt to write the old SIGNATURE — which gives the port shape an independent structural check. Correction: native readiness also builds and runs the commercial test projects through `ci verify`/`validate`; see `docs/CommercialCiCoverage.md`. The signature is not the shape, though: `UpdateAsync(task.TaskId, _ => task)` expresses the removed whole-document write through the new port, compiles, and restores the whole measured loss, and the repository's own arrange shim in `Ashlar.Commercial.Tests.Fleet/RegistryArrangeExtensions.cs` is that exact expression. `No_product_call_hands_a_transforming_port_a_discarding_lambda` is what closes it, by requiring the lambda to read its argument; `The_discarding_transform_scan_still_tells_the_two_shapes_apart` drives that classifier. Verified by mutation: adding `_tasks.UpdateAsync(task.TaskId, _ => task, ct)` to product code turns the first fact red. **Landed with `[skip-prod-style]`.** The testing-strategy gate fires on any change under `src/Ashlar.Infrastructure/Pipelines/`, and the only file this change touches there is `PipelineOrchestrator.cs` — 44 added lines, **all of them comments**, recording why its resume path is the one caller-side race left open and what closing it would cost (a `Version` on `PipelineRunDocument`, an `expectedVersion` threaded through seven saves, an on-disk migration). No production wiring changed, so there is no wiring for a ProdStyle test to exercise.
- **Why a transform and not an `expectedLeaseToken` parameter, measured rather than argued.** Three shapes of the same operation, in the Linux devtest container (net10.0, LiteDB 5.0.21, `Connection=Shared`), 8 threads x 50 read-modify-writes to ONE document, counting the surviving counter. Measured on a standalone probe during this change's scoping pass. Today's shape: 400 attempted, **400 reported successful, 87 survived**, zero exceptions — every caller was told it succeeded. Expected-version compare-and-swap inside the write transaction: 86 applied, 314 refused, 0 lost — correct, but it turns 78% of operations into refusals and needs a retry loop at four of the five call sites. Transform applied inside the store's transaction: **400 applied, 400 survived, 0 refusals, no retry loop.** The transform also subsumes CAS, which is the decisive point: a lease token alone is NOT a sufficient precondition here, because three of the eight mesh write sites operate on a task whose `LeaseToken` is null on both sides of the race. Two concurrent placements of one pending task both satisfy "expect null", both mint a GUID, and the second silently overwrites the first — so a lease-token CAS would have left the double-placement bug standing while looking like it had closed it. `MeshTaskPlacementService.PlacementSnapshotStillStands` states the precondition that actually distinguishes them: lease token, status, attempt count and assigned peer together, which is a revision in everything but name and needs no new field and no migration.
- **Five call sites, each now branching on what the store did instead of reporting what it hoped.** All eight product calls previously discarded `UpdateAsync`'s `bool` and returned their own in-memory value as persisted. `MeshTaskExecutionService.ExtendLeaseAsync` and `MigrateForCheckpointAsync` re-check the lease token (and, for migrate, the Assigned/Running guard) inside the transform and return `lease.invalid_token` / `migrate.invalid_status` when it fails. `MeshLeaseSweepBackgroundService` re-checks that the lease is STILL expired against a clock read inside the transaction rather than against one captured before a whole-collection `ListAsync` — its snapshot of the last element was as old as the entire preceding round. `MeshTaskPlacementService` guards all four of its writes, returns `schedule.conflict` when it loses the placement race, and no longer re-reads after the reclaim because the store hands back what it holds. `CommercialFleetEndpoints.PatchMeshTaskStatusAsync` is now a thin mapper over a new `MeshTaskExecutionService.ApplyStatusAsync`, which also makes the derivation reachable from a test without the HTTP host (`Ashlar.Commercial.Tests.Fleet.Host` is outside the solutions and runs through native readiness validation).
- **Two behaviour changes on `PATCH /api/mesh/tasks/{id}/status`, both deliberate, both security-relevant.** The lease comparison used to be gated on `body.Status is Running or Assigned`, so for **Succeeded, Failed and Pending there was no comparison at all** — and those are exactly the three arms that null `LeaseToken`, `LeaseOwnerPeerId` and `LeaseExpiresUtc`. A worker whose lease had been swept or re-placed could report Succeeded, clear the NEW owner's lease and overwrite its result. The comparison now applies to every status, and **offering a lease token that is not the stored one is refused even when the stored task is unleased** — measured need: without that second half, a migrate that cleared the lease first was then overwritten by the same stale worker reporting Succeeded, in 24 of 24 rounds. Both refusals are `409` with `lease.token_mismatch_or_missing`. **Correction to this entry's first revision, which said an operator supplies no token and that path is unchanged:** the code it described refused a no-token caller on ANY leased task, for every status, so `Succeeded`, `Failed` and `Pending` went from 200 to 409 and an operator lost its only lever over a task whose worker died holding a live lease — `MeshCheckpointOptions.SweepEnabled` is `false` by default, `LeaseSeconds` is 1800, there is no cancel or abandon route, and `/retry` re-places rather than fails. No measured race needed it: a worker always sends its token and is refused by the comparison above. The no-token gate is now the one the endpoint shipped with — refused for Running and Assigned on a leased task, accepted for the three arms that clear the lease — and `MeshStatusAndReclaimTests` covers all five statuses in both directions, where previously **nothing anywhere covered any `ApplyStatusAsync` case at all**.
- **`RegisterFleetNodeAsync` could revive a revoked peer, and that is the containment action of this control plane.** It read the node, took `Admitted` from that snapshot, and wrote the whole document back through an unconditional upsert. A `POST /fleet/nodes/{peerId}/revoke` committing in the window was written straight back as `true`, and placement selects on exactly `Admitted && !Drained`, so the peer an operator had just revoked went back into the eligible set. A node reconnects on a timer; an operator revokes once. #602 fixed the `Drained` half of the same write by making `MeshFleetNodeRequest.Drained` a `bool?` — but the fallback still happened in the endpoint, one level too high. The whole merge now runs inside `LiteDbFleetNodeRegistry`'s transaction. Unchanged on purpose: an omitted `labels` or `advertisedBrickIds` still REPLACES rather than merges — that is not a race and a concurrency change is the wrong place to decide it.
- **`SelfImprovementLoop`'s check-then-act guarded a source edit, a solution-wide regression run and a promotion — so two cycles did all three, twice, to the same file.** `IsProcessedAsync` at the top, `MarkProcessedAsync` at each of eight exits, and `BackgroundAgentRegistry.TrackedExecuteAgentAsync` saying in its own remarks that the scheduler may start a cycle while the previous one runs. `ashlar improve` starts a second loop in a second PROCESS on the same state directory, which no in-process lock reaches. `IPatternProcessedStore.MarkProcessedAsync` is replaced by `Task<bool> TryClaimAsync`, the claim moves in FRONT of the work, and the eight marks collapse into one. Named behaviour change: a pattern whose iteration throws part way now stays claimed rather than being retried forever. `IsProcessedAsync` remains, for reporting only.
- **The unique index that makes that claim atomic is a MIGRATION, not a flag, and shipping the flag alone would have been inert in production.** Measured: LiteDB 5.0.21's `EnsureIndex` is a **no-op when an index of that name already exists, whatever the unique flag** — it returns `false` and changes nothing, and a duplicate insert then succeeds. Every deployed store already carries a non-unique `PatternId` index, because the shipped write path declared one on its first write. A one-line `unique: true` is therefore green on any test that starts from a fresh temp file and does nothing at all on disk: `docs/HowGatesGoQuiet.md` sections 4 and 5. The working sequence, inside one `LiteDbAtomic.Mutate` behind the existing `_indexesReady` gate, is drop the index, collapse duplicates keeping the EARLIEST `ProcessedAt` per key, then declare it unique. Skipping the de-duplication is strictly worse than doing nothing: the drop succeeds, the declaration throws, and the collection is left with **no index at all**. `EnsureIndex` participates in the transaction, so a failed migration leaves the database exactly as it was. Also measured and guarded: under a unique index an empty `PatternId` indexes as the SAME key as null, so a blank id is now refused with `ArgumentException` before it reaches the collection.
- **Every fix here was shown to fail with itself reverted, counting survivors from a real race, never asserting on an exception — because none of these races throws on any platform.** New facts and their reverted-state counts, all in the Linux devtest container. `MeshTaskWriteRaceTests.Two_placements_of_one_task_hand_out_one_lease`: 0 ghost leases with the fix, **11 of 12 rounds** with it reverted (a caller told `Ok` while holding a token the store does not). `A_finished_task_is_not_reopened_by_a_lease_extension`: 0 / **16 of 24 rounds**, the extension putting a completed task back to Assigned with its result summary replaced by the snapshot's null and the cleared lease restored. `A_migrate_cannot_requeue_a_task_that_finished`: 0 / **24 of 24 rounds** with both writers accepted. `The_sweep_leaves_a_renewed_lease_alone`: 0 / **59 of 120 tasks** told both that their lease was renewed and that their token was invalid. `FleetNodeRegistrationRaceTests`: 0 / **20 of 20 rounds** ending `Admitted=true` after a revoke that reported success. `LiteDbPatternProcessedStoreClaimTests`: all four facts pass; with the unique index reverted to the shipped non-unique one all four fail, and with the flag shipped WITHOUT the migration exactly the one fact written for that case fails. Each suite also carries a positive control, because a store that declined every write would satisfy a set of refusal counts on its own.
- **`LiteDbAtomicWriteConventionTests` was extended rather than relaxed, and it gained the two facts nothing else can carry.** Its `Allowed` inventory goes from seven pairs to nine: `LiteDbFleetNodeRegistry::RegisterOrMergeAsync` (registration was an unconditional upsert with no read, so it had no row here while doing a textbook lost update one layer up) and `LiteDbPatternProcessedStore::EnsureIndexes` (the migration reads the collection, deletes duplicates and declares the index, and all three must be one transaction). `Every_port_that_lost_its_unconditional_write_keeps_the_shape_that_replaced_it` freezes the three port signatures, forbidding the removed spelling and requiring the replacement — the forbidden half stops the old overload being added back beside the new one, which is exactly how "one store fixed, the rest not" happened three times in these stores; the required half stops the file being emptied. `The_port_shape_scan_still_tells_the_two_shapes_apart` drives that scan's own matcher, including the case that makes it usable: naming the removed member in a doc comment is how all three ports explain themselves, and a scan that could not tell that from a declaration would get the explanation deleted. Verified by mutation: adding `Task<bool> UpdateAsync(MeshTaskState task, ...)` back to the port turns the first fact red; reducing the comment stripper to `=> text;` turns both red.
- **One site is left open, and it is documented in code rather than dropped quietly.** `PipelineOrchestrator`'s resume path reads a prior run and then writes the whole rebuilt run seven times as its loop advances, with real executor work and `await`s in between, so there is nothing to put inside a transform. Closing it needs a monotonic version on `PipelineRunDocument`, an `expectedVersion` on `IPipelineRunStore.SaveAsync`, the version threaded through all seven saves, and a migration for every document on disk — a change with its own design and its own tests. The reasoning, the reachability (LiteDB-backed only under `ASHLAR_PIPELINE_STORE_PROVIDER=LiteDb`, CLI-only, so two `ashlar pipeline run` processes on one store path are the whole hazard) and the reason the two shapes used here do not fit are all in the remarks on `TryHydrateFromPriorRunAsync` and in `LiteDbAtomicWriteConventionTests`. Two further corrections to that file's prose: `MeshPendingTaskRebalancerBackgroundService` was on the list of nine and contains **no write of any kind** — it passes a task id to `TryScheduleAsync`, which re-reads and re-decides, so its stale snapshot costs a wasted call and nothing else; and `TryPlaceAsync` still re-places a `Failed` task, which is a semantics question on a single fresh read with no concurrency at all and is left exactly as it was.
- **Original race mutations were measured on Linux; native readiness also executes the mesh suites.** The container is Linux; CI runs ubuntu, windows and macOS, and `docs/HowGatesGoQuiet.md` section 8 is explicit that LiteDB behaves differently across them. The original change built the solution and ran both fleet projects by hand in the Linux container. Correction: native readiness also builds and executes all three commercial suites through `ci verify`/`validate`, observed on Linux, macOS and Windows at master a0a3861. `build-core` alone and the manual composition gate do not describe that indirect coverage. The original mutation measurements remain Linux-only; see `docs/CommercialCiCoverage.md` for the observed cross-platform execution.
- **The transaction convention froze the SPELLING of `LiteDbAtomic.Mutate` inside a member, not the transaction boundary — which is the shape #602's own review caught one layer up.** `Every_inventoried_read_modify_write_opens_a_transaction` asked only whether the member's text contained the call, so hoisting the read and the transform ABOVE it and leaving only the write inside kept every convention fact green while restoring the caller-side lost update. Measured both ways in the container: with that mutation applied to `LiteDbMeshTaskRegistry.UpdateAsync`, the spelling-only fact was **11 of 11 green**, and the boundary version is red. It now requires every read and every write on a collection local to fall inside the argument list of one of the member's `Mutate` calls, and `The_transaction_boundary_scan_still_tells_inside_from_outside` drives the classifier on five fragments — the compliant shape, the hoisted read, a decoy empty transaction followed by an unguarded pair, a parenthesis inside a string literal (the real `UpdateAsync` carries one), and the helper's name inside a comment.
- **A placement that lost the reclaim race LAUNDERED the loss into a fresh premise, and site 3 was reported as fully fixed.** On `PreconditionFailed` from the reclaim transform, `TryPlaceAsync` adopted the winner's document as its new `placementSnapshot` — after which `PlacementSnapshotStillStands` passes by construction, `Shape()` forces `Status = Pending` from any status, and the `Succeeded` guard at the top of the method is never re-applied. Measured through a decorator that commits the completion in exactly that window: `placementOk=True`, the stored row left `Assigned` at attempt 2 with the completion's `ResultSummary` dangling on it, and a fresh lease handed out over a finished task. The second reachable refusal is worse and needs no completion at all — an extension changes only `LeaseExpiresUtc`, which the four-field precondition does not compare, so a renewed LIVE lease also refused the reclaim and was also re-placed. A refused reclaim now returns `schedule.conflict`, and the hole pre-dates this change on `master`.
- **`schedule.conflict` was mapped to `400 Bad Request`.** Only `schedule.idempotency_conflict` was special-cased for 409, so the loser of a placement write race — a retryable, perfectly well-formed request — was told it was malformed. Both schedule endpoints now go through one `ToPlacementResult` helper with one list of retryable codes, so the two cannot drift apart again, and `FleetHostScheduleConflictTests` asserts 409 for the loser and 200 for an uncontended schedule through the real HTTP pipeline.
- **`LiteDbAtomic`'s nesting guard could not see the nesting shape this deployment actually exposes, and its rollback comment was measurably false.** (1) `db.BeginTrans()` returning false only detects nesting on the SAME `ILiteDatabase`. Two stores over one FILE are two `SharedEngine`s whose .NET named mutex is thread-reentrant: measured in the container, the inner `BeginTrans` returned **true**, both `Commit`s returned **true**, and one of the two writes was simply not on disk — so checking `Commit`'s return value would not have caught it either. Both fleet registries are constructed with the same path and `MeshTaskPlacementService` holds both, and `IMeshTaskRegistry`'s own remarks told transform authors the case was covered by the semaphore or by the nesting check; neither clause held. A thread-static depth count now refuses it. (2) A body returning an un-walked sequence leaves a cursor open, so `Commit` throws `"Current transaction contains open cursors"` — and measured, `Rollback` then returns normally while the file's named mutex stays held past `Dispose`, so a fresh open on another thread never returns. A hung database file, not a lost update. It is refused at the door, a `Commit` that fails anyway is re-thrown as something that says the file may be unopenable, and `Discard`'s "the transaction is discarded either way when the database is disposed, so there is nothing to recover" is corrected with the measurement. `LiteDbAtomicRefusalTests` carries all of it with the sequential-`Mutate` and materialised-collection controls beside the refusals, and both copies of the helper are pinned by `Both_copies_of_the_helper_still_open_a_transaction`.
- **The pattern-claim migration de-duplicated with `StringComparer.Ordinal` while the index it then declared compares under LiteDB's collation, so deploying onto real data threw on every claim.** Measured on this file: the collation is LCID 127 with `CompareOptions.IgnoreCase`, so a database carrying the rows `AbC123` and `abc123` survived the de-duplication intact, `EnsureIndex(unique)` raised duplicate-key error 110 inside the transaction, and because the ready flag is only set after the transaction returns, `TryClaimAsync` threw on attempts one, two and three — with no catch at `SelfImprovementLoop`'s call site, so the improvement cycle died rather than getting a refusal. The de-duplication now compares through `ILiteDatabase.Collation` over the RAW index keys, which also stops it deleting a legacy row whose `PatternId` field is ABSENT: that indexes as `BsonValue.Null`, which the collation orders strictly before `""` (measured `Compare(Null, "") == -1`), so it was never a duplicate of anything and the old code's mapped-property comparison silently removed it. Reachability is not theoretical — `PatternDetector` mints lower-case GUIDs, but `MeshKnowledgeImportService` stores a peer's `PatternId` verbatim.
- **The claim key is case-insensitive, and that is now written down and pinned rather than discovered.** Two ids differing only in case are ONE claim, because the unique index compares through the database collation. That is not a narrowing: the shape it replaced answered `IsProcessedAsync` with `Query.EQ` over the same field and the same index, and measured on a store built that way, `IsProcessedAsync("pattern-a")` already returned true for a stored `Pattern-A`. Making the key exact would mean changing the collation of a shared database file, which is a far wider change than a concurrency fix. `Two_ids_that_differ_only_in_case_are_one_claim` states it, and the blank-id refusal's stated reason — that an empty id and a null id are the same index key — is corrected too: measured, they are different keys and a unique index accepts both. The refusal is still right, for the narrower reason that every blank id trims to one key.
- **`The_sweep_leaves_a_renewed_lease_alone` had no working positive control.** `reclaimed + renewed == SweepKeys` is arithmetically always true — both counters are incremented in an if/else exactly once per element of a list seeded with exactly `SweepKeys` entries — so the fact was a contradiction list with no control, and both degenerate ends produced an empty list and a green run: `SweepEnabled = false`, which is the SHIPPED DEFAULT, and an `ExtendLeaseAsync` that refuses everything. It now runs two deterministic uncontended phases first — an expired lease the sweep must actually reclaim, handshaked on the service's own log line rather than a sleep, and a live lease an extension must actually be granted on with its token intact — and both were shown red under exactly those two mutations.
- **The stale claims in the two `LiteDbAtomic` copies' own remarks are corrected.** The fleet copy still said `CommercialFleetEndpoints.RegisterFleetNodeAsync` writes the whole node document back through `RegisterOrUpdateAsync` and that a revoke landing in the window is "still reverted" — that method no longer exists and the merge has moved inside the registry's transaction.

- **The zero-magnitude guard watched one end of the accumulator, and the phantom hit came straight back through the other.** `normA += a[i] * a[i]` rounds the PRODUCT to binary32 before widening, so it saturates to `+∞` once components pass about 1.84e19 (√`float.MaxValue`) and is `NaN` if any component is — and both pass a test written `norm != 0`. Measured on net10.0/Linux/x64 with a two-document corpus and only the zero guard in place: a query of `1e20f` gave `normA = +∞` against a finite dot, so `dot / ∞` was **exactly 0.0**, and `InMemoryVectorStore`, `SqliteVectorStore` and `InProcessChunkCollection` each returned every document at score 0 at the common minScore of 0.0 — the phantom hit the zero guard exists to remove, rebuilt from the other direction. A `NaN` query failed more quietly and in the opposite direction: the two `Ashlar.BackgroundAgents` stores returned **zero hits and threw nothing**, because `NaN >= minScore` is false, so the score filter ate the whole corpus and the caller got precisely the indistinguishable-from-an-empty-corpus answer the refusal was written to prevent. The sharpest case was a `NaN` ROW in `InProcessChunkCollection`, whose skip is written `score < threshold`: it was returned as a hit at ScoreThreshold 0.0, 0.5 **and** 0.99 — an unrankable row that defeats every filter a caller can set. Both copies of the magnitude verdict now read `norm != 0 && double.IsFinite(norm)`, as one shared expression per assembly so the hoisted query check and the per-candidate row check cannot disagree. No guard is added on `dot` or on the quotient: finite norms force a finite dot, so such a guard would be a branch no input can reach and therefore no test could pin — and that reasoning is measured rather than asserted, by a sweep over the binary32 extremes of both vectors that fails if any admitted pair scores `NaN`, with a non-vacuity assertion beside it. `1e19f` (which squares to 1e38, still inside binary32) is the positive control in every store, so none of this can be satisfied by rejecting large vectors. **Reachability**, since both bundled generators L2-normalize: a host-supplied `IEmbeddingGenerator` (the registration is `TryAddSingleton`, i.e. the documented override point), a direct call to the public store surface, or a `rag_vectors.embedding` blob whose bytes are not a valid float array — `BlobToFloatArray` reinterprets raw bytes with no validation, and `0xFFFFFFFF` decodes to `NaN`. The refusal message now names which of the three magnitude states tripped, because a zero norm is a query the user can retype and a `NaN` one is a malformed embedding that retyping will not fix.
- **`UnstableHashKeyConventionTests` pruned directories whose NAME contained "Test", not test PROJECTS, so 59 production files were invisible to the gate on the day it shipped.** Six directories of shipped code answer to that description: `src/Ashlar.Infrastructure/Testing` (24 files, compiled into `Ashlar.Infrastructure.dll` — its csproj removes only `Execution/Templates/**`), `src/Ashlar.Infrastructure/ParallelTesting`, `src/Ashlar.Core.Application/Testing`, `src/Ashlar.Core.Application/ParallelTesting`, `src/Ashlar.BackgroundAgents/Testing`, and `src/Ashlar.Agents.TestKit`, which declares `<IsTestProject>false</IsTestProject>` in as many words because it is a shipped library of fakes. All six match `name.Contains("Test", OrdinalIgnoreCase)` and none is a test project, so the gate's headline claim — *every* production `.GetHashCode()` is listed here — was false, and the seventh call site could land in any of them with all three facts green. Measured end to end for one of them: an offender file in `src/Ashlar.Infrastructure/Testing` fails the gate now and, with the old prune restored and nothing else changed, passes it; the same file in `src/Ashlar.Orchestration` — a directory neither prune rule matches — fails and is named, which is the control that the gate was working at all. Pruning is now decided from the project file, on two signals because neither covers the repository alone: `<IsTestProject>true</IsTestProject>` is the explicit marker, but `Ashlar.Tests.Orchestration`, `Ashlar.Tests.Transport` and `Ashlar.Analyzers.Tests` never set it and a `Microsoft.NET.Test.Sdk` reference is what actually makes a project emit a test binary. Accepting either leaves `Ashlar.Agents.TestKit` — which references xunit as a plain library and declares neither — on the production side, where it belongs. A **fourth fact** asserts the walk's reach directly, because the other three all reason about the files the walk handed them and none can notice a tree it never entered; it names both halves, so a "fix" that simply stopped pruning anything fails it too. The inventory itself is unchanged: none of the newly covered files hashes today, which is exactly why the gap was invisible.
- **`docs/EmbeddingVersionStamp.md` proposed work that does not exist, and a mutation that could not fail.** Section 4 called for adding `GetService` forwarding to `SanitizingEmbeddingGenerator` and `AuditingEmbeddingGenerator`, and section 10 made "delete the `GetService` forwarding from either decorator" the mutation the design's positive-control test had to survive. `DelegatingEmbeddingGenerator<,>.GetService` in Microsoft.Extensions.AI 10.9.0 already returns `this` on a type match and otherwise forwards to the inner generator, and neither Ashlar decorator overrides it, so both inherit that behaviour and there is nothing to add or delete. Measured in the devtest container on net8.0 by composing the exact chain from `RegisterVectorDataRag`: `GetService(typeof(TokenHashEmbeddingGenerator))` on the outermost decorator returned the innermost generator through two inherited forwards, and reflection reports `GetService` on both decorators as declared on the MEAI base type. An implementer following the old text would have added two no-op overrides and then written a test that is **green in both states** — the shape `docs/HowGatesGoQuiet.md` exists to name, reached through a design document rather than through code. The premise the section stated ("neither overriding `GetService`") was true; the conclusion drawn from it was not. Both sections are corrected, the real remaining work is named (`TokenHashEmbeddingGenerator.GetService` is the only object in the chain that can answer an identity type, and today it answers `null`), and section 10 gains the rule that produced the error: check that the code a proposed mutation deletes exists before writing the row.
- **A RAG query nobody could rank came back holding the whole corpus, in all three vector stores.** Cosine similarity collapsed three different states into the single value `0.0` — *incomparable* (the lengths differ), *undefined* (a vector has zero magnitude, so there is no angle between them), and *genuinely orthogonal* (a real, correct score of zero) — and every store then filtered on `score >= minScore`. At the common minScore of `0.0`, which is the CLI's `--min-score` default and what `RAGTool` gets from a model-supplied `0`, all three read as a match. Measured before the fix, three indexed documents and the query `"!!!"`: three hits at `0.0000` in `InMemoryVectorStore`, in `SqliteVectorStore`, and in `InProcessChunkCollection`. No malformed input is needed to reach it — both local generators return an all-zero vector for text they find no tokens in, so `""`, `"   "`, `"!!!"` and `"..."` all qualify, and a single empty `.log` in a knowledge-source directory becomes a document that matches every query. `VectorMath.TryCosineSimilarity` now reports "there is no score" out of band instead of returning one, and the two directions are handled differently on purpose: an unrankable **query** is REFUSED (an empty list would be indistinguishable from an empty corpus, which is the failure shape `docs/HowGatesGoQuiet.md` exists to name), while an unrankable **document** is SKIPPED (one bad row must not take a good query down with it). A genuinely orthogonal document still scores `0.0` and is still returned — which is why the fix cannot be a filter on the score, and why every new test carries that case beside it as a control.
- **The zero-magnitude cliff is not at the subnormal boundary, and an epsilon guard would have missed it entirely.** `normA += a[i] * a[i]` multiplies two `float`s, so the PRODUCT is rounded to binary32 before it is widened into the `double` accumulator, and it flushes to zero once every component drops below about 2^-75 (2.6e-23) — roughly twenty-two orders of magnitude above where subnormals begin. Measured on net10.0, Release, Linux/x64: `1e-23f` is an ordinary binary32 value whose square is `1e-46` when the operands are widened first and exactly `0` when they are not, so a `1e-23f` query scored `0` against a unit vector and was admitted at minScore 0.0, while a `1e-20f` query scored `0.125` correctly. The guard therefore tests the accumulated norm the scorer itself computes, not the input components. `VectorMathTests` pins the `1e-23f` case explicitly with the `1e-20f` case beside it, because a test written only against an exactly-zero vector passes against a guard that inspects the inputs.
- **`InProcessChunkCollection` scored mismatched vectors on their shared prefix, which is worse than the defect #582 removed elsewhere.** Its cosine similarity began `var len = Math.Min(a.Length, b.Length)`, so a record of a different dimension produced a confident nonzero score from an incomparable pair — measured, a dim-16 record answered a dim-64 query at `0.8165`, outranking real results rather than appearing beneath them. #582 removed the score-`0.0` version of this from the two `Ashlar.BackgroundAgents` stores; this is the store the shipped CLI and MCP hosts actually search, and it still had it. Its `na <= double.Epsilon` guard was also an exact-zero test wearing an epsilon's clothes (`double.Epsilon` is 4.9e-324) and is now written as one.
- **`SqliteVectorStore.DisposeAsync` disposed nothing, and the one value it did set was the only one that could break the instance.** It took the lock, set `_initialized = true`, and released the lock. Two consequences followed. Disposal was unobservable — measured, `SearchAsync` on a store after `await using` had ended returned 1 hit and threw nothing — which is why a no-op went unnoticed for so long. And `_initialized` is the memo for schema creation, so setting it on the way out claimed `CREATE TABLE` had run when it had not: measured, construct → `DisposeAsync` → `IndexAsync` died with `SQLite Error 1: 'no such table: rag_vectors'`, blaming the schema for a use-after-dispose, while the same call on a store that had not been disposed succeeded. The resource actually retained was not a connection field — this class holds none, every method opens and disposes its own — but the Microsoft.Data.Sqlite POOL entry for the connection string and, through it, an OS handle on the `.db` file: measured by walking `/proc/self/fd`, 3 descriptors on the database after disposal and 0 after `ClearPool`. On Windows that handle also blocks deleting or moving the file. Disposal now releases the pool for its own connection string (never `ClearAllPools`, which would reach into every other store in the process), disposes the semaphore, sets the schema memo to `false`, and is idempotent; public methods raise `ObjectDisposedException`. **For callers:** a store that was being used after disposal now throws where it previously answered.
- **`RAGTool` reported a phantom retrieval in exactly the shape of a successful one.** The query text arrives in the model's own JSON arguments and was never validated, and a model-supplied `minScore: 0` overrides the safe default of `0.7`, so an empty or punctuation-only query returned the first `maxResults` documents of the corpus into the agent's context as retrieved evidence — logged as `RAG search: query='', results=5`. `InvokeAsync` also had no `try`/`catch`, so the stores' new refusal would have escaped into the agent loop. It now reports the refusal as a tool result naming the reason, with a payload that says *refused* rather than an empty list: an empty list reads to a model as "the knowledge base has nothing on this", which is a different and unearned claim. An unrelated failure still propagates, and a test pins that, because widening the catch would hide every real error behind the same reassuring shape.
- **A 32-bit semantic-cache key could return another input's `BrickOutput`.** `BehaviorExecutor` and `ClusterExecutor` carried byte-identical private `ComputeCacheKey` methods ending in a bare `string.GetHashCode()`. `ISemanticCache` is keyed by string and its only implementation is an unbounded `Dictionary` that never evicts, so two different inputs to the same brick collide at roughly 65k distinct inputs by the birthday bound — and a collision does not miss, it returns the other input's output as a hit. That is a wrong answer inside a single process, with no second process required. The same expression was also insertion-order sensitive, because `BrickInput.ToDictionary()` hands back the live insertion-ordered dictionary: measured inside one launch, `{path, mode}` hashed 1350354404 while `{mode, path}` hashed 453566733. Both executors now derive the key through one shared `SemanticCacheKey` helper — an ordinal-sorted projection hashed by `CacheKeyGenerator`'s SHA-256, which also removes the per-process randomization (measured: five distinct values over five launches). `CacheKeyGenerator` gained a synchronous `ComputeHash` so the executors' hot path no longer takes a thread-pool hop through `Task.Run`.
- **A Roslyn test whose reference set depended on which assemblies the test host happened to load.** Both analyzer harnesses in `Ashlar.Analyzers.Tests` built their `MetadataReference` set by enumerating the running load context. Nothing declared that set, and it decided whether the samples compiled: `Microsoft.NET.Test.Sdk` 18.9.0 stops flowing `Newtonsoft.Json` into the test host, the `System.ComponentModel` facade carrying the `System.IServiceProvider` type-forward stops being loaded with it, and seven analyzer tests went red on CS1069 with no change to any test, analyzer or product file. The repository already refuses this exact construction in code it certifies — `tests/adversarial-corpus/fixtures/b2-appdomain-assemblies` expects `refuse`, noting it “enumerated the certifier’s own loaded assemblies” — so it should not have been load-bearing in the harness that tests the analyzers. `AnalyzerReferenceSet` now composes two sets that both exist on disk before any test runs: the shared framework the host was LAUNCHED with (`TRUSTED_PLATFORM_ASSEMBLIES`, narrowed to the framework directory) plus this project’s own build output and the caller’s explicit anchors. Everything the host could have loaded came from one of those two directories, so the new set is a superset of the old; what it drops is the dependence on load order. `Ashlar.Analyzers.Tests`: **56/56 → 60/60 on 18.5.1/3.1.5, and 7 failed → 60/60 on 18.9.0/4.0.0**. Mutate and measure: reverting this fix with the new pins in place reproduces all seven.
- **The reference set is now pinned by four facts rather than by luck.** A positive control compiles a sample naming `System.IServiceProvider` and `BigInteger` — types in framework assemblies a test host has no reason to load, and both dropped by 18.9.0 — so a future regression reddens directly instead of through seven unrelated-looking analyzer failures; a second names the assemblies and the floor size; and two convention facts run in both directions per `docs/HowGatesGoQuiet.md` section 7, failing on any NEW hand-rolled reference set in the project and on the shared helper itself reverting to the ambient scheme. The scan asserts it found sources before reporting clean. It caught its own author immediately: the first draft of the helper quoted the forbidden call verbatim in a doc comment and the convention went red.
- **The macOS host kill on `FileSystemEventSourceTests.SubscribeAsync_FileCreated_EmitsEvent` is a hang, not a crash, it reproduced twice, and it is NOT fixed here.** Both sightings carry the Blame collector’s 2-minute inactivity line, which an unhandled exception on a watcher callback thread cannot produce at all — that line means Blame killed the host for inactivity. **Its position is not the evidence and an earlier draft of this entry was wrong to say so:** the inactivity and crash lines come from streams GitHub interleaves, and in job 103182128289 the crash line is stamped 07:38:14.7839330Z against the inactivity line’s 07:38:15.1106820Z — crash printed first, in a run that was unambiguously a hang. Read the line’s presence, plus the `Sequence_*.xml`, not the order. Of the three mechanisms #601 considered, the disposal race is closed in the source and was never reachable from this test, and `CompositeEventSource` is not in its call graph; the one consistent with the logs is FSEvents/kqueue non-delivery, whose most likely trigger (#601’s replacement of a fixed `Task.Delay` with a polled re-touch loop) is gone while a permanently blind watcher is not — the source subscribes `FileSystemWatcher.Error`, but this test passes `logger: null`. What changed here is the amplifier, above: the next occurrence is a named failing test rather than a lost run. What would settle it is a macOS-only lane running the class ~200 times with the blame window set BELOW the test’s own deadline, at `c1c5bed7` and again with the pre-#601 test body — not done, because every measurement available here is Linux-in-container and “measured on one OS” means “not yet measured”. Waiting for green runs cannot answer it either: against the observed 2/86 macOS rate, three consecutive passes have probability 0.93 whether or not anything was fixed. The test now also disposes the source it creates, so the fixture’s directory delete no longer fires events at a live watcher.
- **`docs/HowGatesGoQuiet.md` gains section 11: the failure is in attempt 1, and every default view shows attempt 2.** A re-run adds an attempt rather than replacing the run, and the GitHub endpoints a sweep reaches for return only the latest — so a red job someone re-ran is invisible and the run itself reports `conclusion: success`. That is how the refutation above came to be written against a passing re-run. **The section does not explain the second sighting, and an earlier draft claimed it did:** run 34374416444 is `run_attempt: 1`, `conclusion: failure`, and its failing macOS job is listed by `gh run view` and `/runs/<id>/jobs` like any other, so enumerating attempts would not have found it. Two blind spots were in play; why a sweep over “the last 60 gate runs” missed a plainly failed run is still unexplained, and the section now says so rather than letting the attempts remedy read as complete.
- **The analyzer reference-set convention now scans the whole project and every Roslyn reference factory, and pins its own scan.** `No_other_file_in_this_project_builds_its_own_reference_set` used `SearchOption.TopDirectoryOnly` and two literal needles, so a copy of the forbidden ambient set one folder down passed, and so did the same hand-rolled set built through `AssemblyMetadata` rather than `MetadataReference` — both reproduced in the devtest container against the shipped version, both green. The walk is recursive (minus `bin`/`obj`, which are output) and the needle list covers all six `CreateFrom*` factories. A new fact, `The_scan_finds_the_one_file_that_is_allowed_to_build_a_reference_set`, is the positive control the convention lacked: with the two exemptions lifted the scan must match `AnalyzerReferenceSet.cs` and nothing else, and the raw walk must reach a subdirectory — so a needle that stops matching, or a walk that stops descending, fails here instead of leaving the convention passing because it can no longer recognise what it forbids.
- **`Ashlar.Analyzers.Tests` runs in no gate, and that is now said where it matters rather than only in the registry.** `ci/test-ownership.tsv` has recorded the project as UNOWNED since 2026-08-28; what was not recorded is the measured consequence — the Test.Sdk 18.9.0 CS1069 regression that reddened all seven `SelfRecursiveRegistrationAnalyzerTests` was invisible to every required and advisory check on every pull request, and so are the guards added for it. The registry note and the test's own summary now say so. No workflow is added here: a lane this repository cannot execute or observe from the change that writes it is section 1 of `docs/HowGatesGoQuiet.md`, not a fix. **Correction, 2026-09-13:** the premise of this entry is false. Native readiness discovers and runs `Ashlar.Analyzers.Tests` through `ci verify` -> `validate`; readiness run 34687917934 — the #605 run that landed these very guards — executed the project and all seven `SelfRecursiveRegistrationAnalyzerTests`, as does run 34737292726 on current master. Test.Sdk 18.9.0 never sat on master before #605 landed it together with the fix, so no master check could have observed the regression it describes. `ci/test-ownership.tsv` rows 47-49 are corrected accordingly. The conclusion to add no workflow still holds, for a different reason: what is missing is not a lane but routing — no analyzer or ingress glob appears in either readiness path list, so a PR touching only those projects still runs none of their tests. That routing gap was closed before this release shipped: see the readiness-closure entry under Changed.
- **`docs/HowGatesGoQuiet.md` gains section 12: the convention test's lens is narrower than the rule it claims to enforce.** The comfortable failure — an inventory with both of section 7's facts, honestly maintained, red when broken, and covering a fraction of its own name, because the fix defined the check's scope and the check could therefore only confirm the fix. Three instances shipped in one change and are recorded with their measurements. It also records three lanes found in that shape and left open: `scripts/security-gate-tier-b.sh`, `scripts/application-gate-tier-c.sh` and `scripts/compat-gate-tier-a.sh` each run a `--filter` that selects zero tests in the project they run, so each passes having executed nothing — the first two because they run `-f net8.0` over classes the csproj compiles out on net8.0, the third because it names a class that exists in no project.
- **`kernel-coverage` is green on master again, and the rule that let it go red now has teeth.** #594 added `src/Ashlar.Core.Application/Persistence/LiteDbConnectionString.cs` — 120 lines — and put its twelve tests in `Ashlar.Tests.Infrastructure`. `kernel-coverage` measures `Ashlar.Core.Application` against a line floor using **only** the `Ashlar.Tests.Application` run, so a fully tested type counted as uncovered and the ratio fell from above the 67% floor to **66.41%**. The gate is not a required context, so nothing blocked the merge and the first red run was on master. `docs/architecture/TestingStrategyTracking-v1.md` already assigned `src/Ashlar.Core.Application/**` to `Ashlar.Tests.Application`; the tests are moved there, which is the whole fix — measured **66.41% → 67.27%**. Three further cases cover the two paths through the option scan nothing else reached (a key that parses but is not `Connection`, and a segment with no `=` for the scan to skip), taking it to **67.33%** with 348 tests; that is worth 0.06 points, so it is coverage of a real gap rather than the fix. `scripts/ci/pr-testing-strategy-gate.sh` now fails a PR that ADDS a file under `src/Ashlar.Core.Application/` with no change under `src/Ashlar.Tests.Application/`, escapable with `[skip-app-coverage]` plus rationale in the PR body, in the same shape as the existing `[skip-prod-style]` token. Added files only: editing an existing file rarely moves the ratio, adding one always can. **The margin is thin by design and by history** — the floor is a ratchet set just under the measured value, so 67.33% is 0.33 above it and the next uncovered addition re-breaks the gate. That is what the new rule is for.
- **`CompositeEventSource` never joined its children, so "the observation pipeline stopped" was never true.** `SubscribeAsync` built one pump task per child source and then discarded the join — `_ = Task.WhenAll(tasks).ContinueWith(...)` — with no `try`/`finally` around the consume loop. On every exit path (the consumer breaking out, the consumer throwing, or the token tripping) the iterator returned immediately while the children were still live. `ObservationPipelineService.ExecuteAsync` catches `OperationCanceledException` and returns, so `BackgroundService.StopAsync` completed and the host went on to tear down its DI container while `FileSystemWatcher` callback threads were still enqueueing into a source nobody was reading; `ObserveCommand` and `ImproveCommand` let `compositeSource` fall out of scope with watchers still armed on the repository root. The children are now cancelled through a linked token and awaited in a `finally`, so `SubscribeAsync` returning means every child has run its teardown. Cancelling before awaiting is not optional: `ProcessEventSource` awaits its own poll task in a `finally` and `FileSystemEventSource` waits on a channel read, so joining without cancelling would hang instead. The blanket `catch (Exception) {}` that made a dead child indistinguishable from a quiet one now logs. **Two consumer-side improvements are deliberately NOT in this change**: the `ashlar observe` and `ashlar improve` call sites should pass an `ILogger<CompositeEventSource>` and wrap their `FileSystemEventSource` in `using`, but both files are under `application/`, which `layer-boundary` refuses on a kernel base (`master` is runtime/kernel-first, and neither the test-only nor the coordinated-integration exemption applies to a product change). The logger parameter is optional, so both call sites compile and behave exactly as before; they need a follow-up PR on an `application/*` base.
- **Nothing may throw on a `FileSystemWatcher` callback thread, and `FileSystemEventSource` had a path that could.** An exception escaping one of those handlers is unhandled and kills the process — on a test runner, the whole test host and every other test's result with it. `Enqueue` ran uncaught on that thread and ended in `SemaphoreSlim.Release()`, which throws `ObjectDisposedException` once `Dispose` has run; the same pair also threw `ObjectDisposedException` at the *consumer* when `SubscribeAsync` ran after `Dispose`. The queue and semaphore are replaced by a `Channel`, whose `TryWrite` returns false after completion instead of throwing; both handlers are now total (log and return); `FileSystemWatcher.Error` is subscribed, so an inotify or FSEvents buffer overflow is reported rather than silently blinding the source forever; and the shared mutable `List<FileSystemWatcher>` field, which let one subscription's teardown dispose another's live watchers, is now per-subscription. With the composite join and this teardown in place, the file source is finally disposed by its three callers rather than leaked. **[Corrected.] The claim published here — that the macOS test-host crash “is not reproduced and its premise does not hold” — was written against a re-run.** Run 34573927779 has two attempts; `gh run view --log`, `gh run view --json jobs` and `/runs/<id>/jobs` all return only the latest, and attempt 2 is the one in which the macOS job succeeded and the test passed in 254 ms. In **attempt 1** (job 103182128289) the macOS job FAILED, the Blame collector logged its 2-minute inactivity window, `SubscribeAsync_FileCreated_EmitsEvent` was named as the test in flight at the abort, and a `Sequence_*.xml` WAS emitted — the author’s own stated criterion for a host dying mid-run, satisfied in the opposite direction. The same blind spot hid a second sighting (run 34374416444 attempt 1, job 102544517994), so the sweep over the last 60 gate runs could not have found either. The report reproduced twice and remains open; see `docs/HowGatesGoQuiet.md` section 11 and the remark on the test. What is fixed here is a real, reachable process-killer on that thread, not a proven cause of that report.
- **Five tests that could not fail on a regression, or could fail without one.** `ObservationPipelineServiceGapCoverageTests` gated three `Times.AtLeastOnce` verifications on fixed 200-300 ms sleeps in front of a notification that crosses the kernel, a watcher dispatch thread and four thread-pool continuations, with an 800 ms cancellation deadline racing them; the gate and store invocations are now the signal, and the deadlines are hang nets. Each of the three also had to be given an assertion a regression can actually break. The gate test waits for the **second** file-system verdict, not the first: the consume loop is strictly sequential (ask the gate, then -- only if allowed through -- `await ProcessAsync`), so verdict N+1 cannot be asked for until event N has finished being processed, and with `RepeatedEditThreshold = 1` a pipeline that ignored a `false` verdict would already have reached `store.AddAsync` by then; waiting for the first verdict left `Times.Never` measuring how fast the test reached `StopAsync`. The degradation and rethrow tests assert on `BackgroundService.ExecuteTask` rather than on `StopAsync` not throwing: `StopAsync` joins `ExecuteTask` with `Task.WhenAny(ExecuteTask, Task.Delay(Timeout.Infinite, ct))` and never observes its result, so it returns normally whether `ExecuteAsync` degraded, rethrew, or never reached the failure path at all. `AgentSchedulerTests.StartAsync_RunsScheduleAndStop_StopsLoop` slept 1.5 s for an assertion (`callCount >= 1`) that was already true synchronously when `StartAsync` returned, and never asserted that `Stop` stopped anything; it now signals both iterations and asserts that `Stop` cancelled the token the executor loops on. It also stops flipping `instance.State` to `Stopped` from inside `executeOnce`: `ScheduleExecutor.RunContinuousAsync` loops on `!cancellationToken.IsCancellationRequested && instance.State == Running`, so that flip ended the loop by itself and left both "the loop stopped" assertions green with `AgentScheduler.Stop` neutered to a no-op. Cancellation is now the only way out of that loop. `DotNetRegressionTestRunnerTests` drove the runner at `Ashlar.sln`, re-entering its own assembly from a second process and spawning a vstest host per assembly per target framework — measured in the devtest container it still **passed** on a tree where the inner run printed `The argument .../Ashlar.Tests.Kernel.dll is invalid` for eight assemblies, because `NotBeNull` / `>= 0` / `>= 0` / `NotBeNullOrEmpty` are all satisfied by the runner's catch-all 0/0 result; it is replaced by hermetic tests of the transcript parser that assert exact counts. `EndpointHealthMonitorTests` forced the whole process into `DOTNET_ENVIRONMENT=Development` seven times, once across a 2.5 s wait, in an assembly that runs its classes in parallel; it now passes `isDevelopment` to `DefaultGrpcChannelFactory`'s internal constructor and mutates nothing. `OrchestrationStressTests` is deleted: four of its five tests referenced no Ashlar type at all, `Orchestrator_ShouldNotLeakMemory` contained no assertion of any kind, and the 1,000-iteration `Task.Delay(1)` loop cost ~15 s on Windows for nothing.
- **Every LiteDB read-modify-write is now one transaction; Shared mode alone was still losing 10% of them, silently.** #594 made the stores open `Connection=Shared`, and that stopped two overlapping OPENS colliding — but the named mutex it uses is taken and released per **engine operation**, not for the `LiteDatabase` lifetime. A method that reads a document and writes one derived from it is two operations, so another writer commits in between and both persist a value derived from the same snapshot. Measured in the Linux devtest container on `LiteDbUserKnowledgeLogStore.UpsertAsync`, 4 threads x 100 updates to ONE id, counting the stored `Version` through a raw non-generic read: **Direct 219 of 400, Shared 358 of 400, after 400 of 400** — and **zero exceptions in any of the three**. Nothing is refused and nothing is logged; the increments are simply not there, which is why the #594 sweep, which counted inserts, could not see it.
- **Seven store methods, one helper, and a transaction rather than a compare-and-swap loop.** `LiteDbAtomic.Mutate` (`src/Ashlar.Infrastructure/Persistence`, with the same deliberate second copy in `commercial/` that `LiteDbDocumentMapper` carries and for the same dependency reason) wraps the pair in `BeginTrans`/`Commit`, with `Rollback` on the way out. Applied to `LiteDbUserKnowledgeLogStore.UpsertAsync` and `DeleteAsync`, `LiteDbFleetNodeRegistry.SetDrainedAsync` / `SetAdmittedAsync` / `HeartbeatAsync`, and `LiteDbMeshTaskRegistry.CreateAsync` / `UpdateAsync` — every pair that exists inside a store method. **CAS was rejected on the documents, not on taste**: only `KnowledgeLogDoc.Version` and `MeshTaskDoc.LeaseToken` could serve as a token, `MeshFleetNodeDoc` has none so drain/admit/heartbeat would need a new field plus a migration for every document already on disk, and a check-then-insert (`CreateAsync`) has no prior document to compare against at all. The transaction is also the stronger guarantee: LiteDB's `SharedEngine` acquires the named mutex on `BeginTrans` and holds it to `Commit`, so the pair is atomic against a second **process** — the CLI and the API resolve these stores under one `ASHLAR_STATE_DIR` — which an in-process retry loop is not. This is the first `BeginTrans` in the repository; #594 recorded that there were none.
- **`LiteDbAtomicWriteConventionTests` is the half meant to outlive the seven edits.** In `Ashlar.Tests.Infrastructure.Tests.Certification`, the namespace `scripts/cert-gate-config.sh` selects, so it blocks a merge. **Six facts.** Three freeze the call sites: a store method that pairs a LiteDB read with a LiteDB write and is not inventoried fails (new offender); an inventory row whose member no longer pairs them **also** fails, so the list can only shrink honestly (stale row); and every inventoried member must reach `LiteDbAtomic.Mutate`, which the inventory itself cannot express. Three keep the scan honest. Every one of those first three matches TEXT, so replacing either helper body with `=> readModifyWrite();` left all of them green while every guarded pair went back to two separable engine operations — and the two copies share no code, so a merge can do it to one alone; the fourth fact therefore asserts the mechanism (`BeginTrans`/`Commit`/`Rollback`, plus both refusals) in **both files**. The last two close attribution: no store may chain a call straight onto `GetCollection(...)`, **and** every `GetCollection` result must bind directly to a local — returning one from a helper (`var col = Fleet(db);`) is the more natural edit and is equally invisible to a per-file regex. The file set was widened with it: a class handed an already open `ILiteDatabase` or `ILiteCollection<T>` constructs nothing and was previously never enumerated at all. Hermetic — pure file reads, no build, no SDK, no clock. **Verified red on unmodified sources**: fact three fails naming all seven members.
- **The behavioural half asserts counts, because this race throws on no platform at all.** `LiteDbAtomicReadModifyWriteTests` (infrastructure) races four writers over two store instances on one id and requires the stored `Version` to reach 400; `LiteDbMeshRegistryAtomicWriteTests` (commercial) requires one `Idempotency-Key` to produce exactly one task however many submissions race, and watches a drain racing an un-admit with a third reader, requiring both one-way flags to stay one-way. Against unmodified sources in the container: **5 of 5 runs red** for the version counter, **10 of 10 red** for both commercial facts. With the fix: **12 of 12 green** and **10 of 10 green** respectively, plus 176 of 176 in the commercial fleet suite and 548 of 548 in `Ashlar.Tests.BackgroundAgents`. The drain fact is asserted as monotonicity rather than on the final state — a final-state check missed the bug in six runs out of ten, because it sees only the last revert.
- **The audit-log flush throughput cliff #594 flagged is closed, and the per-entry accounting #591 added is still there.** `LiteDbDataDecisionAuditLog.FlushBuffer` inserted its ten buffered entries one at a time so it could count which ones returned; under Shared that was ten mutex acquires and ten engine open/close cycles per flush. The loop is now inside one `LiteDbAtomic.Mutate`, so the acquire and the engine open happen **once** while the per-entry `col.Insert` calls stay exactly as they were. Measured in the Linux devtest container on net8.0, three runs each, alternating in one container so both see the same disk: **8 threads x 250 appends, 321 -> 3,095 appends/s (median of 3; before 293/321/549, after 3,020/3,095/3,214), per-append p95 100 ms -> 2.6 ms**; **1 thread x 1,000 appends, 268 -> 2,462/s (before 26/268/324, after 2,304/2,462/2,587)**. Zero loss in every run of both. net10.0 at 8 x 250 moved 464 -> 2,978/s. **No wall-clock assertion was added to CI** — `scripts/bench-audit-flush.sh` prints the numbers and nothing runs it in a lane; a threshold over a mutex-and-fsync path on a shared runner cannot be both sensitive and stable, and this repository mutes flaky gates.
- **Review repairs on the above, all six behavioural.** (1) `LiteDbAtomic` **refuses a nested `Mutate`** instead of joining one: LiteDB 5.0.21's inner `BeginTrans` returns `false` having *already* ended the outer transaction, so the outer `Commit` returns `false` and every write in **both** scopes is discarded with nothing thrown — measured in the Linux container, persisted count 0 of 5 runs. The old `owned == false` branch called that "an outer scope owns the commit", which was the one outcome its own remark said was worse than leaving the pair unguarded. (2) **An async body no longer compiles**: `async () => { ... }` bound to `Func<T>` with `T = Task`, so `Commit` ran at the first `await` and the write landed outside the transaction — six of the seven guarded methods are already `async`, so this was one `await` away. Obsolete `Func<Task>` / `Func<Task<T>>` overloads make it a compile error and a run-time `Task` check covers the spellings overload resolution cannot see. (3) The convention test gained the **mechanism fact** and the **`GetCollection` binding fact**, and its file set now includes classes handed an open `ILiteDatabase`/`ILiteCollection<T>` — see above. (4) `MeshFleetNodeRequest.Drained` is **`bool?`**: it was a non-nullable `bool` defaulting to `false` on a body that is upserted as a whole document, so a node re-registering on its normal reconnect cycle reset an operator's drain with **no concurrency at all**, and placement selects on `Admitted && !Drained`. `FleetHostEndpointTests.Re_registering_a_node_does_not_clear_a_drain` covers it (that project is outside the solutions and runs through native readiness validation — `ci/test-ownership.tsv` row 42 already tracks that). (5) `LiteDbMeshRegistryAtomicWriteTests` signals writer completion from a **`finally`** and bounds both waits: a single throw out of either writer previously left the observer spinning forever and `Task.WaitAll` never returned, so the exception that should have failed the test was never observed — in the lane that is a 180 s hang dump pointed at the wrong thread.
- **The flush keeps its forward progress on a poison entry, which a plain bulk insert would have traded away.** A transaction is all-or-nothing, so one entry LiteDB refused would roll back the other nine and every later flush would re-fail on the same batch until the buffer hit its 10,000-entry ceiling and began discarding the oldest — the data loss #591 exists to prevent, arriving through a different door. On a rolled-back batch nothing was committed, so the flush retries entry by entry: the good prefix commits, the offender stays at `_buffer[0]`, and the exception reaches the caller exactly as before. `LiteDbDataDecisionAuditLogFlushTests` (no loss, no duplicates, caller still sees the throw) passes 5 of 5 runs unchanged.
- **What this does NOT fix, said plainly.** A transaction can only span a pair whose halves are both inside one store method. The other shape is a caller that reads through one store method, decides, and writes through another — the database is opened and closed in between. Those are still open: `CommercialFleetEndpoints.PatchMeshTaskStatusAsync` (which reads and **compares** `LeaseToken` and then writes without it as a precondition, so the check is a TOCTOU window rather than a CAS), `CommercialFleetEndpoints.RegisterFleetNodeAsync` (reads the node through `GetAsync`, derives `Admitted` from that snapshot, then upserts the whole document — a `revoke` landing in the window is reverted), `MeshTaskPlacementService.TryPlaceAsync`, `MeshTaskExecutionService.ExtendLeaseAsync` / `MigrateForCheckpointAsync`, `MeshLeaseSweepBackgroundService`, `MeshPendingTaskRebalancerBackgroundService`, `PipelineOrchestrator`'s resume path, and `SelfImprovementLoop`'s `IsProcessed`/`MarkProcessed` guard. Closing them needs a compare-and-swap precondition on the **port** (`LeaseToken` for the mesh ones; a unique index on `LiteDbPatternProcessedStore.PatternId` for the last), which is a contract change across five callers and two implementations, not a store change. The convention test's remarks name all nine so its silence about them is not read as safety; none of them can get an inventory row either, because each is write-only inside its own method. And a LiteDB transaction is still machine-local: two replicas sharing a PVC at `ASHLAR_STATE_DIR` bring the loss straight back.

- **Every LiteDB store now opens Shared, and the ten that did not were losing 90-99% of concurrent writes without throwing.** LiteDB's default `Connection=Direct` takes an exclusive file lock for the **lifetime** of a `LiteDatabase`, and every store method here opens one per call — so two overlapping calls race for the file. On Windows the loser throws `IOException("...used by another process")`, which is how UAT tier 10 found it, on a copilot request that had **already run its task** and then lost its record. On Linux the second open is not refused at all: the writers interleave and corrupt each other's pages, so in CI the loss is **silent**. That platform split is why this survived two previous rounds of fixes in the same area. Measured in the devtest container at `4f777f6a`, 20 trials x 8 threads x 250 inserts against each real store, one instance per trial, counted back through a **raw** non-generic `GetCollection` so no mapper can mask a missing document — **before**: `LiteDbUserKnowledgeLogStore` 322 of 40,000 readable, `LiteDbAdaptationAuditLog` 323, `LiteDbExecutionTracer` 527, `LiteDbPatternStore` 538, `LiteDbTestFailureStore` 546, `LiteDbAdaptationLog` 633, `LiteDbPatternProcessedStore` 4,042 — 20 of 20 trials lossy on every one. **After: 40,000 of 40,000 on all twelve stores, 0 of 20 trials lossy, zero throws.** The failures that *were* raised are LiteDB page-level corruption rather than a lock message — `LiteException("stored slot must be same as called")`, `("page type must be index page")`, `("slot position must be empty before use")`, `IndexOutOfRangeException` from inside LiteDB's page code — which is why no check counting HTTP 200s would have noticed.
- **One helper, not eleven copies of the string manipulation.** `LiteDbConnectionString.ForSharedAccess` (`src/Ashlar.Core.Application/Persistence`) is now the only place a LiteDB connection mode is chosen; all twelve stores delegate to it, including `LiteDbCopilotTaskStore` and `LiteDbDataDecisionAuditLog`, which had each grown their own copy of the idiom. It lives in **Core.Application** because that is the one assembly all three LiteDB-bearing projects reference and none of them reference each other — putting it in `Ashlar.Infrastructure` would have meant hand-duplicating it into `commercial/`, exactly as `LiteDbDocumentMapper` already had to be, which is the shape that lets a fix land in one copy and not the other. It is pure string manipulation with no LiteDB dependency, so the assembly's `netstandard2.0` leg still compiles; that leg is why the `Connection=` probe is `IndexOf(..., OrdinalIgnoreCase) >= 0` rather than `Contains(string, StringComparison)`, which netstandard2.0 does not have. **An explicit caller-supplied `Connection=` is still honoured** — no shipped composition passes one, and that exemption is pinned by a test so it stays a decision.
- **`LiteDbPipelineRunStore` was the worst-hidden of the ten: it never carried a `Connection=` option at all.** It handed the bare `databasePath` straight to `new LiteDatabase(path)`, so it took the Direct default without the string ever saying so, and no grep for `Connection=` could find it. Its path is now normalised to `Filename=...;Connection=Shared` like every other store. **Behaviour change:** a bare path containing `;` is now rejected with an `ArgumentException` instead of being silently truncated at the option separator — a store quietly writing somewhere else is worse than a store refusing to start.
- **Four stores looked safe and were not.** `LiteDbPipelineRunStore` (`lock (_gate)`), `LiteDbDataDecisionAuditLog` (`_flushGate`), `LiteDbMeshTaskRegistry` and `LiteDbFleetNodeRegistry` (`SemaphoreSlim`) each serialise their own writes, and each measured 40,000 of 40,000 under Direct in the single-instance shape — their protection is the lock, not the mode, and it stops at the instance. **Two pairs of stores are registered on ONE file**: `ObservationServiceCollectionExtensions` gives `LiteDbPatternStore` and `LiteDbPatternProcessedStore` the same `patternStorePath`, and `FleetServiceCollectionExtensions` gives `LiteDbFleetNodeRegistry` and `LiteDbMeshTaskRegistry` the same `dbPath` — two singletons, two `SemaphoreSlim`s that are different objects, one file. No per-instance lock covers that pair; a named mutex does, and it also covers the second OS process the copilot store's comment already named (the CLI reads these files).
- **`LiteDbSharedModeConventionTests` is the part meant to outlive the eleven edits.** Modelled on `AppendOnlyWriterConventionTests` and placed in `Ashlar.Tests.Infrastructure.Tests.Certification`, the namespace `scripts/cert-gate-config.sh` selects, so it blocks a merge. It freezes the inventory with **three** facts, not two: a new production file constructing a `LiteDatabase` (or `LiteRepository`, `LiteEngine`, `SharedEngine` — LiteDB has more than one door) fails until it is allowlisted; an allowlist row naming a file that no longer constructs one **also** fails, so the list can only shrink honestly; and every file on the list must reach `LiteDbConnectionString.ForSharedAccess` and must not hand-roll a `Filename=` string. The third is the one the inventory cannot express — being on the list is permission to open a file, not permission to choose the mode — and it is what turns eleven edits into a guard. The scan covers eleven production roots rather than the appender test's four (`tools`, `products`, `extensions`, `apps`, `samples`, `spikes`, `consumer-template` added); none contains a LiteDB store today, so the widening costs zero rows now and closes the blind spot. Hermetic: pure file reads, no build, no network, no SDK. **Verified red**: reverting `LiteDbPatternStore` alone to its old hand-rolled string fails it with all three offences named.
- **The guard reads text, so a behavioural companion carries what it cannot see.** `LiteDbStoreSharedModeConcurrencyTests` races **two instances** of a store over one file — the shape an instance lock cannot see, and the shape both DI pairs above actually ship in — and asserts `issued == raw-readable`. `LiteDbFleetRegistrySharedModeTests` does the same for the two commercial registries on their shared file. Both assert on **counts, never on an expected `IOException`**: Direct refuses the second open on Windows but merely corrupts on Linux, so an exception-shaped assertion would pass on a developer's machine and assert nothing in CI — the exact escape hatch this file already blames for the previous two rounds. `LiteDbMeshDirectorConnection.ToConnectionString` is gone; both registries call the helper directly, and its three gap-coverage tests are replaced by that pair plus `LiteDbConnectionStringTests`.
- **Shared mode is free on the eleven stores converted here, and costs 5x on the twelfth — which is already the cost on `master`.** Measured in the devtest container with the two modes **alternating** trial by trial so container disk drift hits them equally, and with each ordering run twice. At 1 thread x 300 calls the per-call median moves by at most 0.07 ms on eight of the eleven (`LiteDbTestFailureStore` 1.45 -> 1.52 ms, `LiteDbPatternStore` 1.54 -> 1.51, `LiteDbExecutionTracer` 1.27 -> 1.28, `LiteDbCopilotTaskStore` 1.34 -> 1.34). The three that move further **move in both directions in the same sweep** — `LiteDbMeshTaskRegistry` 8.14 -> 9.70 ms while `LiteDbFleetNodeRegistry` went 10.16 -> **5.68** and `LiteDbPipelineRunStore` 4.53 -> 3.99 — which bounds the noise floor and says none of the three is signal. At 4 threads x 150 against the three stores that already serialise themselves, where both modes do the same correct serial work, the medians are 5.75/5.81/1.29 ms Direct against 5.55/6.52/1.31 ms Shared. Direct's *apparent* speed on the eight unlocked stores under concurrency is not a baseline at all — the same run loses 92-99.5% of its writes.
- **The exception is `LiteDbDataDecisionAuditLog`, and the bill for it is already being paid.** The highest-traffic store, buffering and flushing inline from whichever caller crosses the ten-entry threshold: at 1 thread it does 2,994 appends/s under Direct at p95 2.21 ms against **640 appends/s at p95 13.68 ms** under Shared, and at 8 threads x 250 it is 3,292/s (p99 4.23 ms, worst append 0.56 s) against **636/s with p99 445 ms and a worst append of 3.5 s**. Loss is zero in both modes in that shape, because `_flushGate` already serialises the instance. **This is not a regression introduced here — PR #591 converted that store and shipped the cost unmeasured; these are the numbers nobody took.** The cause is exact and fixable: `FlushBuffer` inserts the buffered entries **one at a time** (`for (; written < _buffer.Count; written++) col.Insert(...)`) so it can count how many succeeded and re-buffer the rest, and Shared's mutex is held per **operation**, so ten entries cost ten acquire/open/close cycles instead of one open with ten cheap inserts. A bulk `col.Insert(IEnumerable<T>)` would collapse it, at the cost of the per-entry accounting #591 added on purpose. Flagged, not silently traded away. Every other store issues one to four operations per open, which is why they measure free.
- **Shared mode does not make persistence sound, and this entry is not going to say that it does.** The mutex is held per **operation**, not for the `LiteDatabase` lifetime — each store method opens, writes and closes — so every read-modify-write in these stores remains non-atomic: `LiteDbUserKnowledgeLogStore.UpsertAsync` (`FindById` -> `Version + 1` -> `Upsert`), `LiteDbMeshTaskRegistry.UpdateAsync`, and `LiteDbFleetNodeRegistry.SetDrained` / `SetAdmitted` / `HeartbeatAsync` can each still lose an interleaved update, silently, exactly as before. A named `Mutex` is also **machine-local**: it does not span containers, pods, or an NFS/SMB mount, and `deploy/k8s/ashlar-mesh-worker-deployment.yaml` documents `kubectl scale --replicas=3` in its own header. Two replicas sharing a PVC at `ASHLAR_STATE_DIR` would bring the loss straight back.
- **Nothing depended on the exclusive access Direct was taking.** No production caller passes a `Connection=` of its own — all sixteen construction sites pass a bare path. There were no `BeginTrans`, `Commit`, `Rollback`, `Rebuild` or `Checkpoint` calls in `src/`, `application/` or `commercial/` when Direct was dropped; `LiteDbAtomic` (described above, in this same cycle) has since introduced the first ones, at `src/Ashlar.Infrastructure/Persistence/LiteDbAtomic.cs:211` and `:229`, under Shared mode where the engine serialises them.

- **The rest of LiteDB's cold-`BsonMapper` race is closed, and it was corrupting far more often than it was throwing.** PR #586 removed the one manifestation a call site could spell its way out of — `NotSupportedException` out of `LinqExpressionVisitor.ResolveMember`, which only reached LiteDB through an expression. What it could not remove sits inside LiteDB's own document conversion and collection lookup, where every caller arrives: `InvalidOperationException("Collection was modified")` out of `BsonMapper.SerializeObject` under `Insert` and out of `EntityMapper.get_Id` under `GetCollection<T>`, plus a **fourth site the earlier work never named** — `InvalidCastException` and `InvalidOperationException` out of `BsonMapper.DeserializeObject`, on the READ path, which on net8.0 outnumbered every write-side throw combined. Measured on `02bdb969`, 60 rounds × 8 threads per document type, each thread on its own file with `BsonMapper.Global` reset per round: **net8.0 451 throws but 6,357 documents written with fields missing; net10.0 132 throws but 5,655**. The short documents are the damage — the worst samples carry only `[_id]` where the reference write had 6–12 keys, and **the inserts that produced them returned success**. An audit entry, a pipeline run record or a fleet node registration written that way is silently wrong on disk and nothing reports it. **`LiteDbDocumentMapper.EnsureMapped<T>()` builds each document type once, single-threaded, before any concurrent caller can reach it**, called from each store's constructor and from the top of each of its public methods (the constructor alone is not enough: a caller holding a store across a `BsonMapper.Global` swap would first-touch a cold mapper on its next call). **The warm-up round-trips the type — `ToObject(ToDocument(...))`, not `ToDocument` alone** — because serialization and deserialization do not walk the same members. The read path walks the member list again in `BsonMapper.GetTypeCtor`, and it does so for the `EntityMapper` of a *member* type that serializing an empty instance never builds: the `Dictionary<string, string>` on both commercial fleet documents, and `PipelineRunDocument.StageRuns` in the same shape here. Warming with `ToDocument` alone therefore left deserialization a concurrent first touch, and it was the two commercial fleet types — the ones the first after-measurement never covered — that showed it: at the same 60 × 8, 5 of 8 iterations threw, 21 throws in all, every one `InvalidOperationException("Collection was modified")` out of `GetTypeCtor` under `Deserialize`, surfacing from `LiteDbFleetNodeRegistry.ListAsync` and `LiteDbMeshTaskRegistry`. After the round trip, the same 60 × 8 re-measured **with** the commercial pair included: **zero throws and zero short documents** — ten core document races on net8.0 and net10.0, all 480 raced `StageRuns` sub-documents among them, and both commercial fleet types on net8.0, the only framework `Ashlar.Commercial.Fleet.Infrastructure` targets.
- **The gate is one lock for every document type, and that lock is the `BsonMapper` instance.** Both choices are load-bearing. LiteDB 5.0.21's `GetEntityMapper` reads `_entities.TryGetValue` **outside** `lock (_entities)` over a plain `Dictionary`, so two *different* types building at once is an unsynchronised read against a dictionary another thread may be resizing — a per-type lock would leave that open. And `Ashlar.Commercial.Fleet.Infrastructure` owns two more document types while deliberately not referencing `Ashlar.Infrastructure`, which carries Roslyn, Docker.DotNet and LlamaSharp; locking the mapper instance lets its own copy of the gate serialise against the core one without that reference. Verified against the LiteDB 5.0.21 source: it locks only `_entities`, `_cacheName`, `_cacheCtor`, `_stream`, `_header`, `_free` and `_transactions` — never a `BsonMapper` instance and never `this` inside `BsonMapper` — so nothing inside the round trip can contend for it. A round trip rather than `GetEntityMapper` because the latter is nonpublic in 5.0.21, while both halves of the round trip call it and *walk* the member list, so the members are proven enumerable rather than merely allocated. The class's **own** statics — the set of warmed types and the mapper it describes — are guarded by a dedicated private static lock, taken inside the mapper's: a `BsonMapper.Global` swap between two callers' reads would otherwise put them on two different monitors while both mutated that one non-thread-safe `HashSet`, one adding as the other cleared. The gate compares `BsonMapper.Global` by reference and re-warms when it changes: production never assigns it, but the tests that prove this fix do, and a `bool` or a `Lazy<T>` would report those cold types as warm and leave them racing while the suite went green.
- **There are thirteen LiteDB document types, not twelve.** `PipelineStageRunDocument` reaches LiteDB only as an element of `PipelineRunDocument.StageRuns`, so it appears in no `GetCollection<T>` and serializing a run with an empty stage list never touches it. Warming only the parent **looks** like it worked and is not: measured at the same 60 × 8, it still wrote **146–160 of ~480 raced stage sub-documents with fields missing, and on net10.0 without throwing once**. Warming both gives 0 of 480 on both frameworks. The rule is to warm every type LiteDB will serialize, not every type that names a collection — a future document type that gains a nested class or a `List<SomeDoc>` reintroduces the hole.
- **Not a LiteDB upgrade, because there is nothing to upgrade to.** Upstream knows (issue #2536, closed by PR #2538, merged 2024-11-14, which locks `_entities`), but that fix has never shipped in a stable 5.x: **5.0.21 is the newest stable and everything after it is 6.0.0-prerelease**. Moving `Directory.Packages.props` to `6.0.0-prerelease.81` is one line, but it would put NU5104 on `Ashlar.Infrastructure` and `Ashlar.BackgroundAgents` — both on the public package surface — for a prerelease dependency, the exact consequence this file already records for its A2A pin; LiteDB 6 also changes the engine and the on-disk format, and there is no migration path for the twelve existing `.ashlar/state/*.db` stores. The warm-up is also **strictly stronger here**: PR #2538 stops a half-built mapper being handed out, but the build is still the first concurrent touch, while the warm-up removes that touch. Revisit when 6.0.0 goes stable, as its own change with a file-format migration.
- **`LiteDbDataDecisionAuditLog` could lose buffered audit entries permanently, and did, at scale.** `FlushBuffer` drained its `ConcurrentQueue` into a **thread-local list before opening the database**, and held no lock, so two threads could each be inside it holding a slice of the audit trail on their own stack with two Direct-mode `LiteDatabase` handles open on one file — this store, unlike `LiteDbCopilotTaskStore`, never asked for `Connection=Shared`. Two handles over one set of pages is what produces the throws; because the entries had already left the queue, whichever thread threw out of `col.Insert` unwound through `Append` and out of a **void** `Log*` method, taking its slice with it. Nothing re-queued it, and the caller — `LogSanitization`, `LogClassification`, `LogCopilotTask` — is a fire-and-forget audit call that never expected an exception at all. Measured, 20 trials × 8 threads × 200 appends on one instance and one file with the mapper warmed first so none of it is the race above: **net8.0 32,000 in → 780 persisted, 31,220 lost; net10.0 32,000 in → 1,500 persisted, 30,500 lost; 20 of 20 trials lossy on both**. The drain is not by itself lossy — absent a failure every dequeued entry lands in exactly one list and every list is inserted — it is the **amplifier** that turns any flush-time failure into permanent loss, and the unlocked per-call Direct-mode database is what guarantees the failures. Both halves change: the buffer is now a `List` guarded by a flush gate and **nothing leaves it until its insert has returned**, `GetRecent` holds that same gate across its flush *and* the query that reads what the flush wrote, and the connection adopts `Connection=Shared` exactly as `LiteDbCopilotTaskStore` already does (an explicit caller-supplied `Connection=` still wins). After: **600 in, 600 persisted, no throws**, and entries stranded by a flush that could not open the database arrive on the next one.
- **The audit buffer is now capped at 10,000 entries, and overflow is itself audited.** Keeping entries until their insert succeeds is what stops the loss, but it also means a permanently unwritable database — bad path, full disk, revoked permissions — would grow the buffer without bound. At the ceiling the **oldest** entries go, and as soon as a flush succeeds the log writes an `AuditBufferOverflow` entry recording how many were discarded and why, because an audit log that quietly shortens itself is worse than one carrying a gap it admits to. Ten thousand is far beyond any real backlog: the flush threshold is ten, so reaching the ceiling takes on the order of a thousand consecutive failed flushes. **Still open, deliberately:** the class is not `IDisposable` and has no shutdown hook, so up to nine sub-threshold entries are discarded on a clean shutdown. That is a separate change.
- **The two concurrency suites that were supposed to hold this ground both carried escape hatches, and between them those hatches are why the corruption and the loss sat on `master` unnoticed.** They tolerated any exception whose stack passed through LiteDB (`CameFromLiteDb`) — true at the time, not a reason to keep it once the warm-up removes the concurrent first touch — and `LiteDbMapperConcurrencyTests` explicitly declined to look at returned data because the gap "can write a partially serialized document rather than throwing", which was the larger half of the defect. Both assertions now require the error bag to be **empty**, and every racer names its collection so every raced file is reopened **raw** — the non-generic `GetCollection`, never through the type's mapper, which would fill a missing field with a default and report the document intact — and compared against a warm single-threaded reference write whose width is *measured*, not a constant that could drift low and silently stop detecting anything. The pipeline case now saves a run **with** a stage run and a second case walks into the `StageRuns` array, because a run whose array is full of half-serialized elements has the same key count as a whole one. New **`LiteDbDataDecisionAuditLogFlushTests`** races four threads × 150 appends against **one** instance and one file — the shape the log is actually registered in, and the only shape in which two threads can be inside the flush together, which is why the mapper tests, giving each thread its own file, never saw it — plus a case that makes the database unwritable with a directory standing where the file belongs, so a flush fails deterministically on every platform, then removes it and requires every stranded entry on the next flush. All of it verified **red at `02bdb969`**: eight of nine mapper cases fail (`1/3 keys: [_id]`, `2/5 keys: [_id,TemplateId]`, 131 of 160 stage sub-documents) and both flush cases fail (0 of 10 stranded entries recovered).
- **`dotnet publish -r <rid>` of any consumer embedding `Ashlar.Hosting` failed with `NETSDK1152`, so nothing built on the hosting graph could ship as a container image.** `Ashlar.Infrastructure` and `Ashlar.AI.Pipeline` referenced `LLamaSharp.Backend.Cpu` unconditionally, and that package ships four same-named CPU-variant native sets — `avx`, `avx2`, `avx512`, `noavx`, each carrying `libggml-base`, `libggml-cpu`, `libggml`, `libllama` and `libmtmd` — under a single `runtimes/<rid>/native/` tree. A RID publish flattens that tree into the output root, so 20 files land on 5 paths and the SDK refuses; a RID-less publish keeps the directories, which is why every image Ashlar itself builds (none of them passes `-r`) was green and no in-repo build ever failed. Both references now carry **`PrivateAssets="all"`**. That is the only one of the candidate mechanisms a third party can actually benefit from: `PrivateAssets` changes the **packed** dependency list, and the packed list is the whole of what a consumer restoring `Ashlar.Hosting.Bundle` from a feed can see — a `Condition` is evaluated when *this* repo packs and is frozen into the nuspec, and `ExcludeAssets="native"` would leave the dependency in place so the consumer keeps downloading a package for assets it has just been told it cannot have. Measured in the devtest container against `consumer-template/host` rendered by the gate's own token substitution, with the publish properties written **into** the consumer csproj (a `-p:` switch is a global MSBuild property and would flow into the referenced projects, measuring something else): before, `dotnet publish -r linux-x64` exits 1 on 20 duplicate files; after, it exits 0 with 162 files, zero backend natives and zero `SixLabors` assemblies, and the published `./ExternalProductHost` starts, answers `GET /health` with `{"status":"healthy",…}` and `POST /api/bricks/intensity/execute` with `{"success":true,"summary":"Transformed intensity 21 -> 42","output":{"result":42}}`.
- **Behaviour change: local GGUF inference is now opt-in, and a consumer who was relying on inheriting it will lose it on upgrade.** The `local` provider (`LocalModelProvider`, gated on `ASHLAR_LOCAL_MODEL_PATH`) and the `local:onnx` MEAI target load their weights through that backend; the managed `LlamaSharp` package is what the Ashlar assemblies compile against, so nothing fails to build without it and nothing fails at startup — the natives are first touched inside `LLamaWeights.LoadFromFile`. A host that wants the capability adds one line of its own, `<PackageReference Include="LLamaSharp.Backend.Cpu" Version="0.25.0" />`. **Every deployable host in this repo does exactly that — `application/src/Ashlar.API`, `application/src/Ashlar.CLI`, `src/Ashlar.Mcp.Server.Host`, `src/Ashlar.Transport.Grpc.Server.Host` and `commercial/src/Ashlar.Commercial.Fleet.Host` — as does `Ashlar.Tests.Infrastructure`**, so the shipped images, the two standalone hosts and the model-loading tests keep the capability they had (measured: the RID-less `Ashlar.API` publish the image Dockerfiles run carries the same 64 backend native files it carried before, spread across every RID the package ships, and the 13 `LocalModelProvider` tests still download a 260K GGUF and run real inference on it). The two standalone hosts in `docs/ProjectTiers.md` — the stdio MCP host and the gRPC host — are the ones that nearly lost it without anyone writing it down: both call `AddAshlar()`, so `ProviderFactory` keeps offering `local` either way, and a RID-less publish of each carried **0** backend natives with the libraries private and **84** once the opt-in line was added (counted with this gate's own name filter, in the devtest container, before and after). `Ashlar.Commercial.Fleet.Host` measured 84 throughout — it was inheriting them through its `ProjectReference` to `Ashlar.API` — and now names the backend itself rather than depending on another host's packaging choice. Opting in **re-inherits the four-variant layout**, so a consumer who opts in *and* publishes for a RID must pick one variant; `consumer-template/CONSUMING.md` carries the `ResolvedFileToPublish` prune target that does it, including the detail that decides whether it works: the condition must match on `%(Identity)`, because by that point `%(RelativePath)` is already flattened to the bare file name and the `RelativePath` spelling removes **all five** natives and still exits 0 — a green publish that throws `DllNotFoundException` at the first inference. Proven end to end: opting in publishes 5 natives, `sha256` identifies them as the requested `avx2` set, the published host still serves `/health` and executes a brick, and a published consumer calling `LocalModelProvider.ExecuteAsync` against a real GGUF returns generated text.
- **`Ashlar.API`’s own opt-in stays a public `PackageReference`, so the packed `Ashlar.API` nuspec still declares the backend — a deliberate, bounded exception rather than a fix that reaches everywhere.** `application/src/Ashlar.API` is `IsPackable=true` with `PackageId Ashlar.API`, so anyone restoring such a package would inherit the four colliding variants and hit the same `NETSDK1152` this entry is about. `PrivateAssets="all"` is not available here: measured in the devtest container with nothing else changed, it strips the natives from **`Ashlar.API`’s own RID-less publish** as well (84 backend native files to 0), which is precisely the capability the shipped images are promised above. The exposure is bounded instead — no release workflow packs `Ashlar.API` (`reusable-release-nuget.yml` packs the hosting graph, `Ashlar.Client`, `Ashlar.Sdk`, `Ashlar.Authoring` and the CLI tool), and the project is already flagged in its own csproj as not pack-ready while the A2A references are `IsPackable=false`. Putting `Ashlar.API` on a feed therefore requires moving the backend behind a separate opt-in package or dropping `IsPackable`; it cannot be settled on that `PackageReference` line, and the csproj says so where the next reader will be standing.
- **Not caught, and could not have been: `scripts/verify-external-product-shape.sh` restored, built and ran the reference consumer but never published it.** The script now renders a second copy of the same template with `<RuntimeIdentifier>` and `<SelfContained>` in the csproj, publishes it for `linux-x64`, asserts the output carries **zero** backend natives (the exit code is not the assertion — a publish that silently drops native payloads also exits 0), then starts the published binary and executes a brick through it; `ASHLAR_EXTERNAL_PRODUCT_VERIFY_SKIP_PUBLISH=1` opts out and `ASHLAR_EXTERNAL_PRODUCT_VERIFY_RID` changes the RID. Pointed at a published feed of `0.1.2` or earlier it fails, correctly — those packages genuinely cannot be RID-published. The Distribution Matrix Gate's path filters now also list the two library csprojs and `Directory.Packages.props`, which no consumer names but whose edits are exactly what reintroduces this class of defect.
- **Known and not addressed here, and it is bigger than either fix above: a Direct-mode `LiteDatabase` opened per call over a shared file loses committed writes SILENTLY.** Measured on raw LiteDB with no mapper and no audit log — 2 threads × 50 `BsonDocument` inserts into one file, 20 trials — **net10.0 persisted 1,195 of 2,000 with zero exceptions in 20 of 20 trials**; the identical test with `Connection=Shared` persisted 2,000 of 2,000. Eleven of the twelve stores do exactly this and are registered as singletons over one file with concurrent callers; only `LiteDbCopilotTaskStore` and now `LiteDbDataDecisionAuditLog` use Shared. The mapper measurements gave every thread its own file, which is why this never surfaced there. **Fixing the flush and shipping the warm-up leaves ten stores losing data this way** — a separate change, and persistence should not be called sound until it lands. **Since closed, in the same Unreleased cycle — see the Shared-mode entries above**, which convert all ten, freeze the inventory behind a cert-gate convention test, and measure what the change costs. Note the count: `LiteDbDataDecisionAuditLog` was already converted by the warm-up change itself, so ten stores remained and not eleven.
- **A LiteDB-backed store could throw out of nothing but bad timing — and did, in CI, on a test that is single-threaded.** `LiteDbTestFailureStoreGapCoverageTests.RecordAsync_and_QueryAsync_round_trip_with_time_filter` failed the Full Platform Readiness Gate on the macOS lane with `NotSupportedException: Member Timestamp not found on BsonMapper for type LiteDbTestFailureStore+TestFailureDoc` out of `LinqExpressionVisitor.ResolveMember`, while the same commit passed in the `pull_request` run of the same workflow. LiteDB resolves `EnsureIndex(x => x.Field)` — and a LINQ `Where` — through `BsonMapper.Global`, which is process-wide static state that publishes a type's `EntityMapper` into its cache **before** that mapper's member list is filled. The first two threads to touch a document type therefore race, and whichever one wins decides the mapping; once the type is fully built the site never fails again for the life of the process, which is exactly why it was non-deterministic. Nothing in the failing test was concurrent — three classes in `Ashlar.Tests.Infrastructure` first-touch `TestFailureDoc` and the runner runs two at a time, so the concurrency came from xunit. Measured in the devtest container against the pre-fix code, 60 rounds × 8 threads each on its own database file: **54 of 60 rounds failed on net8.0 and 55 of 60 on net10.0**, every failure carrying the CI message verbatim. **Ten stores now declare their indexes by field name behind a once-per-store flag, and filter with bound `BsonExpression` parameters instead of LINQ predicates** — the shape `LiteDbCopilotTaskStore` already used, and the reason it already used it. The string overload and `$.Field` paths never enter the expression visitor. The same 60 × 8 race after the change: **zero**, on both frameworks, over six runs each.
- **The stores converted are** `LiteDbTestFailureStore`, `LiteDbExecutionTracer`, `LiteDbAdaptationLog`, `LiteDbAdaptationAuditLog`, `LiteDbPatternStore`, `LiteDbPatternProcessedStore`, `LiteDbUserKnowledgeLogStore`, `LiteDbPipelineRunStore` (`src/Ashlar.Infrastructure`), `LiteDbDataDecisionAuditLog` (`src/Ashlar.BackgroundAgents`) and `LiteDbMeshTaskRegistry` (`commercial/`). The last two were not on the original list; a repo-wide sweep found them, and both are singletons driven from HTTP request threads. **The highest-exposure site was never the one that failed CI**: `LiteDbDataDecisionAuditLog` is a single instance registered behind both `IDataDecisionAuditLog` and `ISanitizationAuditLog`, buffers through a `ConcurrentQueue`, and flushes inline from whichever caller crosses the threshold. `LiteDbFleetNodeRegistry.ListAsync` and `LiteDbMeshTaskRegistry.ListAsync` were left alone deliberately: their `OrderBy` runs LINQ-to-Objects over an already-materialized `FindAll().Select(...)` and never reaches LiteDB.
- **Every converted filter was proved to return exactly what the LINQ one returned**, by running both forms against the same seeded database and comparing the result sequences, ordering included: 86 checks on net8.0 and 76 on net10.0 (the difference is the commercial Fleet registry, which ships on net8.0 only), zero mismatches. The cases that carried real risk all hold: `>=` / `<=` exactly on a stored boundary value; a `DateTimeOffset` written with a `+05:00` offset and queried as the same instant in UTC; a `since` carrying sub-millisecond ticks that the write path truncates; empty results; documents written before a field existed (they match `= null` and sort last under `OrderByDescending` in both forms); and string comparisons, which go through LiteDB's collation and are case-**insensitive** in both forms — unchanged by the conversion, but worth knowing about an idempotency key and a project path.
- **Two rewrites were not mechanical, because `[BsonId]` members do not keep their C# name.** LiteDB stores a `[BsonId]` property as `_id`, and the LINQ visitor resolved it there too, so `LiteDbUserKnowledgeLogStore.GetByIdAsync` became `FindOne("$._id = @0 AND $.DeletedAt = null", id)`. Spelled `"$.Id"` it would have compiled, run, thrown nothing, and matched **no document at all** — `GetByIdAsync` returning null for every id, silently. And `LiteDbPipelineRunStore`'s `EnsureIndex(x => x.RunId, unique: true)` was **deleted rather than rewritten**: `RunId` is the `[BsonId]`, so that call resolved onto the unique `_id` index the collection already maintains and created nothing. `EnsureIndex(nameof(...RunId))` would not have been the same call — it builds a second index over `$.RunId`, a path no stored document has, with `unique: false`, discarding the uniqueness the line was asking for. `_id` enforces it, as it always did; a duplicate `RunId` is still refused.
- **An index is no longer declared from a read path** (`LiteDbPatternProcessedStore.IsProcessedAsync`, `LiteDbDataDecisionAuditLog.GetRecent`); the write path declares it once. **Behaviour change:** a process that only ever READS a database that has never been written no longer creates that index. Correctness is unaffected — LiteDB falls back to a full scan — but a check that inspected `$indexes` after a read-only sequence would see a different answer.
- **Not closed, and not introduced here: two further races on the same half-built `EntityMapper` that no call site can avoid.** The same LiteDB 5.0.21 defect also surfaces as `InvalidOperationException("Collection was modified; enumeration operation may not execute.")` out of `BsonMapper.SerializeObject` (under `LiteCollection.Insert`) and out of `EntityMapper.get_Id` (under `LiteDatabase.GetCollection<T>`). Those are inside LiteDB's own document conversion and collection lookup — every caller reaches them and no call-site spelling avoids them — and they were already firing underneath the `NotSupportedException` before this change. Measured post-fix over 60 rounds × 8 threads, six runs per framework: 2–5 occurrences per 480 racing writes on net8.0, 0–1 on net10.0, against zero `NotSupportedException`. **They can also corrupt rather than throw**: a document serialized from a half-built mapper is written with fields missing. Closing them needs the first touch of each document type serialized process-wide, which is a different mechanism from the one this change applies. **Since closed, in the same Unreleased cycle — see the warm-up entries above**, which also name a fourth site on the read path and measure the silent corruption at roughly a hundred times the throw rate.
- **`LiteDbMapperConcurrencyTests`** (9 stores), **`LiteDbDataDecisionAuditLogMapperConcurrencyTests`** and **`LiteDbMeshTaskRegistryMapperConcurrencyTests`** pin the fix. Each resets `BsonMapper.Global` before every round, because the race only exists while a document type is cold and a test that ran after another class warmed the type would pin nothing — which is why they sit in collections that run alone. Ten rounds, not one: against the pre-fix code a single round passed five runs out of five from inside the test host while a console harness doing the identical race failed 18 of 20, and at ten rounds the tests fail every time the LINQ `EnsureIndex` is put back. **A tenth case in `LiteDbMapperConcurrencyTests` races threads that only READ**, because every other case writes first and that write builds the mapper before its own read — so with only those nine, restoring the LINQ `Where`/`OrderBy` in a query left the suite green. It seeds each thread's database file, resets the mapper, and then races `QueryAsync` alone, which is also the shape `SelfImprovementLoop` runs in: reading a history another process wrote. One store carries it; the mapper it races is the single process-wide one behind all nine converted queries. They tolerated the two remaining races above by exception type plus a LiteDB frame; **that tolerance is gone** now the warm-up removes what it was excusing, and the suites additionally assert on what reached disk.
- **Running `Ashlar.Tests.Infrastructure` no longer leaves `docs/bricks/unknown.md` in the checkout (#580).** `DocumentationUpdater` writes promoted-adaptation documentation beneath an injected root, and its own doc comment already said tests must pass a temporary one — but the container registration was `AddSingleton<IDocumentationUpdater, DocumentationUpdater>()`, and a string is not a resolvable service, so DI could only ever select the two-argument constructor: the repository root, in every container, test containers included. `AddSelfContextInfrastructure` now takes `docsRoot` beside `patternStorePath` and registers the updater through a factory that passes it; null keeps the dogfooding default. **The four dogfood/adaptation test classes that build that container now pass their temp directory, but they were never the writer** — none of them resolves the updater. Measured in the devtest container on a clean clone, the file was written by `ashlar improve --yes --skip-regression` run as a **child process** of the CLI E2E tests (`Phases14CliE2ETests`, `FullPipelineE2ETests`), which composes its own container inside `ImproveCommand` and promotes a fix to a file (`EmptyCatch.cs`) that maps to no brick, hence `unknown`. A C# parameter cannot reach that process, so the root now also resolves through a new **`ASHLAR_DOCS_ROOT`** environment variable (absolute, or relative to the repo/app root — the same shape as `ASHLAR_STATE_DIR`), which `E2ETestBase` sets to the test's temp directory for **every** CLI invocation, dry runs included, so the next command that learns to promote cannot reintroduce the leak. An explicit `docsRoot` still wins over the variable. Before: a full `Ashlar.Tests.Infrastructure` run under the CI filter left `?? docs/bricks/unknown.md` in `git status`; after: the tree is clean. A new `SelfContextDocsRootIsolationTests` drives the exact composition the four classes use through a promotion and asserts the document lands under the injected root and nothing appears under the repository's `docs/bricks/`.
- **Local embeddings were reseeded on every process launch, so a persisted RAG index was never comparable to the queries a later process made against it.** Both local embedding generators derived their per-token value from a randomized string hash: `TokenEmbeddingGenerator` seeded its per-token PRNG with `StringComparer.OrdinalIgnoreCase.GetHashCode(token)`, and the MEAI-shaped `TokenHashEmbeddingGenerator` chose its bucket with `token.ToLowerInvariant().GetHashCode()`. .NET randomizes string hashing per process (Marvin, per-process seed), so the "deterministic" both classes' doc comments promised only ever meant "stable until this process exits" — every launch drew a fresh, unrelated vector basis. Measured in the devtest container, five launches of the same binary put the token `wolverine` in buckets 14, 34, 32, 43 and 62, and gave `rag` five entirely different vectors. Both now hash with FNV-1a 32-bit over the UTF-8 bytes of the lower-invariant token, whose value is fixed by the algorithm's constants; the vector shape, dimension, normalization, and public API are unchanged. The visible symptom was a rare CI failure — `KnowledgeBaseIndexerTests.IndexDocumentsAsync_IndexesFile_AndSearchFindsIt` indexed a document, then searched for a word in that document with `minScore` 0.0 and found nothing, because the cosine between two independently-random vectors is itself random and sometimes fell below zero: replaying that exact scenario as 1000 separate process launches produced 999 distinct scores, 3 of them negative. That score is now the constant 0.3696.
- **Behaviour change for anyone who persisted embeddings.** Vectors already written to a `SqliteVectorStore` database were produced under some earlier process's hash seed. They were already meaningless to every process but the one that wrote them, and they are meaningless under the new hash as well — nothing can recover them, because the basis that produced them left with the process that chose it. **Such a database must be re-indexed from source documents.** No shipped composition registers `SqliteVectorStore` (the DI default is `InMemoryVectorStore` and `AddBackgroundAgentsRAG` never wires the SQLite one), so no configuration Ashlar ships today is holding data this invalidates; `RAGConfig.VectorStoreProvider` already advertises `sqlite`, which is why this is stated rather than left to be discovered.
- **A stale vector of the wrong dimension is now skipped by `SearchAsync` instead of being returned as a hit — in both vector stores.** `VectorMath.CosineSimilarity` returns 0 when the two vectors differ in length, and both searches admitted every candidate scoring at or above `minScore` — so at the common `minScore` of 0.0, a row left behind by a differently-dimensioned generator came back as a score-0.0 result rather than being ignored. `SqliteVectorStore` drops rows whose blob length does not match the query's dimension before scoring; `InMemoryVectorStore` — which is the DI default, and so the store this actually affects at runtime — drops documents whose embedding length does not match. Each store has a test that fails if its guard is removed. **Scope:** this is a *dimension* check, not a staleness check. A pre-fix row written at the shipped default dimension (`AshlarDefaults.EmbeddingDefaultDimension`, 64) has the right length and still passes it, scoring as noise; that case is not detectable from the blob and is why the re-index above is stated as a requirement rather than handled automatically.
- **`TokenHashEmbeddingGenerator` can no longer throw `OverflowException` while embedding.** Its bucket index was `Math.Abs(hash) % dimensions`, and `Math.Abs(int.MinValue)` throws; the replacement takes an unsigned modulo of the unsigned hash, so every index is in range by construction.
- **Test ownership** registers `products/tests/Ashlar.Tests.Products` (cert-gate convention test) and records `products-gate` as the runner for the `DistributedContractTests` subset of `Ashlar.Tests.Contracts`. Product tests themselves execute in **`products-gate`**, not cert-gate.
- **UAT tier 9** experimental-not-promised no longer treats English phrases such as "the class name" as a type called `name`.
- **Distributed contracts** factories reject undefined enums, malformed digests, non-positive duration, and succeeded evidence without a hash.
- **SecureWorkstation composition** cannot be weakened by a later `configure` callback (profile and `TrustEnabled` are re-asserted). MCP client, A2A, and MCP server validators honor the profile `AddAshlar` recorded (`NoteResolved`), not only `ASHLAR_DEPLOYMENT_PROFILE`.
- **Cluster scheduler** is idempotent on the same envelope id + hash and refuses a conflicting hash (`TryAdd`).
- **ashlar-cloud** records reject blank ids / non-positive quotas, and the dependency-boundary gate forbids cloud → `src/` or `commercial/` references.

- **Two CI lanes that ran nothing now run on every pull request.** A previous change repaired two test filters that matched zero tests — but the *steps* invoking them were `if: github.event_name == 'workflow_dispatch' && …`, and `pull_request` is the only automatic trigger either workflow has, so the vacuous pass simply moved from the filter to the step condition. Application Tier B (the CLI suite, 207 tests, ~20s) and Security Tier C (the package-admission and untrusted-output suites, 61 tests, ~4s) now use the `github.event_name != 'workflow_dispatch' || …` form their sibling tiers already used; every step's condition was evaluated against a `pull_request` context to confirm the selection, and the dispatch tier choices still resolve as before. Security Gate's `paths:` were also widened to the CLI directories Tier C actually asserts on — a correct step condition never fires if no path change starts the workflow. **`TrustCommandTests` now has an automatic runner** as well: it is a `UnitTestBase` suite reachable only through the `UnitTestBridgeTests` theory, one row of which hangs, so a comment declared it un-runnable — but a single row can be selected by narrowing on `DisplayName`, exactly as the composition/mesh gate already does, and it terminates in 453 ms.
- **`ashlar pkg pull --from` no longer mangles a URL into a path and then reports the operator's own store as missing.** `--from` was a `DirectoryInfo`, so System.CommandLine coerced whatever was typed — `file:///srv/mesh`, `http://peer:8080/store`, `ftp://…` — into a directory name that then "does not exist", which reads as the store having vanished rather than as the wrong kind of argument. It is a string now, resolved before use: a **`file://` URL is accepted** and resolves to the directory it names (the shape a sync client or a file manager's "copy location" hands an operator); `http`/`https` is refused with a pointer to `ASHLAR_MESH_PEERS`, which is where HTTP pull actually lives; any other scheme is refused with the scheme named back; and an empty `--from` is a refusal instead of the unhandled exception `new DirectoryInfo("")` threw. A directory whose *name* merely looks like URL syntax (`store%20v1#2`) is still passed through untouched — the scheme test reads the raw token, because on Unix `Uri` parses an ordinary rooted path as an absolute `file:` URI and routing those through `LocalPath` would percent-decode and truncate real store names, losing a live store to fix a cosmetic one.
- **`ashlar doctor --format-json` now emits the JSON report** instead of parsing the global flag and dropping it. `doctor` spells its own switch `--json`; `--format-json` is the CLI-wide flag and is global, so it parsed here and was silently ignored, handing a caller who was piping stdout into a parser eight lines of prose. Both spellings now reach the report that already existed.
- Records that named the wrong runner or gate: `ci/test-ownership.tsv`, the SPEC-006 conformance paragraph, the May readiness sign-off sheets (each PASS now annotated with its evidence), two docs that placed `MeshTaskExecutionServiceTests` wrongly, and the release checklist, which pointed nuget.org Trusted Publishing at `release.yml` instead of `reusable-release-nuget.yml`.
- `Ashlar.Brick.Contracts`: the 18 public generative-profile port types in `Ashlar.Core.Domain.Bricks.Ports` (public since 0.1.0) are now recorded in `PublicAPI.Shipped.txt` and covered by the stable-tier compatibility promise; a file-wide `#pragma warning disable RS0016` had excluded them from public-API tracking. No API change.

### Security

- **A package could forge its own `× REFUSED` row into a green `✓ ADMITTED` one through a field nobody had treated as sender-chosen: its `formatVersion`.** That field is a `required` JSON string whose value is whatever the file says, it has no length cap, and `ExtensionPackaging.TryOpen` compares it **first** — before the seal, before the record signature, before the sealer/admitter binding — then quotes it into the refusal. So the bytes reaching the terminal had been verified by nothing at all. A `formatVersion` of `ashpkg/v1` + CR + an SGR-green counterfeit returns the cursor to column zero and repaints the refusal as an admission **carrying a sealer fingerprint**, which is precisely the one part of a row the sender is not supposed to be able to choose; a trailing SGR 8 conceals the `'; expected 'ashpkg/v1'.` tail that would give it away. Every `pkg` verb was affected — `show`, `import` and `publish` on stderr, and `pull`'s `× REFUSED` row, whose **left** half (the filename) an earlier change escaped while leaving the **right** half (this reason) raw. All six sinks now go through the shared escaper, as does `pull`'s `× REJECTED` row and `import`'s `× REFUSED — …`. Earlier reviews cleared this sink three times because they tested **malformed** JSON, where `System.Text.Json` hex-escapes control bytes into its own syntax-error text; a document that *parses* and carries the escapes inside a string bypasses that entirely. The same escaping now also covers the other sender-chosen text those reasons quote — a package's declared file paths and the signed-claim mismatch messages.
- **Sender-chosen text on a refusal line is now length-bounded as well as escaped** (2,000 characters, then an explicit `… [truncated: N characters, limit 2,000]`). Escaping is one-for-one, so it makes a hostile string safe without making it shorter: with `formatVersion` uncapped under the 16 MiB document ceiling, a sender could still choose how many characters the operator's terminal had to render and scroll the row naming the refused file — and every row before it — out of the scrollback.
- **The mesh serve daemon was a sixth `.ashpkg` read path that never went through the bounded read, and on it the gap was an arbitrary file read.** `GET /mesh/v1/pkg/{file}` and the `GET /mesh/v1/index` listing both gated on `FileInfo.Length` and then handed the path to `Results.File`. A file name is validated against a traversal-free pattern and the resolved path is checked for containment — but `Path.GetFullPath` does not resolve symlinks, so a link planted in the published directory satisfies both while pointing anywhere on the host. Measured against the real serve path: `ln -s /etc/passwd d-secret.ashpkg` returned `/etc/passwd`; `ln -s <a 40 MiB file> linked-big.ashpkg` was advertised at **23 bytes** (the length of its target's *path string*) and served at 41,943,040 — ten times the documented 4 MiB ceiling; and one `GET` on a planted FIFO blocked inside `open(2)` in Kestrel's `SendFileAsync`, which a client disconnect cannot unblock, so 105 concurrent requests (the connection limit is 100) wedged the node until `hello` and `index` stopped answering. Both sites now open through the same primitive the CLI verbs use: it refuses a `LinkTarget` without following it, refuses anything not seekable / not `FILE_TYPE_DISK`, opens without ever blocking, and takes the length **off the opened handle** — so the bytes advertised, the bytes bounded, and the bytes served are the same bytes. A refusal is a 404 and never its reason, since this is the one caller whose output goes to a stranger. Serving is still opt-in (`ASHLAR_MESH_SERVE_PORT`), but the published directory is not a private staging area: `ASHLAR_MESH_AUTOSHARE` writes admitted packages into it unattended and it is often a synced folder, so "everything offered is already sealed" described what the node *put* there, not what is there. Issue #488. **The primitive moved** from a private type inside `PkgCommand` to `Ashlar.CLI/Packaging/SafePackageRead.cs` — same behaviour, same refusal wording, now findable by the next path that needs it. With this, the read ceiling claim below covers all six paths: `import`, `show`, `publish`, `pull`, the auto-pull daemon's folder pass, and mesh serve.

- **The `.ashpkg` read ceiling is enforced on every path that reads one — all six of them, mesh serve included (see above; that path was missed until #488), and it is a bounded READ rather than a size check.** Before this, only `pkg import` and `pkg show` consulted a ceiling at all — `pkg publish` and `pkg pull` read the file with `File.ReadAllText` and no bound — and the ceiling they did consult was `FileInfo.Length`, which is not a ceiling: it reports **0** for a FIFO, a Unix socket, and a character device such as `/dev/zero`, and for a **symlink** it reports the length of the target's *path string*, so `ln -s <a 400 MiB file> x.ashpkg` measured about twenty bytes and walked straight past the limit. All four verbs (`import`, `show`, `publish`, `pull`), the mesh auto-pull daemon, and the mesh SERVE endpoints now go through one primitive: a non-blocking open (so a planted FIFO cannot wedge a pull), a refusal for anything that is not a regular file, and a cap enforced on the bytes as they arrive rather than inferred from metadata. **The two bounds are different numbers, and the primitive takes whichever its caller passes.** The four `pkg` verbs pass **16 MiB**, which is `ExtensionPackaging`'s own parse ceiling; the daemon's local folder pass passes **`MeshWire.MaxPackageBytes`, 4 MiB** — the same bound it already applied to a package arriving over HTTP, so a peer cannot make a node buffer more locally than it may over the wire. Either way an oversized or endless file is a refused row in milliseconds instead of an `OutOfMemoryException` or a permanent hang. **Breaking:** a `.ashpkg` larger than 16 MiB that `publish` or `pull` previously accepted is now refused, exit 65. The daemon's 4 MiB is unchanged in value; what changed is that it is now enforced during the read and inside the per-file guard, where the `FileInfo.Length` check it replaces sat outside and took the whole unattended pass down with it.
- **A symlinked `.ashpkg` is refused outright** — fail-closed, and **breaking** for anyone who links packages into a mesh store. The link is not followed, because following it *is* the bypass. The refusal names the way out: point the path argument or `--from` at the directory the package really lives in, or copy the file into the store rather than linking it. This applies to the `.ashpkg` **file** only — a store **directory** that is itself a symlink still works.
- **One planted file can no longer deny every package behind it in a `pkg pull`.** A mesh store is a plain synced directory, so anyone who can write to the share can drop a file into it. Every per-row failure — the read, the gate submission (which sat outside the guard and still aborted the whole pass, e.g. when the receiving project's `.ashlar` cannot be created), and the row rendering — is now a `REFUSED` row that increments the counter and lets the pass continue. A refusal never becomes a silent skip: the pass still exits 65 and the summary names the count. A cancelled pass still cancels.
- **Sender-chosen text in every `.ashpkg` read refusal is escaped before it reaches the terminal.** Two parts of those lines are chosen by whoever wrote to the share and not by the operator: the **filename** — which is also what a `× REFUSED` row falls back to when the package did not parse and there is no summary to print — and the **symlink target** quoted inside the refusal, which reaches the operator even when every character they typed was honest (`pkg import store/x.ashpkg`, on a link someone planted). A bare CR, LF, or ANSI/OSC escape in either could repaint the line into a counterfeit `✓ ADMITTED … sealed by <a fingerprint the operator trusts>`, defeating the sealer fingerprint — the one part of a row a sender cannot choose. C0 and C1 controls (including U+009B, a CSI with no ESC in front of it), DEL, and bidi overrides are now replaced with U+FFFD, on every `pkg pull` refusal row and on the `import` / `show` / `publish` refusals written to stderr; a legitimate non-ASCII package name passes through byte-identical. The pre-existing sites that print a **verified** package's summary, `proposedBy`, or a course detail on the success paths are unchanged and tracked in #483; the escaping helper is shared so that issue can reuse it.
- **The commercial Fleet.Host no longer serves Swagger outside Development.** It served the OpenAPI document (`/swagger/v1/swagger.json` and `.yaml`) and the UI under `/swagger`, unauthenticated, in every environment, including the `Dockerfile.fleet-host` image in its default `Production` environment. Opt in with `Ashlar__Api__EnableSwagger=true`, as on Ashlar.API. Starting an image with `ASPNETCORE_ENVIRONMENT=Testing` still serves it, through the `appsettings.Testing.json` it inherits from Ashlar.API (`docs/DEPLOYMENT.md`).
- **`OutputPathSandboxed` no longer approves an output path that merely shares its `OutputRoot`'s name as a prefix** (`<root>-evil`, `<root>x`, `<root>.dll`), and it refuses a non-string `output` argument instead of throwing. On Linux, `OutputPathSandboxed`, `PathAllowlist`'s absolute-path check and `WorkspacePathPolicy` now compare case-sensitively. Containment is one public helper, `Ashlar.Abstractions.Paths.PathContainment` (`IsWithin`, `IsStrictlyWithin`, `PlatformComparison`).
- **Missing sensitivity data fails closed.** An omitted or unrecognised caller clearance is the floor (Public); an unlabelled record is readable only at the top clearance; the `rag:search` audit records the clearance actually applied (`caller_tier`, `caller_tier_basis`). Tool calls from an agent the exfiltration policy cannot identify, or that has no policy, are held to the most restrictive policy; `ashlar self-extend`, whose snapshot agent id is not a registered agent, is therefore refused the LLM, web-search and export tool ids (its repo.fs, dotnet and forge tools are unaffected). With `ASHLAR_TRUST_ENABLED=1`, `ashlar improve` now blocks a prompt carrying PII and redacts filterable PII; its sanitizer had no content filter and passed every prompt through. The CLI and library effects are under Changed.
- **An agent config with no `ExfiltrationPolicy` section now gets the restrictions its `MaxDataSensitivity` implies.** The derivation never fired, so a TopSecret agent ran with every Block flag false. Confidential blocks external LLMs and network exports, Secret also web search, and TopSecret also requires local-only; Public and Internal get no flags, so no shipped example config changes. **This loosens one bound:** the derived `MaxAllowedLevel` rises from the accidental default `Public` to the agent's `MaxDataSensitivity`, and that value bounds the levels a machine-spawned child may carry, so a child of such a parent at Internal or above may now carry levels up to the parent's own (before: refused above Public). The child must still match the derived Block flags, and its own `MaxDataSensitivity` is still capped at the parent's. An agent the binder cannot read is still left out, and is now logged as a warning naming its configuration path.

## [0.1.2] - 2026-09-04

**Ashlar v0.1.2 — compile-authority.** A certificate names the bytes the certifier compiled and fenced. Disk certify and generate→certify mint `gate-emitted-artifact`. Production hot-swap and self-extend admission use `CertificationVerifyOptions.Strict`; hot-swap binds judged PE when the supplied image matches that input.

The 2-arg `Verify(record, source)` helper remains HMAC-era for callers that opt into it. Strict without artifact bytes still checks input kinds, not fence/identity hashes.

### Added

- **Compile-authority fences (certificate means the bytes).** The certifier no longer `dotnet build`s author projects. It compiles the candidate itself (`GateEmittedArtifactCompiler`) under closed-world `BrickCompileOptions` (C# 12, no unsafe, Release), discovers types from PE metadata, allowlist-fences the IL (`allowlist-v3`: signatures, `ldtoken`, P/Invoke, `calli`, module initializers), activates those bytes, and binds `gate-emitted-artifact` / `compile-options` / `il-import-fence` / `certifier-identity` into the signed record. Exporters write `gate-emitted-brick.dll`. `CertificationVerifyOptions.Strict` requires the artifact.
- **Adversarial corpus** at `tests/adversarial-corpus/` replayed by `AdversarialCorpusTests` (cert-gate). Living-oracle: an intentional verdict change updates `expect.json` in the same commit.
- **Certifier-boundary inventory** (`ci/certifier-boundary-inventory.tsv`) — shrink-only freeze of Load/CreateInstance sites in `Ashlar.Infrastructure.Certification*`.
- **C6 published-version lint** — docs that name a nuget.org pin key off `ci/published-version`, never `VERSION`.

### Fixed

- **Windows certification-record replace.** Concurrent `FileCertificationRecordStore.Save` calls for the same brick no longer throw `UnauthorizedAccessException` when Windows refuses `MoveFileEx` replace-existing; the store retries the staged move so a save in flight cannot fail another. The previous verdict stays on disk until a retry lands.
- **Hot-swap fallback test** sets `ASHLAR_ALLOW_MOCK=1` so kernel-coverage exercises the documented echo fallback instead of the fail-closed `ModelUnavailableException`.
- **`Ashlar.CertifyBrick` load/fence refusals** write a signed FAIL record (`LoadRefusalRecord`) instead of exiting with no file. A missing record reads as uncertified; a refuse must be evidence.
- **`CleanArtifactsTool`** no longer null-derefs when the cleanup service returns nothing (Windows readiness used a Unix snapshot path that missed the mock).
- **Mesh TLS tests** export the RSA key PEM at creation time so macOS Security.framework is not asked to re-export a PFX-loaded key. Production `LoadCertWithKey` stays on the persistent PKCS#12 path SChannel accepts (no `EphemeralKeySet`).
- **Autonomy loop start test** waits for the start log instead of a 50ms delay, so a loaded macOS runner cannot `StopAsync` before `ExecuteAsync` logs the enforced hold.
- **Background agent service tests** stop through `StopAsync` after observing `StartAllAsync`, instead of canceling the token passed to `StartAsync` (that token is linked into `ExecuteAsync` and raced a short delay on Windows).
- **Production Readiness Gate v1** CLI checks expect the unconfigured default pipeline adapter to fail closed. They no longer require fabricated `pipeline run` success.
- **Docs link check** retries once when `lychee-action` fails to download its binary (GitHub Releases SSL connect error 35), so an install flake is not reported as a broken doc link.
- **macOS NCR routing test** waits for the capability poller's VRAM snapshot instead of a 300ms delay, so a loaded runner cannot route to RunPod before local capacity is published.
- **Compose Ubuntu test image** retries `apt-get update` on Hash Sum mismatch so a mirror flake is not reported as a product failure.
- **Certification gate binds judged PE.** When `EmittedArtifact` is set, the gate inspects and activates those bytes and witnesses the resulting instance. `CertifiedBrickActivator` inspects before `Assembly.Load`.
- **`ci verify` / `release preflight` / `test-multi-env` / `runtime execute` children** run under `TimedProcess.OperatorCommandTimeout` (2h) with process-tree kill. Docker API `WaitContainer` is capped at 30 minutes.
- **Consumer verify binds judged bytes.** Hot-swap and self-extend admission use `CertificationVerifyOptions.Strict`. When hot-swap is given a PE whose hash matches `gate-emitted-artifact`, it uses the artifact-bytes `Verify` overload. HMAC-era records without that input are refused at those hosts.

### Changed

- **IL import fence is an allowlist**, not a `System.*` denylist. Round-10 attacks (reflective `Environment.Exit`, reading `ASHLAR_CERT_DEV_HMAC_KEY`, `AppDomain`/`AssemblyLoadContext`, filesystem writes) and round-11 attacks (P/Invoke with no IL body, `[ModuleInitializer]`, `typeof(System.IO.File)` / `ldtoken`, extra author `.cs` files) are corpus fixtures. Round-12 adds `Thread`/`ThreadPool` and `localloc` (stackalloc). Round-13 closes remaining fire-and-forget: `Timer`/`PeriodicTimer`, `Task.Run`/`Task.Start`/`TaskFactory.StartNew`, `async void`, and `CancellationTokenSource.CancelAfter`.
- **Hot-swap loads a supplied PE only when its SHA-256 matches `gate-emitted-artifact`.** A mismatched or HMAC-era unbound image is rematerialized from wrapped source, never loaded.
- **Generate→certify** compiles with `GateEmittedArtifactCompiler`, activates through `CertifiedBrickActivator`, and mints `gate-emitted-artifact` / `execution-mode=gate-emitted` the same way the disk loader does.
- **Stable public API promoted.** Unshipped symbols in the stable-tier `PublicAPI.*.txt` files moved to `Shipped.txt` for the v0.1.2 promise.
- **Compile-options parity.** Mutants (`RoslynCodeAnalysisService`), the analyzer fence, hot-swap rematerialize, and the in-session MSBuild project all use `BrickCompileOptions`. The autonomy harness activates the gate-emitted artifact and passes those bytes into the first swap.
- **Release Manager extracted** to [github.com/IanFrelinger/ashlar-release-manager](https://github.com/IanFrelinger/ashlar-release-manager) — the first out-of-tree consumer of the published packages (CI restores from nuget.org only; smoke-verified: all four deterministic agents register, run, and drain). Completes the graduation→extraction path LICENSING.md promised. `consumer-template/` refreshed to `0.1.1` and no longer claims the packages are unpublished.

## [0.1.1] - 2026-09-01

**Ashlar v0.1.1 — "the slimmed keep."** The first release published to nuget.org (Trusted Publishing/OIDC, with SPDX SBOMs). Between 0.1.0 and this tag the repository was cut down to Ashlar's native responsibilities, the open-core boundary gained enforceable covenants and in-force commercial terms, and the documentation was audited against source end to end (PRs #445–#448).

### Removed

- **Native-responsibility slim: the monorepo now carries the runtime, not the verticals.** A six-area audit classified every piece of the tree against Ashlar's native responsibilities (kernel + trust surfaces, runtime/SDK/hosting, interface surfaces, federation + the commercial fleet-governance tier, and distribution for the above). Removed as verticals riding along (~670 files, all preserved intact on branch `archive/verticals-2026-08-31` for extraction to their own repos): the entire `applications/` product layer (physical-atom certification, provenance graph, six spatial/AR projects), the game vertical (nine `commercial/` GameDirector/GameDomain projects, `apps/game-director`, `apps/ashlar-forge`, game data, compose files, engine-bridge and forge/portal/aesthetic docs), the Unity dev vertical inside the CLI (`ashlar unity-dev`, its nine handlers, twelve constraint records, and ~1,300 lines of tests), `_handoff/game-layer`, vertical demo tools and samples, the orphaned `ValidationUtilities` and `src/Ashlar.API` stub, and stale working docs (`docs/planning`, `docs/cleanup`, promotion residue). Coupled edits: solutions, `ci/test-ownership.tsv`, path-scoped workflows and gates, `LICENSING.md` (Tier 3 is now empty in-repo; the evaluation grant scope shrank to `commercial/`; no open code moved behind a paywall — covenant 2 untouched), `ProjectTiers.md`, `OpenCoreBoundary.md` (which also gains a tracked follow-up for the game/spatial vocabulary still compiled into core: `Core.Application/Environments/**`, `ModelBackedMaterialIntelligenceService`, `QuestPdfWorkflowExporter`, the `/api/director` naming). `apps/release-manager` and `apps/runtime-studio` stay until their planned extractions land. A stale `GameDirector.Mcp` reference in `Fleet.Host` was severed in passing.

### Changed

- **Licensing: the open-core boundary now has teeth.** `LICENSING.md` gains seven published **covenants** (verify-free-forever, one-way ratchet, architectural walls, buyer-based placement, no commercial trust exceptions, no telemetry in open packages, data freedom). The evaluation grant for commercial sources is **in force** (it was a draft marked "needs owner sign-off"), all 19 remaining `COMMERCIAL-LICENSE.md` files replace "Commercial terms TBD" with real terms (evaluation grant, commercial contact, lapsed-license degrades-to-read-only commitment), and `apps/release-manager` + `apps/runtime-studio` **graduate commercial → open** — the ratchet exercised in its trust-building direction, resolving the Tier 3 listing that contradicted the headline "single-node + inspectable = open" rule.

## [0.1.0] - 2026-08-30

**Ashlar v0.1.0 — "the refusing node."** The first tagged release: a governed, self-extending, single-node runtime, published as `ghcr.io/ianfrelinger/nexo-cli:0.1.0` (multi-arch; `deploy/node.yml` pins its digest). The baseline below was backfilled on 2026-08-16 from `git log e6682152..master` (this file's first commit, 2026-08-13, through PR #337); the release-cycle work — Phases 2–3, packaging, autonomy A0–A5, arming, and federation F1–F4 — is listed first under **### Added**. PR numbers are given where a change landed as one PR.

### Added

**The refusing node (Phases 2–3): write floor + trust root**

- **Phase 2 — the write floor.** `ForgeApplier` / `MediatedWritePath` refuse any mediated write to the project contract, the operator policy, anything under `.ashlar/`, or a build-executed file — normalized so no spelling (`./ashlar.policy.yaml`, `a/../.ashlar/x`, leaf symlinks) slips the denylist; an opt-in writable allowlist; 60-case `ForgeApplierGovernanceTests` on cert-gate (#425). One shared write floor across local self-extend, package import, and mesh adopt, closing a mesh-adopt RCE (#426, #427).
- **Phase 3 — the refusal.** A node refuses a `.ashpkg` sealed by a signer it does not trust, before anything is parked. The trust root is `selfExtend.trustedSigners` (portable, in policy) ∪ the operator's local peers keychain (`ashlar keys trust` / `untrust` / `peers`) ∪ self-trust; an empty trust set refuses everything, fail-closed (#428).

**Certified extension packages**

- `.ashpkg` sealed extension packages (Ed25519 seal + signed gate record); `ashlar pkg export` / `import` / `publish` / `pull` / `share`; `MeshStore` publish/resolve; the sealer fingerprint is printed on the pull path; opt-in auto-share of an admitted extension to a mesh folder (`ASHLAR_MESH_AUTOSHARE`) (#392, #393).

**Autonomy (A0–A5): the node extends itself, unattended**

- **A0 — honest model failure.** A missing or failing model backend now exits non-zero rather than silently echoing a canned answer and reporting success (`--allow-mock false`) (#430).
- **A1 — a reachable real model.** One env var (`ASHLAR_OLLAMA_BASE_URL`) reaches an Ollama model on both model paths; verified in containers (#431).
- **A2 — real executed-evidence courses.** An in-process Roslyn **build course** (no .NET SDK on the node) — a proposal that does not compile earns a failed course and is never admissible (#432).
- **A3 — unattended self-extension.** The daemon extender proposes on its own timer, armed and durable across a redeploy (`.docker/node-agents.json`, mode path on the state volume) (#433).
- **A4 — the safety envelope.** A transactional apply with a **post-apply canary + auto-rollback** (`RoslynPostApplyVerification`); the overnight audit `ashlar background-agent report`; and the emergency stop `ashlar background-agent disarm` (#434, #435).
- **A5 — cross-machine sharing.** A node auto-pulls trusted signed `.ashpkg` from a folder or peer and re-gates it through its own trust root (#436).

**Staged arming**

- `ashlar policy set self_extend <sealed|proposing|self-extending>` and `ashlar policy show` — the only supported post-`init` policy edit; it changes only the mode, preserves the rest, validates the result (won't arm without `gatesRequired`), and fails closed on a duplicate `mode` key or an unsupported key (#437).

**Federation (F1–F4): a hub-less peer mesh**

- **F1 + F2.** Nodes serve their signed packages over a Kestrel `/mesh/v1/hello|index|pkg` endpoint (`ASHLAR_MESH_SERVE_PORT`) and pull from peers (`ASHLAR_MESH_PEERS`) — every package re-gated through the receiver's own trust root and policy (#438).
- **F3.** Zero-config LAN discovery over multicast (`ASHLAR_MESH_DISCOVERY`, surfaced by `ashlar mesh lan`), and the `IPeerSource` strategy seam that lets discovery mechanisms swap without touching the pull or the gate (#439).
- **F4.** A Tailscale tailnet peer source for internet-wide P2P without a LAN (`ASHLAR_MESH_TAILNET`) (#440); TLS/mTLS serving for a private fleet, validated against the fleet CA and **fail-closed** on a half-specified cert config (#441).

**Node deployment, release, and lab**

- The deployable node: `deploy/node.yml` (digest-pinned, restart-durable, gate store on a durable volume), `.docker/node-entrypoint.sh` (boot-vs-CLI dispatch, first-run scaffold, clock floor), a `HEALTHCHECK` on the heartbeat, the `ashlar` host wrapper, and `scripts/node-update.sh` / `fleet-update.sh` (Phase 1, #419–#424).
- **v0.1.0 released** — `release.yml` cut the tag and published GHCR `nexo-cli:0.1.0` (multi-arch, smoke-tested) plus a draft GitHub Release with the `Ashlar.*` NuGet packages; `deploy/node.yml` re-pinned to the 0.1.0 digest (#428, #429).
- A reproducible on-machine release-readiness lab under `scripts/lab/` (#442).

<!-- Baseline (backfill through PR #337) -->


**Baseline platform (before 2026-08-13)**

- Kernel spine: `Core.Domain`/`Abstractions` contracts, `Core.Application` use cases and ports, orchestration (architect, agents, coordination), background agents (scheduler, RAG, observe loop), and infrastructure (provider factory, persistence, adaptation, execution routing).
- Trust path on the execution route: sanitization with PII/secret filters, policy gates, audit trails, and barrier identity.
- Execution targets: local-first (Ollama / ONNX / offline), opt-in cloud providers, and peer/mesh execution including RunPod.
- Entry surfaces: `Ashlar.CLI` (`ashlar`), `Ashlar.API` (HTTP + portal), and embedded hosting via `AddAshlar()` for NuGet consumers.
- Mesh/federation with gRPC transport and AWS ingress; four `apps/` host configurations.
- Distribution paths: NuGet packages, GHCR container images, and Docker Compose deployments.
- CI gate suite covering kernel build/test/coverage, compose, container images, dependency and layer boundaries, cross-platform tests, docs link checking, and release readiness.

**Contracts**

- Public API contract: `Microsoft.CodeAnalysis.PublicApiAnalyzers` on every stable-tier package (`Ashlar.Sdk`, `Ashlar.Client`, `Ashlar.Brick.Contracts`, `Ashlar.Authoring`, `Ashlar.Hosting.Bundle`) plus `Ashlar.Abstractions`; the autonomy (self-extension) surface is `[Experimental("ASHLAREXP001")]`; HTTP API versioning policy in `docs/api/versioning.md`; the v0.1.0 stability promise in `docs/SdkCompatibilityPolicy.md`.

**Trust loop / certification gate**

- Analyzer fence gate runs first in the brick gate chain; manifest-derived analyzer rules are enforced semantically at the gate; trust-loop analyzer catalog `ASHLAR0003`–`ASHLAR0009`; touch-set enforcement (`ASHLAR0013`/`ASHLAR0014`); generation-side analyzer fence validator (V3); diagnostic probes on gate failure (landed through #269).
- Certification records bind the artifact content hash into the signed payload; the summary is witnessable under a reserved key; analyzer-dead mutants count as kills; new coalesce-degrade mutation operator; mutation survivors carry the edit that produced them (#326).
- Adversarial validation campaigns for the analyzer half and the session half of the trust spec (#277, #278) and for unattended Tier-0 autonomy (#285).
- Ledger corrections: the S5 `semver-parse` survivor is an equivalent mutant — a gate soundness hole, not a weak witness (#325).

**Attested execution sessions**

- Sandboxed session runner with deadline-label reaper and TestKit fake; proposer confinement (one declaration derives tool allowlist and mounts); session attestation, certificate environment inputs, and provenance events (landed through #269).
- In-session candidate build (P3) and in-session witness/determinism/mutation execution (P5) — untrusted candidate code never runs in the harness process (#306).

**Autonomy loop (experimental, hold mode by default)**

- Objective intake (source trust, touch-sets, tier classifier), generation depth and recursion ceilings, judge growth and capability narrowing, swap-host tier gate, generation retention, no-build rollback, revocation chains, watch window with auto-rollback and quarantine, global pause / cadence floor / in-flight blocking / digest, ledger scan feeding the digest, host composition for the loop (landed through #269).
- Proposal-iteration harness (#290); LIVE model proposals at flight time with witness-blind prompts and committed recordings (#307).
- Standing loop over the objective store, hold-by-default (#312); tracked worked example under `samples/autonomy-objectives/` (#314).
- Repair channel: policy-projected, bounded repair feedback measured through the shipped path (#316); compile failures enter the repair channel; build repairs carry the whole objective; operator preamble with the brick API (#323).
- Dogfood campaigns 1 and 2 — five human-authored objectives, live in-loop proposer, then the same objectives across three proposer models (`-Models`, per-model dials) (#323, #324).
- Self-extend invariant D — cross-cycle extension ceilings; the last self-extend audit GAP closes (#321).
- `spikes/autonomy-first-flight/` — the flight runner (`-SessionBuild`, `-SessionExecute`, `-Proposed`, `-Live`, `-Sweep`, `-Models`) and its recordings; `spikes/README.md` documents every spike and which ledger rows cite it.

**Protocols**

- MCP server bridge over `ITool` with allowlists, argument overrides, policy gate, concurrency ceiling, audit, and a stdio host (#268); MCP client tool adapters over external MCP servers; A2A server core + client transport with scheme-dispatched remotes (#266); `Ashlar.API` wiring of `/api/mcp` and `/api/a2a/{agentId}` behind auth and rate limits (#269) with ProdStyle coverage and a CI gate (#270); compose stacks set both explicitly off (#289).

**Repository shape, docs, and brand**

- `applications/` layer for open products built on the core (physical-atom certification, provenance graph, spatial); `Ashlar.Kernel.sln` lists the spine only; the dependency-boundary gate forbids core → `applications/` references (#310).
- Compose stacks live under `deploy/compose/` (#262).
- Brand kit under `assets/brand/` with terminal style guide and console reference (#308); NuGet icon and README hero wired (#309).
- Community health files, `CHANGELOG.md`, README badges, and the branching policy in `CONTRIBUTING.md` (#261).
- Onboarding docs guard: backtick-quoted repo paths in README/docs/scripts/Makefile must exist; the meta-gate and hub deleted in `0bcc2718` restored and every dead reference fixed (#332).
- Authoring docs say what is not yet published (nothing on nuget.org), make `samples/hello-brick` the primary path, document the local feed, and pack the CLI on release (#333).
- `docs/TesterQuickstart.md` — one lane from clone to an audited job to the certification gate; README front door rewritten around auditable workflows / certified artifacts / your infrastructure, with a trust-loop section; `docs/DocsIndex.md` restructured; stale status docs marked historical.

### Changed

- net8.0 executables and test hosts roll forward onto the 9.x runtime (`RollForward=Major` in `Directory.Build.targets`), so an SDK-9-only machine runs the CLI/API without a separate .NET 8 runtime (#327).
- One Ollama resolution order across `ASHLAR_OLLAMA_*`, `Ashlar:Meai:*` / `Ashlar:NodeCapabilityRuntime:Ollama:*`, and legacy `OLLAMA_*` (#330).
- Compose defaults: repo mounts default to `../..` (the repo root) so `deploy/compose/` stacks see the repository; quickstart/Ollama/Neo4j publish on loopback; Neo4j password comes from the environment, not the file (#331).
- Docker images select the target framework with `-f`; `TARGETFRAMEWORK` no longer leaks into the MSBuild environment.
- Dependency bumps: `Microsoft.Extensions.*` 10.0.11 and MEAI 10.9.0 (#263), AWS Bedrock SDKs and CsCheck (#322), AWSSDK.DynamoDBv2 4.0.103.1 (#299), coverlet.collector 10.0.1 (#301), Avalonia (#295), `actions/checkout` v7 (#240), `actions/setup-dotnet` v6 (#242), `lycheeverse/lychee-action` 2.9.0 (#241).

### Fixed

- `ashlar trust` is registered on the root command again (dropped in #162) (#328).
- `Ashlar.API` defaults `RequireExplicitBarrier=false` and surfaces `BARRIER_CONTEXT_MISSING` instead of a silent `0 agent(s) executed`; exception text stays redacted outside Development in the orchestration summary (#329).
- Full Platform Readiness Gate green on `master`: skipped is not failed in `ashlar validate`, per-project target framework, templates and hidden trees skipped, cwd sink flake (#317); prebuilt CLI in the E2E smoke and the extender armed in the daemon-claim smoke (#318); NCR routing flip waited on instead of a fixed delay (#319); API image smoke probes `/health` instead of hanging 90 minutes (#320); the four remaining identifiable flakes fixed at the root, air-gapped refusal kept in the MCP/A2A gate filter (#335).
- `onboarding-quickstart-gate` YAML indentation (red since July) (#311); CLI built before Ops Tier E, mesh-lab typo, egress out of the coverage badge (#334).
- Pack graph: `Certification.Physical` dropped from the hosting pack graph and the `Hosting.Bundle` metapackage after the application split (#313); `Ashlar.Analyzers` packed as a runtime dependency of Infrastructure.
- Kernel-coverage-gate timeout hang nets sized so the gate is deterministic (#260).
- Flight runner: ASCII-only strings for PowerShell 5.1, comma-joined `-Models` token split, `\uXXXX` unescaped when extracting model proposals (#323, #324).
- Certification composition: `AddCertificationGate` takes and forwards `recordStorePath`, so the gate can be composed with a durable record store; the in-memory store and `CertificationRecordSigner` are registered with `TryAdd` so a default cannot displace an explicit choice, and an explicit path removes a default already registered. `AddCertificationInfrastructure(recordStorePath: path)` followed by `AddCertificationGate()` silently reverted the store to in-memory — fatal for the CLI, a fresh process per invocation, where nothing certified could then be admitted. Composition records remain in-memory only.

### Security

- Certification verification gains opt-in strictness (`CertificationVerifyOptions`), applied by both `CertificationTrustVerifier.Verify` and `CertificationRecordSigner.Verify`: a **minimum accepted schema version** (SPEC-006 S-5), a require-Ed25519 mode, and trusted-key pinning. Without the floor, the canonical payload lane is selected by the record's own `SchemaVersion` and the legacy lane leaves `Gate`, `GatesPassed`, `Inputs`, `Proposer`, `Attempts` and `Ed25519PublicKey` outside the signed bytes, so a stripped-and-downgraded record can claim to have passed gates it never ran under a recomputed HMAC. Every default reproduces prior behaviour, so this is a control an operator must switch on; see limitations 7 and 8 in `docs/certification-evidence.md`.

- Remote container-execution routes (`/api/execution/*`) are unmapped unless `Ashlar__Execution__ServeRemoteExecution=true` and are behind auth; the API refuses to start on `Lan`/`Tailnet`/`Public` exposure without built-in auth (escape hatch `Ashlar__Security__AllowUnauthenticatedNetworkExposure=true`); no shipped dev keys (#336).
- Session containers run with `--cap-drop ALL`, `--security-opt no-new-privileges`, `--pull never`, an image digest pin, and a read-only rootfs with declared scratch paths; applied containment is attested on the certificate (#337).
- MCP/A2A surfaces: `Enabled=false` defaults, empty allowlists, `ValidateOnStart`, hard refusal under `ASHLAR_DEPLOYMENT_PROFILE=airgapped`, all-verbs auth and per-IP rate limits on `/api/mcp` and `/api/a2a/*` (#268, #266, #269).
