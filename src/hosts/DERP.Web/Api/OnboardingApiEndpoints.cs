using DERP.Abstractions.Onboarding;

namespace DERP.Web.Api;

public static class OnboardingApiEndpoints
{
    public static IEndpointRouteBuilder MapOnboardingApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/companies/{companyId:guid}/onboarding").WithTags("Onboarding");
        api.AddEndpointFilter<OperationHttpFilter>();
        api.AddEndpointFilter(async (context, next) => context.HttpContext.Request.ContentLength > 65536
            ? Results.Problem(statusCode: 400, title: "Onboarding requests are limited to 64 KiB.")
            : await next(context));
        static IResult Ok(object value) => Results.Ok(ApiDocument<object>.Create(value));
        api.MapGet("/definitions", async (Guid companyId, IOnboardingService service, CancellationToken ct) => Ok(await service.Definitions(companyId, ct))).WithResource("onboarding.definitions", "list", "read");
        api.MapGet("/", async (Guid companyId, int? limit, int? offset, IOnboardingService service, CancellationToken ct) => Ok(await service.List(companyId, limit ?? 50, offset ?? 0, ct))).WithResource("onboarding.progress", "list", "read");
        api.MapPost("/", async (Guid companyId, StartOnboarding request, IOnboardingService service, CancellationToken ct) => Ok(await service.Start(companyId, request, ct))).WithResource("onboarding.progress", "start", "write", ["onboarding.definitions", "onboarding.binding"]);
        api.MapGet("/{id:guid}", async (Guid companyId, Guid id, IOnboardingService service, CancellationToken ct) => Ok(await service.Detail(companyId, id, ct))).WithResource("onboarding.progress", "show", "read");
        api.MapGet("/{id:guid}/items", async (Guid companyId, Guid id, int? limit, int? offset, IOnboardingService service, CancellationToken ct) => Ok(await service.Items(companyId, id, limit ?? 50, offset ?? 0, ct))).WithResource("onboarding.progress", "items", "read");
        api.MapGet("/{id:guid}/items/{itemId:guid}", async (Guid companyId, Guid id, Guid itemId, IOnboardingService service, CancellationToken ct) => Ok(await service.ItemDetail(companyId, id, itemId, ct))).WithResource("onboarding.progress", "item", "read");
        api.MapGet("/{id:guid}/history", async (Guid companyId, Guid id, Guid? itemId, int? limit, int? offset, IOnboardingService service, CancellationToken ct) => Ok(await service.History(companyId, id, itemId, limit ?? 50, offset ?? 0, ct))).WithResource("onboarding.progress", "history", "read");
        api.MapGet("/{id:guid}/entries/{entryId:guid}/attachments", async (Guid companyId, Guid id, Guid entryId, IOnboardingService service, CancellationToken ct) => Ok(await service.Attachments(companyId, id, entryId, ct))).WithResource("onboarding.progress", "attachments", "read");
        api.MapGet("/{id:guid}/progress", async (Guid companyId, Guid id, string? moduleId, IOnboardingService service, CancellationToken ct) => Ok(await service.Progress(companyId, id, moduleId, ct))).WithProjection("onboarding.preview", "progress");
        api.MapGet("/{id:guid}/preview/{operation}", async (Guid companyId, Guid id, string operation, Guid? itemId, IOnboardingService service, CancellationToken ct) => Ok(await service.Preview(companyId, id, operation, itemId, ct))).WithProjection("onboarding.preview", "preview");
        api.MapPost("/{id:guid}/entries", async (Guid companyId, Guid id, RecordOnboardingEntry request, IOnboardingService service, CancellationToken ct) => Ok(await service.Record(companyId, id, request, ct))).WithResource("onboarding.progress", "record-entry", "write");
        api.MapPost("/{id:guid}/promotions", async (Guid companyId, Guid id, PromoteDiscovery request, IOnboardingService service, CancellationToken ct) => Ok(await service.Promote(companyId, id, request, ct))).WithResource("onboarding.progress", "promote", "write");
        api.MapPost("/{id:guid}/items/{itemId:guid}/status", async (Guid companyId, Guid id, Guid itemId, ChangeOnboardingItem request, IOnboardingService service, CancellationToken ct) => Ok(await service.ChangeItem(companyId, id, itemId, request, ct))).WithResource("onboarding.progress", "change-status", "write");
        api.MapPost("/{id:guid}/items/{itemId:guid}/reference", async (Guid companyId, Guid id, Guid itemId, LinkOnboardingReference request, IOnboardingService service, CancellationToken ct) => Ok(await service.Link(companyId, id, itemId, request, ct))).WithResource("onboarding.progress", "link-reference", "write");
        api.MapPost("/{id:guid}/items/{itemId:guid}/verify", async (Guid companyId, Guid id, Guid itemId, OnboardingCommand request, IOnboardingService service, CancellationToken ct) => Ok(await service.Verify(companyId, id, itemId, request, ct))).WithResource("onboarding.progress", "verify", "write");
        api.MapPost("/{id:guid}/complete", async (Guid companyId, Guid id, OnboardingCommand request, IOnboardingService service, CancellationToken ct) => Ok(await service.Complete(companyId, id, request, ct))).WithResource("onboarding.progress", "complete", "write");
        api.MapPost("/{id:guid}/cancel", async (Guid companyId, Guid id, OnboardingCommand request, IOnboardingService service, CancellationToken ct) => Ok(await service.Cancel(companyId, id, request, ct))).WithResource("onboarding.progress", "cancel", "write");
        return endpoints;
    }
}
