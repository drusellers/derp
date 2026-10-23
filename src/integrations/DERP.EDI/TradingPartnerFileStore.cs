using System.Text.Json;

namespace DERP.EDI;

public sealed record TradingPartnerEnrollment(TradingPartner Partner, Guid Version, bool IsActive,
    DateTimeOffset UpdatedAt, string UpdatedBy);

/// <summary>Single-host offline setup. Atomic catalog replacement under an exclusive file lock; no transport or ERP effects.</summary>
public sealed class TradingPartnerFileStore(string directory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string root = Path.GetFullPath(directory);

    public IReadOnlyList<TradingPartnerEnrollment> List()
    {
        var path = Path.Combine(root, "partners.json");
        if (!File.Exists(path)) return [];
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        return JsonSerializer.Deserialize<List<TradingPartnerEnrollment>>(stream, Json)
            ?? throw new InvalidDataException("The EDI partner catalog is empty or invalid.");
    }

    public TradingPartnerEnrollment Save(TradingPartner partner, Guid expectedVersion, bool isActive, string actor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        partner.Validate();
        if (partner.Code != partner.Code.Trim() || partner.Name != partner.Name.Trim() || partner.Code.Length > 50 || partner.Name.Length > 200)
            throw new ArgumentException("Use a trimmed partner code (up to 50 characters) and name (up to 200 characters).");
        Directory.CreateDirectory(root);
        // Fail closed on contention, including across processes. Caller can retry without losing input.
        using var gate = new FileStream(Path.Combine(root, "partners.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var rows = List().ToList();
        var current = rows.SingleOrDefault(x => x.Partner.Id == partner.Id);
        if ((current?.Version ?? Guid.Empty) != expectedVersion)
            throw new InvalidOperationException("This partner profile changed. Reload it before saving again.");
        if (rows.Any(x => x.Partner.Id != partner.Id && string.Equals(x.Partner.Code, partner.Code, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("That partner code is already in use. Choose another code.");
        var saved = new TradingPartnerEnrollment(partner, Guid.NewGuid(), isActive, DateTimeOffset.UtcNow, actor);
        rows.RemoveAll(x => x.Partner.Id == partner.Id);
        rows.Add(saved);
        var temporary = Path.Combine(root, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, rows, Json);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, Path.Combine(root, "partners.json"), overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        return saved;
    }
}
