# DERP.Abstractions

Shared contracts for DERP assemblies.

This project exists so business modules can depend on stable interfaces without taking dependencies on implementation assemblies such as `DERP.IAM`.

Current abstractions:

- `ICurrentActor` - minimal logical actor used by infrastructure such as auditing.
- `ICurrentUser` - current person/user abstraction for domain and application code.
- `SystemCurrentUser` - default non-person actor for infrastructure/background work.
- Decision graphs, evaluations, authorization and `OperationPreview` - shared explainable-operation contracts.
- `ProcessOperation` - operation-discovery descriptor shared by order-to-cash and procure-to-pay.
- `OperationBlockedException` - business rejection retaining its decision evaluation; shared by both process coordinators and host error handling.

Modules should reference `DERP.Abstractions` for identity context and only reference `DERP.IAM` when they are actually implementing IAM behavior.
