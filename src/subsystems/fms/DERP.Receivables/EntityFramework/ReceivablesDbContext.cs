using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Receivables;

public sealed class ReceivablesDbContext(DbContextOptions<ReceivablesDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "receivables";
    internal bool FundingWorkflow { get; set; }
    protected override string? DefaultSchema => Schema;
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceTax> InvoiceTaxes => Set<InvoiceTax>();
    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();
    public DbSet<Receipt> Receipts => Set<Receipt>();
    public DbSet<ReceiptApplication> Applications => Set<ReceiptApplication>();

    public DbSet<CustomerFinancialSettings> FinancialSettings => Set<CustomerFinancialSettings>();
    public DbSet<OrderFinancialTerms> OrderTerms => Set<OrderFinancialTerms>();
    public DbSet<OrderFunding> OrderFunding => Set<OrderFunding>();

    protected override void ConfigureModel(ModelBuilder model)
    {
        DERP.PaymentTerms.PaymentTermMapping.Configure(model.Entity<DERP.PaymentTerms.PaymentTerm>(), reference: true);
        Reference<LedgerReference>(model, "gl", "ledgers");
        var settings = model.Entity<CustomerFinancialSettings>(); Columns(settings, "financial_settings");
        settings.HasOne<LedgerReference>().WithMany().HasForeignKey(e => e.LedgerId).OnDelete(DeleteBehavior.Restrict);
        settings.Property(e => e.CreditLimit).HasPrecision(19, 2);
        settings.HasOne<CustomerReference>().WithMany().HasForeignKey(e => e.Id).OnDelete(DeleteBehavior.Restrict);
        settings.HasOne<DERP.PaymentTerms.PaymentTerm>().WithMany().HasForeignKey(e => e.DefaultTermId).OnDelete(DeleteBehavior.Restrict);
        settings.ToTable(t => t.HasCheckConstraint("ck_credit_limit", "credit_limit >= 0 AND credit_limit <> 'NaN'::numeric"));
        var terms = model.Entity<OrderFinancialTerms>(); Columns(terms, "order_terms");
        terms.Property(e => e.TermsJson).HasColumnType("jsonb");
        terms.HasOne<OrderReference>().WithMany().HasForeignKey(e => e.Id).OnDelete(DeleteBehavior.Restrict);
        var funding = model.Entity<OrderFunding>(); Columns(funding, "order_funding");
        funding.Property(e => e.Method).HasMaxLength(50);
        funding.HasOne<OrderReference>().WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.Restrict);
        funding.HasOne<Receipt>().WithMany().HasForeignKey(e => e.ReceiptId).OnDelete(DeleteBehavior.Restrict);
        funding.HasIndex(e => e.ReceiptId).IsUnique();
        funding.ToTable(t => t.HasCheckConstraint("ck_funding_method", "btrim(method) <> ''"));

        Reference<CustomerReference>(model, "customers", "customers");
        Reference<OrderReference>(model, "sales", "sales_orders");
        Reference<TaxReference>(model, "sales", "sales_orders_tax");
        Reference<TaxCalculationReference>(model, "sales", "sales_order_tax_calculations");
        Reference<OrderLineReference>(model, "sales", "sales_order_lines");
        Reference<ItemReference>(model, "inventory", "items");
        Reference<JournalReference>(model, "gl", "journal_entries");
        model.HasSequence<long>("invoice_number_seq", Schema);
        model.HasSequence<long>("receipt_number_seq", Schema);

        var invoices = model.Entity<Invoice>();
        Columns(invoices, "invoices");
        Number(invoices, "invoice_number_seq");
        invoices.Property(e => e.CustomerName).HasMaxLength(200).IsRequired();
        invoices.Property(e => e.Total).HasPrecision(19, 2);
        invoices.Property(e => e.PaymentTermsJson).HasColumnType("jsonb");
        invoices.Property(e => e.Subtotal).HasPrecision(19, 2); invoices.Property(e => e.ShippingAmount).HasPrecision(19, 2); invoices.Property(e => e.TaxAmount).HasPrecision(19, 2);
        invoices.HasOne<CustomerReference>().WithMany().HasForeignKey(e => e.CustomerId).OnDelete(DeleteBehavior.Restrict);
        invoices.HasOne<OrderReference>().WithMany().HasForeignKey(e => e.SalesOrderId).OnDelete(DeleteBehavior.Restrict);
        invoices.HasOne<JournalReference>().WithMany().HasForeignKey(e => e.JournalEntryId).OnDelete(DeleteBehavior.Restrict);
        invoices.HasIndex(e => e.JournalEntryId).IsUnique();
        invoices.HasMany(e => e.Lines).WithOne().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        invoices.Navigation(e => e.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        invoices.HasMany(e => e.Taxes).WithOne().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        invoices.Navigation(e => e.Taxes).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
        invoices.Property(e => e.ShipToSnapshotJson).HasColumnType("jsonb"); invoices.Property(e => e.BillToSnapshotJson).HasColumnType("jsonb");
        invoices.HasOne<TaxCalculationReference>().WithMany().HasForeignKey(e => e.TaxCalculationId).OnDelete(DeleteBehavior.Restrict);
        invoices.ToTable(t => t.HasCheckConstraint("ck_invoice_charge_totals", "subtotal >= 0 AND shipping_amount >= 0 AND tax_amount >= 0 AND total = subtotal + shipping_amount + tax_amount"));
        var taxes = model.Entity<InvoiceTax>(); Columns(taxes, "invoice_taxes");
        taxes.Property(e => e.Amount).HasPrecision(19, 2);
        taxes.HasOne<TaxReference>().WithMany().HasForeignKey(e => e.SalesOrderTaxId).OnDelete(DeleteBehavior.Restrict);
        taxes.HasIndex(e => new { e.InvoiceId, e.SalesOrderTaxId }).IsUnique();
        taxes.ToTable(t => t.HasCheckConstraint("ck_invoice_tax_amount", "amount >= 0 AND amount <> 'NaN'::numeric"));
        PostingConstraints(invoices, "invoices", true);
        invoices.Property(e => e.CancelledBy).HasMaxLength(200);
        invoices.Property(e => e.CancellationReason).HasMaxLength(1000);
        invoices.ToTable(t => t.HasCheckConstraint("ck_invoices_cancellation", """
            (status = 2 AND cancelled_at IS NOT NULL AND cancelled_by IS NOT NULL AND btrim(cancelled_by) <> '' AND cancellation_reason IS NOT NULL AND btrim(cancellation_reason) <> '')
            OR (status <> 2 AND cancelled_at IS NULL AND cancelled_by IS NULL AND cancellation_reason IS NULL)
            """));
        invoices.ToTable("invoices", t =>
        {
            t.HasCheckConstraint("ck_invoices_total", "total >= 0 AND total <> 'NaN'::numeric AND (status <> 1 OR total > 0)");
            t.HasCheckConstraint("ck_invoices_dates", "due_date >= invoice_date");
            t.HasCheckConstraint("ck_invoices_name", "btrim(customer_name) <> ''");
        });

        var lines = model.Entity<InvoiceLine>();
        Columns(lines, "invoice_lines");
        lines.Property(e => e.Description).HasMaxLength(200).IsRequired();
        lines.Property(e => e.Quantity).HasPrecision(19, 4);
        lines.Property(e => e.UnitPrice).HasPrecision(19, 4);
        lines.Property(e => e.Amount).HasPrecision(19, 2);
        lines.HasIndex(e => new { e.InvoiceId, e.LineNumber }).IsUnique();
        lines.HasIndex(e => new { e.InvoiceId, e.SalesOrderLineId }).IsUnique();
        lines.HasOne<OrderLineReference>().WithMany().HasForeignKey(e => e.SalesOrderLineId).OnDelete(DeleteBehavior.Restrict);
        lines.HasOne<ItemReference>().WithMany().HasForeignKey(e => e.ItemId).OnDelete(DeleteBehavior.Restrict);
        lines.ToTable("invoice_lines", t =>
        {
            t.HasCheckConstraint("ck_invoice_lines_values", "line_number > 0 AND quantity > 0 AND quantity <> 'NaN'::numeric AND unit_price >= 0 AND unit_price <> 'NaN'::numeric AND amount >= 0 AND amount <> 'NaN'::numeric AND amount = round(quantity * unit_price, 2)");
            t.HasCheckConstraint("ck_invoice_lines_description", "btrim(description) <> ''");
        });

        var receipts = model.Entity<Receipt>();
        Columns(receipts, "receipts");
        Number(receipts, "receipt_number_seq");
        receipts.Property(e => e.Amount).HasPrecision(19, 2);
        receipts.Property(e => e.Reference).HasMaxLength(200).IsRequired();
        receipts.HasOne<CustomerReference>().WithMany().HasForeignKey(e => e.CustomerId).OnDelete(DeleteBehavior.Restrict);
        receipts.HasOne<JournalReference>().WithMany().HasForeignKey(e => e.JournalEntryId).OnDelete(DeleteBehavior.Restrict);
        receipts.HasIndex(e => e.JournalEntryId).IsUnique();
        receipts.HasOne<OrderReference>().WithMany().HasForeignKey(e => e.SourceOrderId).OnDelete(DeleteBehavior.Restrict);
        receipts.HasIndex(e => e.SourceOrderId);
        PostingConstraints(receipts, "receipts");
        receipts.ToTable("receipts", t =>
        {
            t.HasCheckConstraint("ck_receipts_amount", "amount > 0 AND amount <> 'NaN'::numeric");
            t.HasCheckConstraint("ck_receipts_reference", "btrim(reference) <> ''");
        });

        var applications = model.Entity<ReceiptApplication>();
        Columns(applications, "receipt_applications");
        applications.Property(e => e.Amount).HasPrecision(19, 2);
        applications.HasOne<Invoice>().WithMany().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        applications.HasOne<Receipt>().WithMany().HasForeignKey(e => e.ReceiptId).OnDelete(DeleteBehavior.Restrict);
        applications.ToTable("receipt_applications", t => t.HasCheckConstraint("ck_applications_amount", "amount > 0 AND amount <> 'NaN'::numeric"));
    }

    private static void Reference<T>(ModelBuilder model, string schema, string table) where T : class
    {
        var builder = model.Entity<T>();
        builder.ToTable(table, schema, t => t.ExcludeFromMigrations());
        builder.HasKey("Id");
        builder.Property<Guid>("Id").HasColumnName("id").ValueGeneratedNever();
    }

    private static void Columns<T>(EntityTypeBuilder<T> builder, string table) where T : Entity<Guid>
    {
        builder.ToTable(table);
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        // Apply the module's explicit snake_case convention, including common audit fields.
        foreach (var property in builder.Metadata.GetProperties())
            property.SetColumnName(string.Concat(property.Name.Select((c, i) => char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString())));
    }

    private static void Number<T>(EntityTypeBuilder<T> builder, string sequence) where T : class
    {
        builder.Property<string>("Number").HasMaxLength(50).IsRequired().HasSentinel(string.Empty)
            .HasDefaultValueSql($"replace(format('%6s', nextval('receivables.{sequence}')), ' ', '0')");
        builder.HasIndex("Number").IsUnique();
        builder.ToTable(t => t.HasCheckConstraint($"ck_{sequence}_number", "btrim(number) <> ''"));
    }

    private static void PostingConstraints<T>(EntityTypeBuilder<T> builder, string table, bool cancellable = false) where T : class
    {
        builder.Property<string>("PostedBy").HasMaxLength(200);
        var unposted = cancellable ? "status IN (0, 2)" : "status = 0";
        builder.ToTable(table, t => t.HasCheckConstraint($"ck_{table}_posting", $"""
            ({unposted} AND journal_entry_id IS NULL AND accounting_date IS NULL AND posted_at IS NULL AND posted_by IS NULL)
            OR (status = 1 AND journal_entry_id IS NOT NULL AND accounting_date IS NOT NULL AND posted_at IS NOT NULL AND btrim(posted_by) <> '' AND posted_by IS NOT NULL)
            """));
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        if (!FundingWorkflow && ChangeTracker.Entries().Any(e => e.Entity is OrderFunding _ or OrderFinancialTerms
            && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Assign payments and capture order terms through SalesAccounting.");
        if (ChangeTracker.Entries().Any(e => e.Entity is OrderFunding _ or OrderFinancialTerms
            && e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Order terms and payment assignments are retained and immutable.");
        var changedSettings = ChangeTracker.Entries<CustomerFinancialSettings>().Where(e => e.State is EntityState.Added or EntityState.Modified).ToArray();
        var ledgerId = changedSettings.Length == 0 ? Guid.Empty
            : await Set<LedgerReference>().Select(l => l.Id).SingleOrDefaultAsync(cancellationToken);
        foreach (var entry in changedSettings)
        {
            if (ledgerId == Guid.Empty) throw new InvalidOperationException("Configure financial books before financial settings.");
            if (entry.State == EntityState.Added && entry.Entity.LedgerId == Guid.Empty) entry.Entity.LedgerId = ledgerId;
            if (entry.Entity.LedgerId != ledgerId || entry.State == EntityState.Modified && entry.Property(e => e.LedgerId).IsModified)
                throw new InvalidOperationException("Financial settings ledger ownership cannot change.");
        }
        if (ChangeTracker.Entries<CustomerFinancialSettings>().Any(e => e.State == EntityState.Deleted))
            throw new InvalidOperationException("Financial settings must be retained.");

        var changed = ChangeTracker.Entries().Where(e => e.Entity is Invoice or InvoiceLine or InvoiceTax or Receipt or ReceiptApplication
            && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList();
        if (changed.Any(e => e.State == EntityState.Deleted || e.State == EntityState.Modified && e.Entity is InvoiceLine or InvoiceTax or ReceiptApplication))
            throw new InvalidOperationException("Documents are retained; lines and applications are append-only.");

        var invoiceIds = changed.Where(e => e.Entity is Invoice).Select(e => ((Invoice)e.Entity).Id)
            .Concat(changed.Where(e => e.Entity is InvoiceLine).Select(e => ((InvoiceLine)e.Entity).InvoiceId))
            .Concat(changed.Where(e => e.Entity is InvoiceTax).Select(e => ((InvoiceTax)e.Entity).InvoiceId)).Distinct();
        foreach (var id in invoiceIds)
        {
            var invoice = Invoices.Local.SingleOrDefault(i => i.Id == id) ?? await Invoices.SingleAsync(i => i.Id == id, cancellationToken);
            var stored = await Invoices.AsNoTracking().SingleOrDefaultAsync(i => i.Id == id, cancellationToken);
            if (stored is not null && stored.Status != DocumentStatus.Draft)
                throw new InvalidOperationException("Posted and cancelled invoices are immutable.");
            if (Entry(invoice).State != EntityState.Added)
            {
                await Entry(invoice).Collection(i => i.Lines).LoadAsync(cancellationToken);
                await Entry(invoice).Collection(i => i.Taxes).LoadAsync(cancellationToken);
                Touch(invoice, stored!.Version);
            }
            invoice.ValidateTotal();
        }
        foreach (var entry in changed.Where(e => e.Entity is Receipt && e.State == EntityState.Modified))
        {
            var stored = await Receipts.AsNoTracking().SingleAsync(r => r.Id == ((Receipt)entry.Entity).Id, cancellationToken);
            if (stored.SourceOrderId != ((Receipt)entry.Entity).SourceOrderId)
                throw new InvalidOperationException("Cash document origin is immutable.");
            if (stored.Status == DocumentStatus.Posted)
                throw new InvalidOperationException("Posted receipts are immutable.");
            Touch((Receipt)entry.Entity, stored.Version);
        }

        var added = changed.Where(e => e.Entity is ReceiptApplication && e.State == EntityState.Added)
            .Select(e => (ReceiptApplication)e.Entity).ToList();
        foreach (var group in added.GroupBy(a => a.InvoiceId))
        {
            var invoice = await Invoices.SingleAsync(i => i.Id == group.Key, cancellationToken);
            var used = await Applications.Where(a => a.InvoiceId == group.Key).SumAsync(a => a.Amount, cancellationToken);
            if (invoice.Status != DocumentStatus.Posted || used + group.Sum(a => a.Amount) > invoice.Total)
                throw new InvalidOperationException("Applications require a posted invoice and cannot exceed its remaining amount.");
            foreach (var app in group)
            {
                var receipt = await Receipts.SingleAsync(r => r.Id == app.ReceiptId, cancellationToken);
                var funding = await OrderFunding.SingleOrDefaultAsync(f => f.ReceiptId == receipt.Id, cancellationToken);
                if (funding is not null && funding.OrderId != invoice.SalesOrderId)
                    throw new InvalidOperationException("This payment is assigned to another order.");
                if (receipt.Status != DocumentStatus.Posted || receipt.CustomerId != invoice.CustomerId
                    || app.ApplicationDate < invoice.AccountingDate || app.ApplicationDate < receipt.AccountingDate)
                    throw new InvalidOperationException("Apply posted documents of the same customer on or after both accounting dates.");
            }
            Touch(invoice, (await Invoices.AsNoTracking().SingleAsync(i => i.Id == group.Key, cancellationToken)).Version);
        }
        foreach (var group in added.GroupBy(a => a.ReceiptId))
        {
            var receipt = await Receipts.SingleAsync(r => r.Id == group.Key, cancellationToken);
            var used = await Applications.Where(a => a.ReceiptId == group.Key).SumAsync(a => a.Amount, cancellationToken);
            if (used + group.Sum(a => a.Amount) > receipt.Amount)
                throw new InvalidOperationException("Applications cannot exceed the receipt's unapplied amount.");
            Touch(receipt, (await Receipts.AsNoTracking().SingleAsync(r => r.Id == group.Key, cancellationToken)).Version);
        }
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void Touch<T>(T entity, Guid storedVersion) where T : Entity<Guid>
    {
        if (Entry(entity).Property(e => e.Version).OriginalValue != storedVersion)
            throw new DbUpdateConcurrencyException("Document changed; reload and retry the operation.");
        entity.Version = Guid.NewGuid();
        Entry(entity).Property(e => e.Version).IsModified = true;
    }
}

internal sealed class CustomerReference { public Guid Id { get; set; } }
internal sealed class TaxReference { public Guid Id { get; set; } }
internal sealed class TaxCalculationReference { public Guid Id { get; set; } }
internal sealed class OrderReference { public Guid Id { get; set; } }
internal sealed class OrderLineReference { public Guid Id { get; set; } }
internal sealed class ItemReference { public Guid Id { get; set; } }
internal sealed class LedgerReference { public Guid Id { get; set; } }
internal sealed class JournalReference { public Guid Id { get; set; } }
