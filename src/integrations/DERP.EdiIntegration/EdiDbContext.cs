using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.EdiIntegration;

public sealed class EdiDbContext(DbContextOptions<EdiDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "edi";
    protected override string? DefaultSchema => Schema;
    protected override IEnumerable<System.Reflection.Assembly> ModelConfigurationAssemblies => []; // Configured explicitly below.
    public DbSet<PartnerEnrollment> Partners => Set<PartnerEnrollment>();
    public DbSet<EdiDocument> Documents => Set<EdiDocument>();
    public DbSet<EdiTransaction> Transactions => Set<EdiTransaction>();
    public DbSet<EdiProcessingAttempt> ProcessingAttempts => Set<EdiProcessingAttempt>();
    public DbSet<PartnerItemReference> ItemReferences => Set<PartnerItemReference>();
    public DbSet<PartnerLocationReference> LocationReferences => Set<PartnerLocationReference>();

    protected override void ConfigureModel(ModelBuilder model)
    {
        EdiDocumentModel.Configure(model);
        PartnerReferenceModel.Configure(model);
        var b = model.Entity<PartnerEnrollment>();
        b.ToTable("partners", t =>
        {
            t.HasCheckConstraint("ck_edi_partner_role", "(role = 'Vendor' AND vendor_id IS NOT NULL AND customer_id IS NULL) OR (role = 'Customer' AND customer_id IS NOT NULL AND vendor_id IS NULL) OR (role = 'Unlinked' AND vendor_id IS NULL AND customer_id IS NULL)");
            t.HasCheckConstraint("ck_edi_partner_code", "code = upper(btrim(code)) AND code <> ''");
            t.HasCheckConstraint("ck_edi_partner_name", "btrim(name) <> ''");
        });
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.Property(p => p.Code).HasMaxLength(50).IsRequired();
        b.Property(p => p.Name).HasMaxLength(200).IsRequired();
        b.Property(p => p.Role).HasMaxLength(20).IsRequired();
        b.HasIndex(p => p.Code).IsUnique();
        b.HasIndex(p => p.VendorId).IsUnique();
        b.HasIndex(p => p.CustomerId).IsUnique();
        b.HasOne<CustomerReference>().WithMany().HasForeignKey(p => p.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<VendorReference>().WithMany().HasForeignKey(p => p.VendorId).OnDelete(DeleteBehavior.Restrict);
        b.OwnsOne(p => p.Agreement, a =>
        {
            a.Property(p => p.LocalQualifier).HasMaxLength(2).IsRequired();
            a.Property(p => p.LocalInterchangeId).HasMaxLength(15).IsRequired();
            a.Property(p => p.LocalApplicationId).HasMaxLength(15).IsRequired();
            a.Property(p => p.RemoteQualifier).HasMaxLength(2).IsRequired();
            a.Property(p => p.RemoteInterchangeId).HasMaxLength(15).IsRequired();
            a.Property(p => p.RemoteApplicationId).HasMaxLength(15).IsRequired();
            a.Property(p => p.InterchangeVersion).HasMaxLength(5).IsRequired();
            a.Property(p => p.GroupVersion).HasMaxLength(30).IsRequired();
            a.Property(p => p.UsageIndicator).HasMaxLength(1).IsRequired();
            a.Property(p => p.TransactionSets).HasColumnType("text[]").IsRequired();
        });
        b.Navigation(p => p.Agreement).IsRequired();
        foreach (var property in b.Metadata.GetProperties())
            property.SetColumnName(System.Text.RegularExpressions.Regex.Replace(property.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());

        model.Entity<CustomerReference>(c =>
        {
            c.ToTable("customers", "customers", t => t.ExcludeFromMigrations());
            c.HasKey(x => x.Id);
            c.Property(x => x.Id).HasColumnName("id");
        });
        model.Entity<VendorReference>(v =>
        {
            v.ToTable("vendors", "vendors", t => t.ExcludeFromMigrations());
            v.HasKey(x => x.Id);
            v.Property(x => x.Id).HasColumnName("id");
        });
    }

    private void Retain()
    {
        ChangeTracker.DetectChanges();
        if (ChangeTracker.Entries().Any(e => e.State == EntityState.Deleted &&
            e.Entity is EdiDocument or EdiTransaction or EdiProcessingAttempt or PartnerItemReference or PartnerLocationReference))
            throw new InvalidOperationException("Retain EDI documents, transactions and processing history.");
        foreach (var entry in ChangeTracker.Entries<EdiDocument>().Where(e => e.State == EntityState.Modified))
            if (entry.Properties.Any(p => p.IsModified && p.Metadata.Name is nameof(EdiDocument.RawPayload)
                or nameof(EdiDocument.ContentHash) or nameof(EdiDocument.Source) or nameof(EdiDocument.OriginalFilename)
                or nameof(EdiDocument.ReceivedAt) or nameof(EdiDocument.ReceivedBy) or nameof(EdiDocument.Direction)))
                throw new InvalidOperationException("Original EDI receipt evidence is immutable.");
        if (ChangeTracker.Entries<EdiTransaction>().Any(e => e.State == EntityState.Modified &&
            e.OriginalValues.GetValue<string>(nameof(EdiTransaction.ProcessingStatus)) == EdiProcessingStatus.Processed))
            throw new InvalidOperationException("Processed EDI transaction evidence is immutable.");
        if (ChangeTracker.Entries<EdiProcessingAttempt>().Any(e => e.State == EntityState.Modified &&
            e.OriginalValues.GetValue<DateTimeOffset?>(nameof(EdiProcessingAttempt.CompletedAt)) is not null))
            throw new InvalidOperationException("Completed EDI processing attempts are immutable.");
        if (ChangeTracker.Entries<PartnerEnrollment>().Any(e => e.State == EntityState.Deleted))
            throw new InvalidOperationException("Retain trading partners; deactivate instead of deleting.");
    }
    public override int SaveChanges(bool acceptAllChangesOnSuccess) { Retain(); return base.SaveChanges(acceptAllChangesOnSuccess); }
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    { Retain(); return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct); }
    private sealed class CustomerReference { public Guid Id { get; set; } }
    private sealed class VendorReference { public Guid Id { get; set; } }
}

public static class EdiServiceCollectionExtensions
{
    public static IServiceCollection AddDerpEdiIntegration(this IServiceCollection services, Action<DerpDataOptions> configure)
    {
        services.AddDerpDbContext<EdiDbContext>(options =>
        {
            configure(options);
            // Import owns one explicit transaction. Never replay individual EF statements within it.
            options.EnableRetryOnFailure = false;
        });
        services.AddScoped<PartnerOperations>();
        services.AddScoped<PurchaseOrderX12Preview>();
        services.AddScoped<Inbound850Operations>();
        services.AddScoped<EdiDocumentOperations>();
        services.AddScoped<IInboundEdiProcessor, Inbound850Processor>();
        services.AddScoped<EdiProcessingOperations>();
        services.AddScoped<PartnerReferenceOperations>();
        services.AddScoped<EdiWorkspaceOperations>();
        return services;
    }
}
