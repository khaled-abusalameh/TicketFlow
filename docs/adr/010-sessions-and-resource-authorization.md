# ADR 010: Short access tokens and rotating refresh families

Status: accepted; API attack/concurrency CI passed in run 41127479928 on cb24a2f. Date: 2026-10-30.

This closed portfolio application issues five-minute HS256 access tokens using at least 32 random key bytes supplied outside source control. The bearer handler explicitly requires issuer, audience, signature, expiration and HS256, with five seconds of clock skew. A production identity platform should use an established OIDC provider with managed key rotation rather than expand this small issuer into a general identity service.

Passwords use ASP.NET Core's versioned PasswordHasher with PBKDF2-HMAC-SHA512 at 220,000 iterations; successful legacy hashes are upgraded on login. Missing users still run a dummy verification. Registration accepts long Unicode passphrases, bounds input length and never trims passwords. Email verification, password recovery and MFA are not implemented; this is not claimed to replace a production account platform.

Refresh credentials contain 256 random bits; only SHA-256 digests are stored. A transaction-owned family lock serializes rotation across API instances. Reusing a consumed credential revokes the family, including its newly rotated successor. Families have an absolute 30-day expiry. Logout revokes the family. Already-issued stateless access tokens remain usable for at most five minutes; immediate access revocation would require an additional online check or token introspection.

The browser receives refresh credentials only via an HttpOnly, SameSite=Strict cookie limited to the auth path. Production requires Secure; local Development HTTP is an explicit exception. Refresh/logout require a custom same-origin header and no cross-origin CORS policy is enabled. Access tokens are returned with no-store and will be held in frontend memory, not localStorage.

Organizer policy checks role; a resource authorization handler independently checks event ownership. Store queries repeat owner scoping for mutation. Order reads/payment use the authenticated subject, never a customer identifier in the request body. Login uses an IP window, booking a subject window. These limiters are per API process, not a global distributed quota; an edge-wide limit belongs in a production gateway.

Sources: [ASP.NET Core JWT guidance](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/configure-jwt-bearer-authentication?view=aspnetcore-10.0), [OWASP password storage](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html).
