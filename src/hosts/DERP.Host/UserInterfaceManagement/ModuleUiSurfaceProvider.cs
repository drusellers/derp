using DERP.Abstractions;
using DERP.Abstractions.Modules;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.UserInterfaceManagement;

/// <summary>Identifies the form action on a Razor route selector; the selector is not a navigation link.</summary>
internal sealed record ModuleUiFormBinding(string Owner, string OperationId, string Field, string Value, string? CoverageLimit = null);

/// <summary>Module discovery projects the existing authorized UI registry, never a parallel handwritten UI catalog.</summary>
public sealed class ModuleUiSurfaceProvider(UiCapabilityQueries queries, IOperationAuthorizer authorizer, EndpointDataSource endpoints) : IModuleSurfaceProvider
{
    public async Task<ModuleSurfaceSet> GetSurfaces(ModuleDefinition module, CancellationToken ct = default)
    {
        if (!await authorizer.IsAllowed("ReadScreenLayouts", Guid.Empty, ct)) return new([], ["ui:denied"]);
        var rows = new List<ModuleSurfaceContribution>();
        foreach (var endpoint in endpoints.Endpoints.OfType<RouteEndpoint>())
        {
            if (endpoint.Metadata.GetMetadata<ISuppressLinkGenerationMetadata>()?.SuppressLinkGeneration == true) continue;
            foreach (var binding in endpoint.Metadata.GetOrderedMetadata<ModuleUiFormBinding>().Where(b => b.Owner == module.AssemblyName))
            {
                var operation = module.Operations.SingleOrDefault(o => o.Id == binding.OperationId)
                    ?? throw new InvalidOperationException("Razor form references an undeclared module operation.");
                var page = endpoint.Metadata.GetMetadata<PageActionDescriptor>();
                if (operation.Kind != ModuleOperationKind.Command || page is null || string.IsNullOrWhiteSpace(endpoint.RoutePattern.RawText))
                    throw new InvalidOperationException("A Razor form binding requires a command and an actual page route.");
                var invocation = "POST /" + endpoint.RoutePattern.RawText.TrimStart('/') + " (" + binding.Field + "=" + binding.Value + ")";
                rows.Add(new(module.AssemblyName, "form-action", "ui:" + invocation, operation.Name, "ui", invocation, true,
                    operation.Permissions, operation.Id)
                {
                    Origin = "transport", Effect = "write", BindingVerified = true, CoverageLimit = binding.CoverageLimit,
                    UiAction = new(page.ViewEnginePath, binding.Field, binding.Value)
                });
            }
        }
        const int pageSize = 100;
        for (var offset = 0; offset <= 100000; offset += pageSize)
        {
            var page = await queries.ListAsync(new(Module: module.AssemblyName, Limit: pageSize, Offset: offset), ct);
            rows.AddRange(page.Items.Select(item => new ModuleSurfaceContribution(module.AssemblyName, item.Kind,
                item.Key, item.Name, "ui", null, false, Array.AsReadOnly(item.Permissions.ToArray()))));
            if (offset + page.Items.Count >= page.Total) return new(rows.AsReadOnly(), []) { AssessedInterfaces = [ModuleInterface.Ui] };
        }
        throw new InvalidOperationException("Module UI surface exceeds the discovery bound.");
    }
}
