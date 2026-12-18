namespace DERP.DatabaseAdministration;

public static class DatabasePermissions
{
    public const string Health = "database.read-health";
    public const string Activity = "database.read-activity";
    public const string Queries = "database.read-queries";
    public const string QueryText = "database.read-query-text";
    public const string Catalog = "database.read-catalog";

    public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(new[] { Health, Activity, Queries, QueryText, Catalog });
}

public sealed class DatabaseMonitoringOptions(string? connectionString = null, bool enableQueryText = false)
{
    internal string? ConnectionString { get; } = connectionString;
    public bool EnableQueryText { get; } = enableQueryText;
}

public sealed class DatabaseUnavailableException(string code) : Exception("Database diagnostics are unavailable.")
{
    public string Code { get; } = code;
}

public sealed record DatabaseSample(string Database, DateTimeOffset CollectedAt);
public sealed record DiagnosticPage<T>(DatabaseSample Sample, IReadOnlyList<T> Rows, int Limit, int Offset, bool HasMore, bool ScanTruncated = false);
public sealed record ServerHealth(string Version, DateTimeOffset StartedAt, int? ServerClientConnections, int MaxConnections,
    long SizeBytes, long Committed, long RolledBack, DateTimeOffset? StatisticsReset, double? BufferHitRatio);
public sealed record ActivityHealth(int Active, int Idle, int IdleInTransaction, int Other, int WaitingForLock);
public sealed record DatabaseStatus(DatabaseSample Sample, ServerHealth Server, ActivityHealth? Activity, string? ActivityUnavailable);
public sealed record SessionSummary(string Key, int Pid, DateTimeOffset StartedAt, string HostRole,
    string? DatabaseRole, string? State, DateTimeOffset? TransactionStartedAt, string? WaitType, string? WaitEvent);
public sealed record SessionDetails(DatabaseSample Sample, SessionSummary Session, IReadOnlyList<Blocker> Blockers);
public sealed record HostConnections(string HostRole, int Count);
public sealed record ActivitySnapshot(DiagnosticPage<SessionSummary> Sessions, ActivityHealth Totals, IReadOnlyList<HostConnections> Hosts);
public sealed record Blocker(string Kind, string? SessionKey, int? Pid);
public sealed record BlockingSession(SessionSummary Session, IReadOnlyList<Blocker> Blockers, DateTimeOffset? WaitingSince);
public sealed record LockTypeCount(string Type, long Granted, long Waiting);
public sealed record LockSnapshot(DiagnosticPage<BlockingSession> Waiting, IReadOnlyList<LockTypeCount> LockTypes, long Deadlocks, DateTimeOffset? StatisticsReset);
public sealed record StatementSummary(string Key, string QueryId, uint UserOid, bool TopLevel, long Calls, long Rows,
    double TotalExecutionMs, double MeanExecutionMs, double MaximumExecutionMs, long SharedBlocksRead, long TemporaryBlocksWritten, decimal WalBytes);
public sealed record StatementSnapshot(DiagnosticPage<StatementSummary> Statements, DateTimeOffset? StatisticsReset);
public sealed record StatementDetails(DatabaseSample Sample, StatementSummary Statement, DateTimeOffset? StatisticsReset, string? StatementText);
public sealed record TableSizes(long HeapBytes, long IndexBytes, long ToastBytes, long TotalBytes);
public sealed record TableSummary(string Key, string Schema, string Name, string? Module, TableSizes Size,
    long EstimatedLiveRows, long EstimatedDeadRows, long SequentialScans, long IndexScans,
    DateTimeOffset? LastVacuum, DateTimeOffset? LastAnalyze, int TransactionIdAge);
public sealed record TableDetails(DatabaseSample Sample, TableSummary Table);
public sealed record SchemaStorage(string Schema, string? Module, TableSizes Size);
public sealed record StorageSnapshot(DiagnosticPage<TableSummary> Tables, long DatabaseBytes, IReadOnlyList<SchemaStorage> Schemas, bool RelationScanTruncated);
public sealed record MigrationContextStatus(string Schema, string Context, string? Module, string Status,
    IReadOnlyList<string> Applied, IReadOnlyList<string> Pending, IReadOnlyList<string> Unknown);
public sealed record MigrationSnapshot(DatabaseSample Sample, IReadOnlyList<MigrationContextStatus> Contexts);
public sealed record ExtensionStatus(string Name, string? InstalledVersion, string? AvailableVersion, string Status, string? Capability);
public sealed record ExtensionSnapshot(DatabaseSample Sample, IReadOnlyList<ExtensionStatus> Extensions);

public interface IDatabaseDiagnostics
{
    Task<DatabaseStatus> Status(CancellationToken ct = default);
    Task<ActivitySnapshot> Activity(int limit = 50, int offset = 0, CancellationToken ct = default);
    Task<SessionDetails> Session(string key, CancellationToken ct = default);
    Task<StatementSnapshot> Statements(string sort = "total-time", int limit = 50, int offset = 0, CancellationToken ct = default);
    Task<StatementDetails> Statement(string key, bool includeText = false, CancellationToken ct = default);
    Task<LockSnapshot> Locks(int limit = 50, int offset = 0, CancellationToken ct = default);
    Task<StorageSnapshot> Storage(string? schema = null, int limit = 50, int offset = 0, CancellationToken ct = default);
    Task<DiagnosticPage<TableSummary>> Tables(string? schema = null, int limit = 50, int offset = 0, CancellationToken ct = default);
    Task<TableDetails> Table(string key, CancellationToken ct = default);
    Task<MigrationSnapshot> Migrations(CancellationToken ct = default);
    Task<ExtensionSnapshot> Extensions(CancellationToken ct = default);
}
