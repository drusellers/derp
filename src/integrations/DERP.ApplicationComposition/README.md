# DERP.ApplicationComposition

Explicit owner-contributed module metadata shared by application hosts. `DerpModules.CreateDefinitions()` lists modules in C#; `CreateRegistry()` validates/freezes them with optional host adapter contributions. Composition roots are listed separately in `DerpApplications`.

This project is an integration layer: it may reference owner modules, but no owner module references it, and it never references Web or CLI. Definition construction performs no database work or business execution.

`AddDerpApplicationServices` supplies common application facades and metadata services; `AddDerpBusinessData` supplies the shared business contexts. Hosts still supply identity/authorization, external transports and factories for accounting coordinators with reviewed account mappings. Worker and Web must never fabricate posting mappings. See [module management](../../../docs/module-management.md).
