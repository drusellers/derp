using System.Data;
using DERP.Abstractions;
using DERP.Configuration;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Llm;

public static class LlmPolicy
{
    public static bool Identifier(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Length <= max && !value.Any(char.IsControl);
    public static string Scope(string value)
    {
        var result = ConfigurationKeys.NormalizeEnvironmentName(value);
        if (!Identifier(result, 100)) throw new ArgumentException("An explicit environment (1–100 characters) is required.");
        return result;
    }
    public static string Endpoint(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        if (!LlmOptions.ValidBaseUrl(value)) throw new ArgumentException("Invalid HTTPS API root.");
        return new Uri(value).AbsoluteUri.TrimEnd('/');
    }
    public static string Name(string value)
    {
        if (!Identifier(value, 100)) throw new ArgumentException("Names must contain 1–100 single-line characters.");
        return value.Trim();
    }
}

public sealed class LlmStore(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor, IOperationAuthorizer authorizer)
{
    public TimeProvider Clock => clock;
    public async Task Require(string permission, bool writes, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(permission, Guid.Empty, ct)) throw new UnauthorizedAccessException("LLM operation denied.");
        if (writes && !LlmPolicy.Identifier(actor.ActorId, 200)) throw new ArgumentException("A valid audit actor is required.");
    }
    public ValueTask<NpgsqlConnection> Open(CancellationToken ct) => source.OpenConnectionAsync(ct);
    public LlmDbContext Context(NpgsqlConnection connection) => new(new DbContextOptionsBuilder<LlmDbContext>()
        .UseNpgsql(connection).AddInterceptors(new AuditingSaveChangesInterceptor(clock, actor)).Options);

    public async Task<T> Transaction<T>(Func<LlmDbContext, CancellationToken, Task<T>> work, CancellationToken ct,
        IsolationLevel isolation = IsolationLevel.Serializable)
    {
        for (var attempt = 0; ; attempt++)
        {
            await using var connection = await Open(ct);
            await using var transaction = await connection.BeginTransactionAsync(isolation, ct);
            await using var db = Context(connection);
            await db.Database.UseTransactionAsync(transaction, ct);
            try
            {
                var result = await work(db, ct);
                await transaction.CommitAsync(ct);
                return result;
            }
            catch (Exception ex) when (attempt < 3 && Retryable(ex)) { }
        }
    }
    private static bool Retryable(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
            if (e is PostgresException { SqlState: "40001" or "40P01" or "23505" }) return true;
        return false;
    }
}
