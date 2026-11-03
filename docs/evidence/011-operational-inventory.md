# Milestone 7 — dependency, architecture and operations evidence

Date: **2026-11-03**. Scope: document resolved dependencies/licenses and actual vulnerability findings, implemented patterns and system diagrams, operation/recovery and retention. This milestone does not implement all container fixes, automatic SQL cleanup, a real payment adapter or the next strict final review.

## Delivered

- [Dependencies and license exceptions](../DEPENDENCIES.md), with 178 unique solution NuGet package/version pairs, 650 npm lock entries and exact image/action/tool references.
- [Security inventory](../SECURITY_INVENTORY.md), with unfiltered original reports, package/version/fix/status CSV, scanner/database provenance and prioritized open remediation.
- [Architecture](../ARCHITECTURE.md): system/deployment, dependency direction, booking/payment/delivery sequence and logical data diagrams; implemented-pattern/problem/downside matrix linked to code and ADRs.
- [Operations](../OPERATIONS.md): start/stop verification, upgrades/rollback, backups/restore drills, secrets/logs/monitoring and incident routing.
- [Retention](../RETENTION.md): explicit existing behavior versus proposed policy, eligibility constraints for sessions/jobs/outbox/inbox/idempotency, safe batch/replay procedure and read-only diagnostics.
- Reproducible scripts in `scripts/audit`; manual image inventory workflow and Python advisory check in Verify. No scheduled task or destructive cleanup was installed.

## Verification and provenance

Tooling/security commit **f0a2d561239d171897fcc5222c977c4466d7fa9d** patched PDF verification packages and introduced the complete deployed-image scanner.

| Check | Result |
| --- | --- |
| [Verify 41591070584](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41591070584) | Passed with patched Python requirements; backend/frontend/browser/PDF/format/audit gates |
| [API contract 41591070659](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41591070659) | Passed |
| [Compose 41591070601](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41591070601) | Passed complete Linux stack and actual browser delivery/PDF workflow |
| [Image inventory 41591071199](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41591071199) | All eight images scanned; **783 occurrences, 5 Critical, 152 High**, not a clean-security gate |
| Native patched Python environment | Two actual bilingual PDFs passed embedded-font, page, text and decoded-QR checks; actual four-checkpoint race capture rendered successfully with Pillow 13 |
| Native SQL diagnostics | Read-only script executed successfully against TicketFlow_Local; [aggregate output](security-20261103/retention-status.txt), no deletion |
| NuGet/npm/OSV after patch | No known advisories returned for the audited package scopes; raw results retained |
| Documentation checks | Local links resolve; all four Mermaid diagrams parsed and rendered with Mermaid 11.17.2 in existing Chromium. A sequence-label delimiter found by rendering was corrected |

The image archive retains scanner-native package/license data and findings for all severities, including unfixed ones. `image-summary.json` records report SHA-256 and image identities; `image-findings.csv` retains each occurrence, not a deduplicated vulnerability count. These reports describe the f0a2d56 images, not host Windows or unknown future builds. Subsequent documentation/audit-script changes do not change application image sources or pins.

The completed documentation/audit-script commit **73abbad260f69fafcc4aac9403c72eb3acab7a5f** also passed [Verify 41592970133](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41592970133), including the new live OSV check, [API contract 41592970050](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41592970050) and [Compose 41592970056](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41592970056). The final follow-up changes only documentation: rendered diagram syntax/readability, historical wording, backup examples and this evidence record; no application, tool or workflow changes follow those passing checks.

All new workstation tooling/output stayed on E:, including the patched `E:\TicketFlow\tooling\pdf-verify-20261103` environment. Existing bundled Python/Poppler executables were read; older tool environments were not falsely claimed patched. Container verification ran on isolated GitHub Linux runners because native firmware virtualization remains disabled.

## Remaining limitations

Critical/High image findings are documented and unresolved; image remediation is a release prerequisite. Native Redis remains unsupported. Reachability, a penetration test, a full host/build-tool scan, a legal distribution review, a real backup restore drill and an automatic cleanup job were not claimed. Retention horizons are proposed rather than silently changing retry/API guarantees. Milestone 8 remains pending; work stops after this milestone as requested.
