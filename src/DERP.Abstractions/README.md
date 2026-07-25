# DERP.Abstractions

Shared contracts for DERP assemblies.

This project exists so business modules can depend on stable interfaces without taking dependencies on implementation assemblies such as `DERP.IAM`.

Current abstractions:

- `ICurrentActor` - minimal logical actor used by infrastructure such as auditing.
- `ICurrentUser` - current person/user abstraction for domain and application code.
- `SystemCurrentUser` - default non-person actor for infrastructure/background work.

Modules should reference `DERP.Abstractions` for identity context and only reference `DERP.IAM` when they are actually implementing IAM behavior.
