using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace DERP.Data;

/// <summary>One shared interceptor covers DI and directly constructed DERP contexts; disabled capture is a no-op.</summary>
public sealed class DerpCommandInterceptor : DbCommandInterceptor
{
    public static readonly DerpCommandInterceptor Instance = new();
    private static void Start(DbCommand command, CommandEventData data, bool suppressed, string kind)
    {
        if (!suppressed) DbRequestDiagnostics.Current?.Start(data.CommandId, command.CommandText, kind);
    }
    private static void End(CommandEndEventData data, string? error = null) =>
        DbRequestDiagnostics.Current?.End(data.CommandId, data.Duration, error);

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand c, CommandEventData d, InterceptionResult<DbDataReader> r)
    { Start(c, d, r.HasResult, "reader"); return r; }
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand c, CommandEventData d, InterceptionResult<DbDataReader> r, CancellationToken ct = default)
    { Start(c, d, r.HasResult, "reader"); return ValueTask.FromResult(r); }
    public override DbDataReader ReaderExecuted(DbCommand c, CommandExecutedEventData d, DbDataReader r)
    { End(d); return r; }
    public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand c, CommandExecutedEventData d, DbDataReader r, CancellationToken ct = default)
    { End(d); return ValueTask.FromResult(r); }

    public override InterceptionResult<int> NonQueryExecuting(DbCommand c, CommandEventData d, InterceptionResult<int> r)
    { Start(c, d, r.HasResult, "nonquery"); return r; }
    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand c, CommandEventData d, InterceptionResult<int> r, CancellationToken ct = default)
    { Start(c, d, r.HasResult, "nonquery"); return ValueTask.FromResult(r); }
    public override int NonQueryExecuted(DbCommand c, CommandExecutedEventData d, int r)
    { End(d); return r; }
    public override ValueTask<int> NonQueryExecutedAsync(DbCommand c, CommandExecutedEventData d, int r, CancellationToken ct = default)
    { End(d); return ValueTask.FromResult(r); }

    public override InterceptionResult<object> ScalarExecuting(DbCommand c, CommandEventData d, InterceptionResult<object> r)
    { Start(c, d, r.HasResult, "scalar"); return r; }
    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand c, CommandEventData d, InterceptionResult<object> r, CancellationToken ct = default)
    { Start(c, d, r.HasResult, "scalar"); return ValueTask.FromResult(r); }
    public override object? ScalarExecuted(DbCommand c, CommandExecutedEventData d, object? r)
    { End(d); return r; }
    public override ValueTask<object?> ScalarExecutedAsync(DbCommand c, CommandExecutedEventData d, object? r, CancellationToken ct = default)
    { End(d); return ValueTask.FromResult(r); }

    public override void CommandFailed(DbCommand c, CommandErrorEventData d) => End(d, "failed");
    public override Task CommandFailedAsync(DbCommand c, CommandErrorEventData d, CancellationToken ct = default)
    { End(d, "failed"); return Task.CompletedTask; }
    public override void CommandCanceled(DbCommand c, CommandEndEventData d) => End(d, "cancelled");
    public override Task CommandCanceledAsync(DbCommand c, CommandEndEventData d, CancellationToken ct = default)
    { End(d, "cancelled"); return Task.CompletedTask; }
}
