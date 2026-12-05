using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.PaymentTerms;

public enum PaymentTermKind { Prepay, NetDays }
public sealed record TermSnapshot(Guid Id, string Code, PaymentTermKind Kind, int Days)
{
    public DateOnly DueDate(DateOnly invoiceDate) => invoiceDate.AddDays(Kind == PaymentTermKind.NetDays ? Days : 0);
}
public sealed class PaymentTerm : Entity<Guid>
{
    public static readonly Guid PrepayId = Guid.Parse("766d9017-5d47-4fa5-86df-52acf62b2c00");
    private PaymentTerm() { }
    public PaymentTerm(string code, string description, PaymentTermKind kind, int days = 0)
    {
        Code = NormalizeCode(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        if (description.Length > 200 || !Enum.IsDefined(kind) || days is < 0 or > 3650 || kind == PaymentTermKind.Prepay && days != 0)
            throw new ArgumentException("Invalid payment-term description, kind or day count.");
        Id = Guid.NewGuid(); Description = description.Trim(); Kind = kind; Days = days;
    }
    public string Code { get; private set; } = "";
    public string Description { get; private set; } = "";
    public PaymentTermKind Kind { get; private set; }
    public int Days { get; private set; }
    public TermSnapshot Snapshot() => new(Id, Code, Kind, Days);
    public static TermSnapshot Prepay => new(PrepayId, "PREPAY", PaymentTermKind.Prepay, 0);
    public static string NormalizeCode(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        var value = code.Trim().ToUpperInvariant();
        if (value.Length > 50 || !char.IsAsciiLetterOrDigit(value[0]) || value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')))
            throw new ArgumentException("Term code must contain at most 50 ASCII letters, digits, hyphens or underscores.");
        return value;
    }
}
public sealed class PaymentTermsDbContext(DbContextOptions<PaymentTermsDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "payment_terms";
    protected override string? DefaultSchema => Schema;
    public DbSet<PaymentTerm> Terms => Set<PaymentTerm>();
    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        if (ChangeTracker.Entries<PaymentTerm>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Payment-term definitions are retained and immutable; define a new code.");
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }
    protected override void ConfigureModel(ModelBuilder model)
    {
        PaymentTermMapping.Configure(model.Entity<PaymentTerm>());
        model.Entity<PaymentTerm>().HasData(new {
            Id = PaymentTerm.PrepayId, Code = "PREPAY", Description = "Payment before fulfillment",
            Kind = PaymentTermKind.Prepay, Days = 0,
            CreatedAt = new DateTimeOffset(2026, 10, 20, 0, 0, 0, TimeSpan.Zero), CreatedBy = "payment-terms-bootstrap",
            Version = Guid.Parse("766d9017-5d47-4fa5-86df-52acf62b2c01")
        });
    }
}
public static class PaymentTermMapping
{
    public static void Configure(EntityTypeBuilder<PaymentTerm> b, bool reference = false)
    {
        b.ToTable("terms", PaymentTermsDbContext.Schema, t =>
        {
            if (reference) t.ExcludeFromMigrations();
            t.HasCheckConstraint("ck_payment_term_values", "kind IN (0,1) AND days BETWEEN 0 AND 3650 AND (kind <> 0 OR days = 0) AND btrim(code) <> '' AND btrim(description) <> ''");
        });
        b.HasKey(e => e.Id); b.Property(e => e.Id).ValueGeneratedNever();
        b.Property(e => e.Code).HasMaxLength(50); b.Property(e => e.Description).HasMaxLength(200);
        b.HasIndex(e => e.Code).IsUnique();
        foreach (var p in b.Metadata.GetProperties()) p.SetColumnName(Snake(p.Name));
    }
    public static string Snake(string value) => string.Concat(value.Select((c, i) => char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
}
public sealed record CreditCheck(string TermCode, decimal Limit, decimal Exposure, decimal OrderTotal, decimal Funded, bool Prepay)
{
    public Guid TermId { get; init; }
    public Guid? PolicyVersion { get; init; }
    public DateOnly AsOf { get; init; }
    public decimal Headroom => Limit - Exposure;
    public bool CreditAllowed => Prepay || Exposure <= Limit;
    public bool ReleaseAllowed => Prepay ? Funded >= OrderTotal : Exposure <= Limit;
}
