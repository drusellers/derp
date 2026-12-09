using DERP.GL;

namespace DERP.Web.Api;

public sealed record FiscalYearRequest(Guid CommandId, int Year);
public sealed record PeriodTransitionRequest(Guid CommandId, Guid ExpectedVersion, string Reason);
public sealed record JournalCommandRequest(Guid CommandId, Guid ExpectedVersion, string? Reason = null);
public sealed record JournalAppendRequest(Guid CommandId, Guid ExpectedVersion, string Account, decimal Debit, decimal Credit, Guid? DimensionSetId = null);
public sealed record JournalReverseRequest(Guid CommandId, Guid ExpectedVersion, Guid ReversalJournalId, DateOnly AccountingDate, string Reason);

public static class GlApiEndpoints
{
    public static IEndpointRouteBuilder MapGlApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/fms/gl").WithTags("General Ledger");
        api.AddEndpointFilter<OperationHttpFilter>();
        api.MapGet("/books", async (FinancialBooksOperations books, CancellationToken ct) =>
            Results.Ok(ApiDocument<object?>.Create(await books.Get(ct))))
            .WithResource("gl.financial-books", "show", "read");
        api.MapGet("/ledgers", async (FinancialBooksOperations books, CancellationToken ct) =>
        {
            var detail = await books.Get(ct);
            return Results.Ok(ApiDocument<object>.Create(detail is null ? Array.Empty<Ledger>() : new[] { detail.Ledger }));
        }).WithResource("gl.financial-books", "list-ledgers", "read");
        api.MapGet("/ledgers/{id:guid}", async (Guid id, FinancialBooksOperations books, CancellationToken ct) =>
        {
            var detail = await books.Get(ct);
            if (detail is null || detail.Ledger.Id != id) throw new KeyNotFoundException("Ledger was not found.");
            return Results.Ok(ApiDocument<object>.Create(detail));
        }).WithResource("gl.financial-books", "show-ledger", "read");
        api.MapPost("/books", async (InitializeFinancialBooks request, FinancialBooksOperations books, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await books.Initialize(request, ct))))
            .WithResource("gl.financial-books", "initialize", "write");
        api.MapGet("/journals/{id:guid}", async (Guid id, JournalMaintenance journals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await journals.Detail(id, ct)))).WithResource("gl.journals", "show", "read");
        api.MapGet("/journals/{id:guid}/history", async (Guid id, int? limit, int? offset, JournalMaintenance journals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await journals.History(id, limit ?? 100, offset ?? 0, ct)))).WithResource("gl.journal-history", "history", "read");
        api.MapGet("/journals/{id:guid}/posting-preview", async (Guid id, JournalMaintenance journals, GlJournalOperations preview, CancellationToken ct) =>
        {
            await journals.Detail(id, ct);
            return Results.Ok(ApiDocument<object>.Create(await preview.ValidateAsync(id, ct)));
        }).WithResource("gl.journals", "posting-preview", "read");
        api.MapPost("/journals", async (CreateJournalDraft request, JournalMaintenance journals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await journals.Create(request, ct)))).WithResource("gl.journals", "create", "write", ["gl.accounts"]);
        api.MapPost("/adjustment-journals", async (CreateJournalDraft request, JournalMaintenance journals, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await journals.CreateAdjustment(request, ct)))).WithResource("gl.journals", "create-adjustment", "write", ["gl.accounts"]);
        api.MapGet("/periods", async (int year, GlPeriodOperations periods, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await periods.List(year, ct)))).WithResource("gl.periods", "list", "read");
        api.MapGet("/periods/{id:guid}", async (Guid id, GlPeriodOperations periods, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await periods.Detail(id, ct)))).WithResource("gl.periods", "show", "read");
        api.MapGet("/period-history", async (int year, int? limit, int? offset, GlPeriodOperations periods, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await periods.History(year, limit ?? 100, offset ?? 0, ct)))).WithResource("gl.period-history", "history", "read");
        api.MapPost("/fiscal-years", async (FiscalYearRequest r, GlPeriodOperations periods, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await periods.CreateYear(r.CommandId, r.Year, ct)))).WithResource("gl.periods", "create-year", "write");
        foreach (var action in new[] { "open", "restrict", "close", "reopen", "permanently-close" })
        {
            api.MapPost("/periods/{id:guid}/" + action, async (Guid id, PeriodTransitionRequest r, GlPeriodOperations periods, CancellationToken ct) =>
            {
                Require(r.CommandId, r.ExpectedVersion);
                var result = action switch
                {
                    "open" => await periods.Open(r.CommandId, id, r.ExpectedVersion, r.Reason, ct),
                    "restrict" => await periods.Restrict(r.CommandId, id, r.ExpectedVersion, r.Reason, ct),
                    "close" => await periods.Close(r.CommandId, id, r.ExpectedVersion, r.Reason, ct),
                    "reopen" => await periods.Reopen(r.CommandId, id, r.ExpectedVersion, r.Reason, ct),
                    _ => await periods.PermanentlyClose(r.CommandId, id, r.ExpectedVersion, r.Reason, ct)
                };
                return Results.Ok(ApiDocument<object>.Create(result));
            }).WithResource("gl.periods", action, "write");
        }
        api.MapPost("/journals/{id:guid}/postings", async (Guid id, JournalAppendRequest r, JournalMaintenance journals, CancellationToken ct) =>
        {
            Require(r.CommandId, r.ExpectedVersion);
            return Results.Ok(ApiDocument<object>.Create(await journals.Append(new(id, r.ExpectedVersion, r.Account, r.Debit, r.Credit, r.CommandId, r.DimensionSetId), ct)));
        }).WithResource("gl.journals", "append", "write", ["gl.accounts"]);
        api.MapPost("/journals/{id:guid}/validate", async (Guid id, JournalCommandRequest r, JournalMaintenance journals, CancellationToken ct) =>
        {
            Require(r.CommandId, r.ExpectedVersion);
            return Results.Ok(ApiDocument<object>.Create(await journals.Validate(new(r.CommandId, id, r.ExpectedVersion), ct)));
        }).WithResource("gl.journals", "validate", "write");
        api.MapPost("/journals/{id:guid}/post", async (Guid id, JournalCommandRequest r, JournalMaintenance journals, CancellationToken ct) =>
        {
            Require(r.CommandId, r.ExpectedVersion);
            return Results.Ok(ApiDocument<object>.Create(await journals.Post(new(id, r.ExpectedVersion, r.CommandId), ct)));
        }).WithResource("gl.journals", "post", "write", ["gl.postings", "gl.periods"]);
        api.MapPost("/journals/{id:guid}/cancel", async (Guid id, JournalCommandRequest r, JournalMaintenance journals, CancellationToken ct) =>
        {
            Require(r.CommandId, r.ExpectedVersion);
            return Results.Ok(ApiDocument<object>.Create(await journals.Cancel(new(r.CommandId, id, r.ExpectedVersion, r.Reason ?? ""), ct)));
        }).WithResource("gl.journals", "cancel", "write");
        api.MapPost("/journals/{id:guid}/reverse", async (Guid id, JournalReverseRequest r, JournalMaintenance journals, CancellationToken ct) =>
        {
            Require(r.CommandId, r.ExpectedVersion);
            return Results.Ok(ApiDocument<object>.Create(await journals.Reverse(new(r.CommandId, id, r.ExpectedVersion, r.ReversalJournalId, r.AccountingDate, r.Reason), ct)));
        }).WithResource("gl.journals", "reverse", "write", ["gl.postings", "gl.periods"]);
        api.MapGet("/dimensions", async (DimensionOperations dimensions, CancellationToken ct) => Results.Ok(ApiDocument<object>.Create(await dimensions.List(ct)))).WithResource("gl.dimensions", "list", "read");
        api.MapPost("/dimensions", async (CreateDimension r, DimensionOperations dimensions, CancellationToken ct) => Results.Ok(ApiDocument<object>.Create(await dimensions.Create(r, ct)))).WithResource("gl.dimensions", "create", "write");
        api.MapPost("/dimension-values", async (CreateDimensionValue r, DimensionOperations dimensions, CancellationToken ct) => Results.Ok(ApiDocument<object>.Create(await dimensions.CreateValue(r, ct)))).WithResource("gl.dimensions", "create-value", "write");
        api.MapPost("/dimension-sets", async (ResolveDimensionSet r, DimensionOperations dimensions, CancellationToken ct) => Results.Ok(ApiDocument<object>.Create(await dimensions.Resolve(r, ct)))).WithResource("gl.dimensions", "resolve-set", "write");
        api.MapPost("/dimensions/activation", async (SetDimensionActivation r, DimensionOperations dimensions, CancellationToken ct) => Results.Ok(ApiDocument<object>.Create(await dimensions.Activate(r, ct)))).WithResource("gl.dimensions", "activate", "write");
        api.MapPost("/dimension-values/activation", async (SetDimensionActivation r, DimensionOperations dimensions, CancellationToken ct) => Results.Ok(ApiDocument<object>.Create(await dimensions.ActivateValue(r, ct)))).WithResource("gl.dimensions", "activate-value", "write");
        endpoints.MapFinancialReports();
        return endpoints;
    }
    private static void Require(Guid command, Guid version)
    {
        if (command == Guid.Empty || version == Guid.Empty) throw new ArgumentException("Nonempty command and expected-version UUIDs are required.");
    }
}
