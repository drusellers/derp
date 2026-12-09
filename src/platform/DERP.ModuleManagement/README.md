# DERP.ModuleManagement

Code-owned immutable module registry, authorized metadata queries and registered contract schemas. Depends only on DERP.Abstractions; it never references hosts or business implementation assemblies and never executes described operations.

`ModuleRegistry` validates identities, semantic dependencies, operation/permission references, resource ownership and adapter bindings. `ModuleQueries` requires `modules.catalog.read`. Host surface providers project existing registries with their own inspection authorization.

See [module management](../../../docs/module-management.md) for interfaces and current adoption limits. Owner application methods and authorization aliases are explicitly declared; transport availability is observed from real host registrations, not inferred from CLR visibility.
