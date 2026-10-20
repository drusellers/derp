using System.Collections.Immutable;

namespace DERP.DataLoader;

public sealed class DataLoadOutcomeUnknownException(Exception cause)
    : InvalidOperationException("Load commit outcome is unknown. Inspect the target database before rerunning; no automatic retry was attempted.", cause);

public enum LoadMode { InsertOnly, UpdateOnly, Upsert }
public enum ChangeKind { Inserted, Updated, Unchanged, Skipped }
public sealed record LoadOptions(LoadMode Mode = LoadMode.Upsert, string? Environment = null);
public sealed record RecordChange(string Type, string Key, ChangeKind Kind, string? Reason, SourceRecord Source);
public sealed record TypeCounts(string Type, int Inserted, int Updated, int Unchanged, int Skipped);
public sealed record ResolvedPosting(string Key, string? AccountNumber, Guid? AccountId, string? SourceEnvironment);
public sealed record LoadResult(CompanyInput Company, LoadMode Mode, string Environment, bool Committed,
    ImmutableArray<RecordChange> Changes, ImmutableArray<TypeCounts> Counts, ImmutableArray<ResolvedPosting> PostingAccounts)
{
    public bool PostingReady => PostingAccounts.All(r => r.AccountId is not null);
}

/// <summary>Pure, one-time public-key indexing. Lookups and newly allocated identities never perform I/O.</summary>
internal sealed class RecordResolver<T>(IEnumerable<T> records, Func<T, string> key) where T : class
{
    private readonly Dictionary<string, T> records = records.ToDictionary(key, StringComparer.Ordinal);
    public T? Find(string key) => records.GetValueOrDefault(key);
    public void Add(string key, T record) => records.Add(key, record);
    public IEnumerable<T> Values => records.Values;
}
