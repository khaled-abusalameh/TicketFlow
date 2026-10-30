# Attacks exercised

The executable specifications live in SecurityApiTests and RealtimeTests. These tests have been added; the security milestone is not accepted until its CI run passes.

| Attempt | Enforced outcome |
| --- | --- |
| alg:none JWT | 401: signed HS256 token required |
| Valid signature but omitted audience | 401: audience validation is mandatory |
| Wrong issuer or expired access token | 401 |
| Reuse refresh A after rotation to B | Family revoked; both A and B rejected |
| Guess another customer's order ID | 404 for read and payment; no charge attempt |
| Customer invokes organizer publication | 403 role policy |
| Organizer invokes another organizer's publication | 403 resource authorization |
| More than ten login attempts per minute/IP/process | 429 ProblemDetails and Retry-After |
| Anonymous SignalR negotiate | 401 |

Raw refresh tokens and signing keys never belong in source, logs, URLs (except the restricted SignalR transport token mechanism), or telemetry. Request bodies and query strings are not intentionally logged. The five-minute access-token revocation window, per-process rate-limit scope and missing account recovery/MFA are explicit limitations in ADR 010.
