# DERP.Onboarding

Company-scoped, persistent discovery and setup progress; operational settings remain module-owned.

Contracts: `DERP.Abstractions.Onboarding`. Registration: `AddDerpOnboarding`; contributors are explicit DI registrations. Host-supplied company/resource authorization is mandatory. Reference and storage adapters fail closed when unavailable.

Persistence uses schema `onboarding`, EF configurations, snapshotted definitions, append-only history and atomic command receipts. Deployment migrations are in DERP.Migrations. No runtime migrations or operational configuration writes.

See [company onboarding](../../../docs/onboarding.md) for local binding, GL example, workflow rules, HTTP/UI, limits, security and testing.
