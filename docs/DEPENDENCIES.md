# Dependency decisions and resolved inventory

## Current inventory — 2026-11-03

The [machine-readable inventory](evidence/security-20261103/dependency-inventory.json) contains **178 unique NuGet package/version pairs**, their direct/transitive project references and integrity hashes, **650 npm lockfile entries** including optional/development packages and license declarations, Python verification pins, .NET tool versions, image digest references and GitHub Action pins. This is a resolved dependency manifest, not a claim that all packages are shipped or a standards-certified SBOM. Reproduce it with [inventory.py](../scripts/audit/inventory.py). Full deployed-image package/license inventories are retained in the [security report](SECURITY_INVENTORY.md); open findings must not be mistaken for a clean scan.

Seven NuGet declarations require interpretation beyond an SPDX expression:

| Package | Resolved license evidence |
| --- | --- |
| CommandLineParser 2.9.1 | Packaged `License.md`: MIT; file hash retained in inventory |
| Microsoft.Data.SqlClient.SNI.runtime 6.0.3 | Packaged `LICENSE.txt`: Microsoft Software License Terms for the SNI library; proprietary terms, not MIT |
| Microsoft.DotNet.PlatformAbstractions 3.1.6 | Packaged `LICENSE.TXT`: MIT |
| Microsoft.Identity.Client.NativeInterop 0.20.6 | Packaged `LICENSE`: Microsoft Software License Terms; proprietary terms |
| Mono.Cecil 0.11.3 | Legacy manifest URL; [versioned upstream MIT notice](https://github.com/jbevain/cecil/blob/0.11.3/LICENSE.txt) |
| NetArchTest.Rules 1.3.2 | Nuspec lacks a license declaration; [upstream MIT notice](https://github.com/BenMorris/NetArchTest/blob/master/LICENSE), current upstream rather than a versioned package notice |
| xunit.abstractions 2.0.3 | Legacy URL; [official abstractions repository Apache-2.0 notice](https://github.com/xunit/abstractions.xunit/blob/main/license.txt), current upstream rather than a package-version snapshot |

All 650 npm entries have license declarations. They include MIT, Apache-2.0, ISC, BSD variants, MPL-2.0, BlueOak-1.0.0, MIT-0, 0BSD, CC-BY-4.0, CC0-1.0, Python-2.0, Unlicense and a combined expression. Preserve the actual notices and evaluate distribution obligations; do not collapse them into “all MIT.” Font OFL notices and Chromium's bundled third-party licenses remain required. SQL Server Developer and the two Microsoft native libraries have their own terms.

Stryker.NET 5.0.0 (Apache-2.0), BenchmarkDotNet 0.15.8 (MIT), k6 2.3.0 (AGPL-3.0), checksums and usage scope are in [PERFORMANCE.md](PERFORMANCE.md). Trivy 0.76.1 is standalone audit tooling under [Apache-2.0](https://github.com/aquasecurity/trivy/blob/v0.76.1/LICENSE); its binary is checksum-verified in CI. pypdf 6.21.4 (BSD-3-Clause), Pillow 13.0.0 (MIT-CMU) and zxing-cpp 3.1.1 (Apache-2.0) are pinned test tools; exact PyPI metadata and OSV queries informed the upgrade. Python/Poppler host tooling and separately packaged CLI internals are not part of the solution NuGet/npm audit scope. Package/license declarations alone do not grant product-wide legal clearance.

The dated sections below preserve earlier selection rationale. The current vulnerability state and remediation priorities are exclusively in [SECURITY_INVENTORY.md](SECURITY_INVENTORY.md).

Verified 2026-10-30 from official documentation, NuGet package manifests, npm metadata and Docker Official Images source manifests. Exact restored versions and integrity hashes are committed in NuGet/npm lock files. No unverified latest image is used.

## Runtime and frontend

- .NET SDK 10.0.403 / runtime 10.0.14, current .NET 10 LTS: [support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core), [release metadata](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json). SDK archive SHA-512 verified before extraction. Framework source is MIT; distributions include third-party notices.
- Angular core 22.2.4 / CLI and SSR 22.2.5 (MIT): latest stable npm tags were checked before scaffolding. [Version compatibility](https://angular.dev/reference/versions). Node 24.22.2 was chosen from the supported 24.x line; archive SHA-256 verified against the official SHASUMS256 file. Node is MIT with bundled third-party notices.
- Zoneless is default in v21+: [guide](https://angular.dev/guide/zoneless). Use standalone components, signals and OnPush; no Zone.js dependency.
- Vitest is the default Angular test runner: [testing guide](https://angular.dev/guide/testing). Use the CLI builder instead of a custom competing compilation pipeline.
- SSR and hydration follow [hybrid rendering guidance](https://angular.dev/guide/ssr). Public event pages use SSR; account/checkout state must not leak into shared transfer cache.
- First-party ASP.NET Core OpenAPI generation: [Microsoft guide](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/overview?view=aspnetcore-10.0). The document and Scalar UI are available only in Development; the integration/versioning milestone is delivered.

## Packages

[NuGet audit](evidence/nuget-audit.json) records the latest stable package version and the license declaration returned by each nuspec. An empty license field is not permission to use a package; consult the upstream license. NetArchTest 1.3.2 is MIT, verified via [upstream LICENSE](https://github.com/BenMorris/NetArchTest/blob/master/LICENSE).

[Npm audit](evidence/npm-audit.json) records prospective libraries. The installed inventory is in [npm-installed.json](evidence/npm-installed.json); lockfile versions are authoritative. Future dependencies are not yet installed solely because they appear in this research.

- Use xUnit Assert (Apache-2.0). Do not add FluentAssertions 8, whose [licensing](https://fluentassertions.com/documentation/) requires reviewing eligibility rather than assuming the old terms.
- Do not add MediatR 14: direct handlers suffice. [Current vendor licensing](https://mediatr.io/) was reviewed.
- Do not add MassTransit 9: it [requires a license](https://masstransit.massient.com/configuration/license). Use RabbitMQ.Client 7.2.2 (Apache-2.0 OR MPL-2.0) for the implemented explicit reliability implementation.
- SQL/Redis test modules: Testcontainers 4.16.0 (MIT), now exercised in CI. RabbitMQ uses the same reviewed version.
- StackExchange.Redis 3.4.29 is MIT. SQL Server's dependency chain initially restored System.Security.Cryptography.Pkcs 9.0.11; CI vulnerability auditing rejected it. A direct 10.0.14 reference patches the transitive component without suppressing NU1902/NU1903.
- Installed observability/resilience packages, checked against their restored nuspec manifests: Polly 8.9.0 (BSD-3-Clause), Serilog.AspNetCore 10.0.0 (Apache-2.0), OpenTelemetry.Extensions.Hosting, Instrumentation.AspNetCore, Instrumentation.Http and Exporter.OpenTelemetryProtocol 1.20.1 (Apache-2.0). Their exact transitive dependencies are in the project lockfiles.
- JWT bearer authentication, SignalR Redis backplane/client and ASP.NET Core testing packages use the aligned 10.0.14 Microsoft release (MIT).

## Ticket PDF additions (2026-11-02)

Microsoft.Playwright **1.64.1** (Apache-2.0) and QRCoder **1.8.1** (MIT) were checked against official NuGet manifests before installation; exact transitive dependencies and hashes are in the committed lockfiles. Chromium is installed through the matching Playwright package, not an unrelated system-browser version. Its bundled third-party notices remain with the browser installation. Existing OFL-1.1 font files are embedded from `web/public/fonts`, and their notices are copied into the API image. No commercial PDF SDK or external rendering service is used. See [runtime and verification](TICKET_PDF.md).

PDF verification uses exact Python versions in `scripts/requirements-pdf.txt`: pypdf 6.21.4, Pillow 13.0.0 and zxing-cpp 3.1.1, plus Poppler's `pdftoppm`. These are test tooling, not API runtime dependencies. Python package downloads/cache for this workstation are under E:; pre-existing bundled Python/Poppler executables are read without copying project output to C:.

## API documentation additions (2026-11-02)

- **Scalar.AspNetCore 2.18.7** (MIT, verified from the restored NuGet manifest). It uses the existing Microsoft.AspNetCore.OpenApi 10.0.14 generator and serves its bundled UI only in Development. Authentication persistence is not enabled and CDN fonts are disabled. [Official integration](https://github.com/scalar/scalar/blob/main/documentation/integrations/aspnetcore/integration.md), [Microsoft transformer documentation](https://learn.microsoft.com/aspnet/core/fundamentals/openapi/customize-openapi?view=aspnetcore-10.0).
- **ng-openapi-gen 1.1.0** (MIT, verified from npm and upstream). Pinned development dependency; its generated Angular HttpClient functions preserve the application's interceptors. [Source and configuration](https://github.com/cyclosproject/ng-openapi-gen). Exact dependency integrity is in `web/package-lock.json`.
- **oasdiff 1.35.0** (Apache-2.0): [official release](https://github.com/oasdiff/oasdiff/releases/tag/v1.35.0), [license](https://github.com/oasdiff/oasdiff/blob/v1.35.0/LICENSE). CI verifies the Linux amd64 archive SHA-256 `a8023002fcb2eaa7f5758148a9303cb63d33b939886df312268bc0fc7b939140`; the E:-only Windows amd64 installation was verified against `5cdea2b64bd083d16dff19dba3aae011a0b7388ab33df81051cfc76800bf73e0`. This CLI is contract-test tooling, not shipped in the API runtime image.

## Product UI additions (2026-11-01)

Installed exact versions: `@microsoft/signalr` 10.0.11 (MIT), `qrcode` 1.5.4 and its types 1.5.6 (MIT), `@playwright/test` 1.64.1 (Apache-2.0), and `@axe-core/playwright` 4.14.0 (MPL-2.0). Barlow Condensed and IBM Plex Sans Arabic are self-hosted with their OFL-1.1 notices in `web/public/fonts`.

The QR encoder is lazy-loaded. Its CommonJS shape is normalized explicitly and checked with prebundling disabled as well as the normal development server. The `minimatch` 11.0.1 override fixes GHSA-g3hv-75wg-m249 in modern ESLint/TypeScript-ESLint dependencies; no legacy callable v3 dependency is overridden. Lint, unit checks and build pass. `npm audit --audit-level=moderate` is now part of CI; audit results are time-dependent.

## Infrastructure image selection history

Docker Official Images manifests checked: [Redis](https://github.com/docker-library/official-images/blob/master/library/redis), [RabbitMQ](https://github.com/docker-library/official-images/blob/master/library/rabbitmq), [Nginx](https://github.com/docker-library/official-images/blob/master/library/nginx), [Node](https://github.com/docker-library/official-images/blob/master/library/node).

Observed tags: Redis 8.10.3; RabbitMQ 4.4.0; Nginx mainline 1.31.8; Node 24.22.2 runtime selected for Angular. Exact image digests are now committed in Dockerfiles and Compose.

CI fixtures have exercised `mcr.microsoft.com/mssql/server:2022-CU27-ubuntu-22.04`, `redis:8.10.3-alpine` and `rabbitmq:4.4.0-management-alpine`. Nginx and the complete pinned Compose stack subsequently passed [evidence 006](evidence/006-compose.md).

Redis 8 is tri-licensed (RSALv2 / SSPLv1 / AGPLv3): [vendor terms](https://redis.io/legal/licenses/). This project uses an unmodified standalone server under the AGPLv3 option; preserve license/source notices. RabbitMQ server is MPL-2.0; Nginx is BSD-2-Clause; OS layers carry their own notices. SQL Server Developer is proprietary, limited to development/test; its explicit EULA acceptance belongs in the local setup, and no paid production license is implied.

The completed 2026-11-03 inventory and open container findings are documented in [SECURITY_INVENTORY.md](SECURITY_INVENTORY.md).

## Compose image pins (2026-11-01)

Docker Hub and Microsoft Container Registry manifest digests were resolved directly before implementing the Dockerfiles. The authoritative full digests are checked into `Dockerfile`, `web/Dockerfile` and `compose.yaml`: .NET SDK 10.0.403, ASP.NET runtime 10.0.14, Node 24.22.2-bookworm-slim, SQL Server 2022-CU27-ubuntu-22.04, Redis 8.10.3-alpine, RabbitMQ 4.4.0-management-alpine, Nginx 1.31.8-alpine and OpenTelemetry Collector Contrib 0.153.0. Pins identify the multi-platform manifest where supplied; CI exercises Linux x64. OS-layer licenses remain part of each image.

The collector is Apache-2.0 ([upstream license](https://github.com/open-telemetry/opentelemetry-collector-contrib/blob/v0.153.0/LICENSE)); .NET and Node retain their upstream MIT notices. Existing Redis/RabbitMQ/Nginx/SQL licensing notes above apply. A pinned digest provides reproducibility, not a clean vulnerability-scan claim.

The standalone Windows Compose CLI 5.6.1 was installed only at `E:\TicketFlow\tooling\docker-compose.exe`; downloaded executable SHA-256: `91b1492f0a923427651e2b955739d732ac36b8191193bf4799e62f3e3525c4cd`. It passed `config --quiet` without a daemon. Compose is Apache-2.0 ([license](https://github.com/docker/compose/blob/v5.6.1/LICENSE)); this is not a Docker Desktop installation. Firmware virtualization is currently disabled locally.

## Local native runtime (2026-11-01)

- Official [Erlang OTP 29.1.2 portable Windows ZIP](https://github.com/erlang/otp/releases/tag/OTP-29.1.2), Apache-2.0. Downloaded archive `otp_win64_29.1.2.zip` verified SHA-256 `4efe9772a84c6c1ef75377e9326815584958776c905f2bf687b62509e2d809c0` before extraction.
- Official [RabbitMQ 4.4.0 Windows ZIP](https://github.com/rabbitmq/rabbitmq-server/releases/tag/v4.4.0), MPL-2.0. Downloaded archive `rabbitmq-server-windows-4.4.0.zip` verified SHA-256 `c077a084890e57e1498e479913d4d5bda77e88647e153b433e97f72a31431542`. [Vendor Erlang compatibility matrix](https://www.rabbitmq.com/docs/which-erlang).
- Existing Redis Windows 3.0.504 binaries copied to an isolated E: folder, rather than changing the installed service. This is the [archived Microsoft port](https://github.com/microsoftarchive/redis), BSD-3-Clause ([license](https://github.com/microsoftarchive/redis/blob/3.0/license.txt)). Its successful local cache/backplane check is not evidence of a supported production deployment or a current vulnerability audit. No Redis binary is redistributed in this repository. Modern Redis 8 Compose deployment passed on Linux CI; native Windows containers remain blocked by firmware virtualization.

Extracted upstream licenses remain alongside the tooling. Local configuration, data, JWT material and Erlang cookie are outside the Git repository. See [local startup configuration](LOCAL_WINDOWS.md).

## Admission decoder addition — 2026-11-05

Pinned npm `jsqr` **1.4.0**, Apache-2.0, decodes QR image pixels locally. Camera acquisition/lifecycle remains application code; no image upload or external decoding service is used. It is dynamically imported only for camera/image input, adding approximately 130.49 kB raw / 26.61 kB estimated transfer as a lazy chunk. The upstream CommonJS package is explicitly allowlisted in Angular; this is a known packaging choice, not an audit bypass. Package/lockfile integrity and the distribution license notice are retained. `npm audit` reported zero vulnerabilities after installation. [Primary library documentation](https://github.com/cozmo/jsQR) · [Updated inventory](evidence/admission/dependency-inventory.json). Earlier dated inventory/scans remain historical.
