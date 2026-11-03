# Dependency and image security inventory — 2026-11-03

The inventory is complete for the defined scopes below; **the deployment is not vulnerability-free or approved for production**. Container remediation remains open. Scanning is evidence collection, not penetration testing, exploitation proof, license clearance or a guarantee against undisclosed vulnerabilities.

## Results and scope

| Scope | Result | Evidence |
| --- | --- | --- |
| Solution NuGet, direct + transitive | No known vulnerabilities returned | [NuGet JSON](evidence/security-20261103/nuget-vulnerabilities.json) |
| Angular npm lockfile, including development dependencies | Zero reported vulnerabilities | [npm JSON](evidence/security-20261103/npm-vulnerabilities.json) |
| Old PDF verification tools | OSV returned 79 advisory IDs for pypdf 6.10.0 and 59 for Pillow 12.3.0; zxing-cpp 3.1.1 had zero | [Before query](evidence/security-20261103/python-query-before.json), [response](evidence/security-20261103/python-osv-before.json). Aliases overlap; these are not 138 distinct CVEs |
| Patched PDF verification tools | pypdf 6.21.4, Pillow 13.0.0, zxing-cpp 3.1.1: zero OSV advisory IDs | [After query/response](evidence/security-20261103/python-osv-after.json); actual bilingual PDFs and GIF verified |
| Eight deployed Linux images | 783 package/advisory occurrences, including 5 Critical and 152 High | [All findings CSV](evidence/security-20261103/image-findings.csv), [per-image summary](evidence/security-20261103/image-summary.json), [complete original reports ZIP](evidence/security-20261103/image-security-inventory.zip) |

Container scan: [run 41591071199](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41591071199), source **f0a2d561239d171897fcc5222c977c4466d7fa9d**, Linux x64, Trivy **0.76.1**, DB updated **2026-11-03 01:30:30 UTC**. Image IDs, package/license lists and full digests are in the retained reports; scanner metadata is [here](evidence/security-20261103/scanner.txt). API and worker share packages, so totals are occurrences across images, not distinct CVEs or exploitable application flaws.

| Image | Total | Critical | High | With a reported fixed version |
| --- | ---: | ---: | ---: | ---: |
| SQL Server 2022 CU27 Ubuntu 22.04 | 347 | 0 | 75 | 281 |
| Nginx 1.31.8 Alpine | 53 | 1 | 4 | 53 |
| OTEL Collector Contrib 0.153.0 | 76 | 3 | 35 | 76 |
| RabbitMQ 4.4.0 Alpine | 0 | 0 | 0 | 0 |
| Redis 8.10.3 Alpine | 0 | 0 | 0 | 0 |
| Built API | 46 | 0 | 0 | 0 |
| Built Angular SSR web | 235 | 1 | 38 | 20 |
| Built worker | 26 | 0 | 0 | 0 |

All severities and unfixed entries are retained. “Fixed version” is scanner metadata, not proof that a compatible upstream image already exists or that this checkout contains the fix. A successful workflow means the scanner completed; it deliberately does not turn known findings into a false clean result. [Trivy's detection and severity rules](https://trivy.dev/docs/latest/scanner/vulnerability/) explain vendor-specific coverage.

## Prioritized disposition

| Priority / owner role | Finding | Required action and acceptance |
| --- | --- | --- |
| P0 before Internet exposure — deployment maintainer | Nginx `brotli-libs` 1.2.0-r1: CVE-2026-111497, Critical, fixed version reported as 1.2.1-r0 | Select an upstream image containing the fix, pin its digest, rescan and rerun proxy/SignalR/Compose checks. No suppression or image change was made in this documentation milestone |
| P0 before production — observability maintainer | Collector `github.com/rabbitmq/amqp091-go` v1.11.0: CVE-2026-77405, CVE-2026-77408 and CVE-2026-77411, Critical; reported fix 1.13.0 | Update to a compatible collector build; inspect whether the implicated receiver is enabled and record applicability. The package's presence alone does not establish reachability; configuration/telemetry must still pass |
| P1 before release — web/runtime maintainer | Web `zlib1g` 1:1.2.13.dfsg-1: CVE-2023-45853, Critical, vendor status `will_not_fix`; 38 High occurrences also present | Investigate vendor applicability and migrate/rebuild the base where appropriate. An exception requires specific affected-code/reachability evidence and an expiry, not simply `--ignore-unfixed` |
| P1 before release — database/runtime maintainer | SQL image has 75 High occurrences; other fixed OS/library findings remain | Update supported upstream images and rehearse migration/restore. Do not mutate a running vendor SQL image blindly with package upgrades |
| P1 production blocker — workstation/deployment maintainer | Native Windows Redis 3.0.504 is archived and unsupported | Restrict to the existing loopback development setup; use supported Redis deployment. The clean Redis 8 image scan does not audit this Windows binary |
| Ongoing review — maintainers | API/worker lower-severity unfixed OS findings and future advisories | Retain the full report, periodically rerun before release, triage vendor changes and update exact pins; no scheduled automation was installed |
| Resolved in this milestone — PDF tooling | Vulnerable verification-package versions | Exact requirements updated, fresh E:-only environment created, OSV rechecked, native PDFs/GIF and Linux CI passed |

The CSV includes advisory IDs, affected packages, installed/fixed versions, vendor status and advisory URLs for every occurrence. Production blockers also include real-provider reconciliation/compensation, least-privilege SQL credentials, TLS and operational recovery/retention implementation. These are not waived by a green test run.

## Reproduce

```powershell
Set-Location E:\TicketFlow\repo
. E:\TicketFlow\work\env.ps1
dotnet restore --locked-mode
dotnet list TicketFlow.slnx package --vulnerable --include-transitive --format json
npm --prefix web audit --json
& E:\TicketFlow\tooling\pdf-verify-20261103\Scripts\python.exe scripts/audit/inventory.py --nuget-cache E:\TicketFlow\work\nuget --output E:\TicketFlow\work\dependency-inventory.json
& E:\TicketFlow\tooling\pdf-verify-20261103\Scripts\python.exe scripts/audit/python-advisories.py --output E:\TicketFlow\work\python-advisories.json
```

Run the manual **Dependency and image inventory** GitHub workflow for a complete build/scan. It enumerates Compose images instead of scanning only application manifests, verifies the downloaded scanner archive checksum and uploads original JSON/license/package reports. To regenerate the table/CSV after extracting that artifact on E:, run `scripts/audit/summarize-images.py <extracted-artifact-directory> <output-directory>`. An unavailable scanner/database is a failed audit, not zero findings.

Host Windows, SQL service binaries, old tool environments, bundled Poppler/Python, build-only SDK layers and independent GitHub runner tooling are outside the deployed-image scan. Lockfile inventory includes development/optional platform packages; it does not assert every one is shipped. Chromium and embedded components have scanner coverage limits; retain their upstream notices and matching Playwright version. Existing old environments were not silently rewritten; use the new `pdf-verify-20261103` environment for current local PDF verification.
