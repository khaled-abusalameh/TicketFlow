# Dependency decisions

Verified 2026-10-30 from official documentation, NuGet package manifests, npm metadata and Docker Official Images source manifests. Exact restored versions and integrity hashes are committed in NuGet/npm lock files. No unverified latest image is used.

## Runtime and frontend

- .NET SDK 10.0.403 / runtime 10.0.14, current .NET 10 LTS: [support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core), [release metadata](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json). SDK archive SHA-512 verified before extraction. Framework source is MIT; distributions include third-party notices.
- Angular core 22.2.4 / CLI and SSR 22.2.5 (MIT): latest stable npm tags were checked before scaffolding. [Version compatibility](https://angular.dev/reference/versions). Node 24.22.2 was chosen from the supported 24.x line; archive SHA-256 verified against the official SHASUMS256 file. Node is MIT with bundled third-party notices.
- Zoneless is default in v21+: [guide](https://angular.dev/guide/zoneless). Use standalone components, signals and OnPush; no Zone.js dependency.
- Vitest is the default Angular test runner: [testing guide](https://angular.dev/guide/testing). Use the CLI builder instead of a custom competing compilation pipeline.
- SSR and hydration follow [hybrid rendering guidance](https://angular.dev/guide/ssr). Public event pages will use SSR; account/checkout state must not leak into shared transfer cache.
- First-party ASP.NET Core OpenAPI generation: [Microsoft guide](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/overview?view=aspnetcore-10.0). Map the document only in Development; API UI will follow in its milestone.

## Packages

[NuGet audit](evidence/nuget-audit.json) records the latest stable package version and the license declaration returned by each nuspec. An empty license field is not permission to use a package; consult the upstream license. NetArchTest 1.3.2 is MIT, verified via [upstream LICENSE](https://github.com/BenMorris/NetArchTest/blob/master/LICENSE).

[Npm audit](evidence/npm-audit.json) records prospective libraries. The installed inventory is in [npm-installed.json](evidence/npm-installed.json); lockfile versions are authoritative. Future dependencies are not yet installed solely because they appear in this research.

- Use xUnit Assert (Apache-2.0). Do not add FluentAssertions 8, whose [licensing](https://fluentassertions.com/documentation/) requires reviewing eligibility rather than assuming the old terms.
- Do not add MediatR 14: direct handlers suffice. [Current vendor licensing](https://mediatr.io/) was reviewed.
- Do not add MassTransit 9: it [requires a license](https://masstransit.massient.com/configuration/license). Use RabbitMQ.Client 7.2.2 (Apache-2.0 OR MPL-2.0) for the planned explicit reliability implementation.
- SQL/Redis test modules: Testcontainers 4.16.0 (MIT), now exercised in CI. RabbitMQ uses the same reviewed version.
- StackExchange.Redis 3.4.29 is MIT. SQL Server's dependency chain initially restored System.Security.Cryptography.Pkcs 9.0.11; CI vulnerability auditing rejected it. A direct 10.0.14 reference patches the transitive component without suppressing NU1902/NU1903.

## Infrastructure images: research only

Docker Official Images manifests checked: [Redis](https://github.com/docker-library/official-images/blob/master/library/redis), [RabbitMQ](https://github.com/docker-library/official-images/blob/master/library/rabbitmq), [Nginx](https://github.com/docker-library/official-images/blob/master/library/nginx), [Node](https://github.com/docker-library/official-images/blob/master/library/node).

Observed tags: Redis 8.10.3; RabbitMQ 4.4.0; Nginx mainline 1.31.8; Node 24.22.2 runtime selected for Angular. Exact platform digests will be resolved when Dockerfiles and Compose are introduced.

Redis 8 is tri-licensed (RSALv2 / SSPLv1 / AGPLv3): [vendor terms](https://redis.io/legal/licenses/). This project plans an unmodified standalone server under the AGPLv3 option; preserve license/source notices. RabbitMQ server is MPL-2.0; Nginx is BSD-2-Clause; OS layers carry their own notices. SQL Server Developer is proprietary, limited to development/test; its explicit EULA acceptance belongs in the local setup, and no paid production license is implied.

A complete image inventory and package vulnerability checks are acceptance criteria of the infrastructure milestone, not claims made by this document.
