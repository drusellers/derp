using DERP.Data;
using Microsoft.Extensions.Options;

namespace DERP.Web.Api;

public static class DerpApiEndpoints
{
    public static IEndpointRouteBuilder MapDerpApi(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var api = endpoints.MapGroup("/api")
            .WithTags("DERP API");

        api.MapGet("/", GetRoot)
            .WithName("GetApiRoot")
            .WithSummary("Returns the DERP API root document.")
            .AsPlatformEndpoint("API discovery, not business data.");

        api.MapGet("/status", GetStatus)
            .WithName("GetApiStatus")
            .WithSummary("Returns basic API status without exposing secrets.")
            .AsPlatformEndpoint("Host status, not business data.");

        api.MapGet("/schema", GetSchema)
            .WithName("GetApiSchema")
            .WithSummary("Returns the initial JSON envelope/schema conventions for DERP API responses.")
            .AsPlatformEndpoint("API schema discovery, not business data.");

        api.MapGet("/resources", (ResourceCatalog catalog) => TypedResults.Ok(ApiDocument<ApiBusinessResourceCatalog>.Create(
                catalog.Current, new Dictionary<string, ApiLink> { ["self"] = new("/api/resources"), ["root"] = new("/api") })))
            .WithName("GetBusinessResourceCatalog")
            .WithSummary("Returns business data classifications and implemented interfaces; not permissions or runtime readiness.")
            .AsPlatformEndpoint("Compiled resource metadata only; no company data or commands.");

        return endpoints;
    }

    private static IResult GetRoot(DERP.Abstractions.Runtime.IRuntimeContext runtime)
    {
        var document = ApiDocument<ApiRoot>.Create(
            new ApiRoot(
                "DERP API",
                "JSON API foundation for the DERP learning ERP.",
                [
                    "postgresql-backed hot-reloadable configuration",
                    "json response envelope",
                    "pgrest-inspired resource endpoints",
                    "kubernetes health probes",
                ]),
            new Dictionary<string, ApiLink>
            {
                ["self"] = new("/api"),
                ["status"] = new("/api/status"),
                ["schema"] = new("/api/schema"),
                ["resources"] = new("/api/resources"),
                ["modules"] = new("/api/modules"),
                ["events"] = new("/api/events"),
                ["eventCatalog"] = new("/api/events/catalog"),

                ["functionalDesign"] = new("/api/functional-design/definitions"),
                ["customerAddresses"] = new("/api/mdm/customers/{customerId}/addresses"),
                ["salesOrderTax"] = new("/api/oms/sales/orders/{orderId}/tax"),
                ["purchaseProposals"] = new("/api/ims/planning/proposals"),
                ["inventoryPlanning"] = new("/api/ims/planning/inventory"),
                ["bulkProposalRefresh"] = new("/api/ims/planning/proposals/refresh/bulk"),
                ["planningShortages"] = new("/api/ims/planning/shortages"),
                ["supplierItems"] = new("/api/pms/purchasing/supplier-items"),
                ["financialBooks"] = new("/api/fms/gl/books"),
                ["ledgers"] = new("/api/fms/gl/ledgers"),
                ["vendorInvoices"] = new("/api/fms/payables/invoices"),
                ["vendorBillOptions"] = new("/api/fms/payables/bill-options"),
                ["payablesMcp"] = new("/mcp"),
                ["antiforgery"] = new("/api/antiforgery"),
                ["live"] = new("/livez"),
                ["ready"] = new("/readyz"),
            });

        if (runtime.HasRole("ui"))
        {
            var links = document.Links!.ToDictionary(pair => pair.Key, pair => pair.Value);
            links["uiCapabilities"] = new("/api/ui/capabilities");
            document = document with { Links = links };
        }
        return TypedResults.Ok(document);
    }

    private static IResult GetStatus(IHostEnvironment environment, IOptions<DerpDataOptions> dataOptions)
    {
        var document = ApiDocument<ApiStatus>.Create(
            new ApiStatus(
                "ok",
                environment.EnvironmentName,
                new ApiDatabaseStatus(
                    "PostgreSQL",
                    !string.IsNullOrWhiteSpace(dataOptions.Value.ConnectionString))),
            new Dictionary<string, ApiLink>
            {
                ["self"] = new("/api/status"),
                ["root"] = new("/api"),
            });

        return TypedResults.Ok(document);
    }

    private static IResult GetSchema()
    {
        var document = ApiDocument<ApiSchema>.Create(
            new ApiSchema(
                "0.1",
                new ApiEnvelopeSchema(
                    "data",
                    "meta",
                    "links",
                    "error",
                    "camelCase"),
                [
                    new("functional-design", "/api/functional-design", "GET /definitions, /sessions, /sessions/{id}/markdown, /sessions/{id}/plan; POST sessions, answers, import and reviewed apply. See docs/functional-design.md."),
                    new("customer-addresses", "/api/mdm/customers/{customerId}/addresses", "GET addresses; PUT /ship-tos/{id} or /bill-tos/{id} with versioned address setup."),
                    new("sales-order-freight", "/api/oms/sales/orders/{orderId}/freight", "GET retained quotes; GET /api/sales/freight/services lists active carrier/service offerings. POST /quote with commandId, originWarehouseId, shipToId, billToId, serviceId, plannedShipDate, optional carrierId. Server-derived demo prices; /delivery also accepts external charges. Antiforgery required."),
                    new("sales-order-tax", "/api/oms/sales/orders/{orderId}/tax", "GET history; POST /calculate with commandId. POST ../delivery with commandId, shipToId, billToId, shippingAmount. Antiforgery required."),
                    new("purchase-proposals", "/api/ims/planning/proposals", "GET itemId/warehouseId with bounded paging; GET /preview, /{id}, /graphs/{operation}; POST /refresh[/preview], /convert[/preview]. Antiforgery required. See docs/purchase-proposals.md."),
                    new("inventory-planning", "/api/ims/planning/inventory", "GET optional itemId/warehouseId, required planningDate, exceptionsOnly/showAll, limit 1–100, offsets 0–10000. POST /api/ims/planning/proposals/refresh/bulk[/preview] with 1–100 ProposalRefresh requests; independent child transactions, antiforgery required."),
                    new("shortages", "/api/ims/planning/shortages", "GET itemId, warehouseId, planningDate. Current advisory snapshot, including isComplete/issues."),
                    new("supplier-items", "/api/pms/purchasing/supplier-items", "GET itemId, limit (1–1000, default 100), offset; PUT /{vendorId}/{itemId} with leadTimeDays."),
                    new("purchase-line-schedule", "/api/pms/purchasing/orders/{orderId}/lines/{lineId}/schedule", "POST commandId, warehouseId, expectedDate. POST /preview is advisory and needs no commandId. Retain commandId for retries.")
                ]),
            new Dictionary<string, ApiLink>
            {
                ["self"] = new("/api/schema"),
                ["resources"] = new("/api/resources"),
                ["root"] = new("/api"),
            });

        return TypedResults.Ok(document);
    }
}
