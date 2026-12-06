using DERP.Abstractions.Resources;
using DERP.Web.Api;
using Microsoft.AspNetCore.Mvc.ApiExplorer;

namespace DERP.Web.Pages.Setup;

/// <summary>Reference-only organization. Resource ownership and subsystem membership stay authoritative.</summary>
public static class ApiOrganization
{
    public sealed record Placement(string Key, string Name, bool IsSubsystem, string Module);
    public sealed record ModuleGroup(string Name, IReadOnlyList<ApiDescription> Endpoints);
    public sealed record Section(string Key, string Name, bool IsSubsystem, IReadOnlyList<ModuleGroup> Modules)
    {
        public int Count => Modules.Sum(module => module.Endpoints.Count);
    }

    // Projections have source resources, not a primary persisted resource. Declare their inquiry owner
    // explicitly rather than treating the first source, URL prefix or adapter tag as ownership.
    public static IReadOnlyDictionary<string, string> ProjectionOwners { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["wms.work"] = "DERP.WarehouseManagement",
        ["planning.shortages"] = "DERP.Planning",
        ["planning.inventory"] = "DERP.Planning",
        ["planning.atp"] = "DERP.Planning",
        ["planning.proposal-preview"] = "DERP.Planning",
        ["stock.on-hand"] = "DERP.Stock",
        ["payables.statement"] = "DERP.Payables",
        ["payables.bill-options"] = "DERP.Payables",
        ["payables.posting-preview"] = "DERP.Payables",
        ["receivables.statement"] = "DERP.Receivables",
        ["gl.balance"] = "DERP.GL",
        ["edi.purchase-preview"] = "DERP.EdiIntegration",
        ["sales.order-preview"] = "DERP.Sales",
        ["purchasing.order-preview"] = "DERP.Purchasing",
        ["warehouse.allocation-preview"] = "DERP.Warehouse",
        ["sales.shipment-preview"] = "DERP.Sales",
        ["purchasing.receipt-preview"] = "DERP.Purchasing",
        ["purchasing.schedule-preview"] = "DERP.Purchasing",
        ["functional-design.plan"] = "DERP.FunctionalDesign",
        ["onboarding.preview"] = "DERP.Onboarding"
    }.AsReadOnly();

    public static Placement Place(ApiDescription api, ApiBusinessResourceCatalog catalog)
    {
        var binding = api.ActionDescriptor.EndpointMetadata.OfType<ResourceEndpointMetadata>().LastOrDefault();
        var owner = binding?.ProjectionId is { } projection
            ? ProjectionOwners.GetValueOrDefault(projection)
            : binding?.ResourceIds.FirstOrDefault() is { } resource
                ? catalog.Resources.Single(r => r.Id == resource).Owner : null;
        if (owner is null)
        {
            var platform = api.ActionDescriptor.EndpointMetadata.OfType<ResourcePlatformEndpointMetadata>().Any();
            return new(platform ? "platform" : "hosts", platform ? "Platform" : "Host interfaces", false, ApiModel.Tag(api));
        }
        var names = owner.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var modules = ModuleCatalog.Current.Where(module => names.Contains(module.Name, StringComparer.Ordinal)).ToArray();
        if (modules.Length == names.Length && modules.Length > 0)
        {
            var subsystem = modules[0].Subsystem;
            if (subsystem is not null && modules.All(module => module.Subsystem?.Key == subsystem.Key))
                return new(subsystem.Key, subsystem.Name, true, owner);
            if (modules.All(module => module.Subsystem is null && module.Category == modules[0].Category))
            {
                var category = modules[0].Category;
                return new(category, category switch
                {
                    "processes" => "Guided processes",
                    "operations" => "Business operations",
                    "business-configuration" => "Business configuration",
                    "integrations" => "Integrations",
                    "platform" => "Platform",
                    "hosts" => "Host interfaces",
                    _ => category
                }, false, owner);
            }
        }
        return new("shared", "Shared supporting APIs", false, owner);
    }
}
