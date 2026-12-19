using DERP.Web.Operations;
using DERP.Abstractions;
using DERP.Abstractions.Runtime;
using DERP.Planning;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Api;

/// <summary>Shared HTTP operation translation. Unexpected/infrastructure failures remain 500s.</summary>
public sealed class OperationHttpFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        try
        {
            if (!HttpMethods.IsGet(context.HttpContext.Request.Method))
                await antiforgery.ValidateRequestAsync(context.HttpContext);
            using var execution = OperationExecution.BeginOrigin(OperationInterface.Http, OperationHost.Server);
            return await next(context);
        }
        catch (AntiforgeryValidationException) { return Results.Problem(statusCode: 400, title: "A valid antiforgery token is required."); }
        catch (BulkRefreshInterruptedException ex)
        {
            return Results.Json(new { title = ex.Message, status = 500, partial = ex.Partial },
                statusCode: 500, contentType: "application/problem+json");
        }
        catch (DERP.Stock.StockBlockedException ex)
        {
            return Results.Json(new { title = "Stock posting blocked.", status = 409, evaluation = ex.Evaluation },
                statusCode: 409, contentType: "application/problem+json");
        }
        catch (OperationBlockedException ex)
        {
            return Results.Json(new { title = "Operation blocked.", status = 409, evaluation = ex.Evaluation },
                statusCode: 409, contentType: "application/problem+json");
        }
        catch (UnauthorizedAccessException) { return Results.Problem(statusCode: 403, title: "Operation access denied."); }
        catch (DERP.EdiIntegration.EdiProcessingException ex)
        {
            var status = ex.Code is "transient-processing-failure" or "processing-outcome-unknown" ? 503
                : ex.Code == "processing-confirmation-required" ? 400 : 409;
            return Results.Problem(statusCode: status, title: ex.Message, type: "urn:derp:problem:edi:" + ex.Code,
                extensions: new Dictionary<string, object?> { ["code"] = ex.Code, ["reference"] = ex.Reference });
        }
        catch (KeyNotFoundException) { return Results.Problem(statusCode: 404, title: "Resource was not found."); }
        catch (ArgumentException ex) { return Results.Problem(statusCode: 400, title: ex.Message); }
        catch (DbUpdateConcurrencyException) { return Results.Problem(statusCode: 409, title: "Resource changed; reload before retrying."); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" or "23503" or "23514" })
        { return Results.Problem(statusCode: 409, title: "A database constraint rejected this operation."); }
        catch (PostgresException ex) when (ex.SqlState is "23505" or "23503" or "23514")
        { return Results.Problem(statusCode: 409, title: "A database invariant rejected this operation."); }
        catch (InvalidOperationException ex) { return Results.Problem(statusCode: 409, title: ex.Message); }
    }
}
