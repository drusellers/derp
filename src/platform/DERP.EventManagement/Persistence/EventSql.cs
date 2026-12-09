using System.Data;
using System.Data.Common;
using Npgsql;
using NpgsqlTypes;

namespace DERP.EventManagement;

internal static class EventSql
{
    internal static NpgsqlTransaction Transaction(DbTransaction transaction)
    {
        if (transaction is not NpgsqlTransaction native)
            throw new InvalidOperationException("Event operations require the caller's active native PostgreSQL transaction.");
        // Npgsql's public getter checks disposed/completed state without issuing SQL.
        _ = native.IsolationLevel;
        if (native.Connection is null || native.Connection.State != ConnectionState.Open)
            throw new InvalidOperationException("Event operations require the caller's active native PostgreSQL transaction.");
        return native;
    }
    internal static NpgsqlCommand Command(NpgsqlTransaction transaction, string sql) => new(sql, transaction.Connection, transaction);
    internal static void Add(this NpgsqlCommand command, string name, object? value, NpgsqlDbType? type = null)
    {
        if (type is { } dbType) command.Parameters.Add(new NpgsqlParameter(name, dbType) { Value = value ?? DBNull.Value });
        else command.Parameters.AddWithValue(name, value ?? throw new ArgumentException("Nullable SQL parameters require an explicit type."));
    }
}
