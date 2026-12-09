using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Payables;

public sealed class PayablesDbContext(DbContextOptions<PayablesDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "payables";
    protected override string? DefaultSchema => Schema;
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();
    public DbSet<ExpenseInvoiceLine> ExpenseInvoiceLines => Set<ExpenseInvoiceLine>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentApplication> Applications => Set<PaymentApplication>();
    internal bool Workflow { get; set; }
    public DbSet<PayablesOperation> Operations => Set<PayablesOperation>();

    public DbSet<VendorFinancialSettings> FinancialSettings => Set<VendorFinancialSettings>();
    public DbSet<OrderFinancialTerms> OrderTerms => Set<OrderFinancialTerms>();
    public DbSet<OrderFunding> OrderFunding => Set<OrderFunding>();

    protected override void ConfigureModel(ModelBuilder model)
    {
        DERP.PaymentTerms.PaymentTermMapping.Configure(model.Entity<DERP.PaymentTerms.PaymentTerm>(), reference: true);
        Reference<LedgerReference>(model, "gl", "ledgers");
        var settings = model.Entity<VendorFinancialSettings>(); Columns(settings, "financial_settings");
        settings.HasOne<LedgerReference>().WithMany().HasForeignKey(e => e.LedgerId).OnDelete(DeleteBehavior.Restrict);
        settings.Property(e => e.CreditLimit).HasPrecision(19, 2);
        settings.HasOne<VendorReference>().WithMany().HasForeignKey(e => e.Id).OnDelete(DeleteBehavior.Restrict);
        settings.HasOne<DERP.PaymentTerms.PaymentTerm>().WithMany().HasForeignKey(e => e.DefaultTermId).OnDelete(DeleteBehavior.Restrict);
        settings.ToTable(t => t.HasCheckConstraint("ck_credit_limit", "credit_limit >= 0 AND credit_limit <> 'NaN'::numeric"));
        var terms = model.Entity<OrderFinancialTerms>(); Columns(terms, "order_terms");
        terms.Property(e => e.TermsJson).HasColumnType("jsonb");
        terms.HasOne<OrderReference>().WithMany().HasForeignKey(e => e.Id).OnDelete(DeleteBehavior.Restrict);
        var funding = model.Entity<OrderFunding>(); Columns(funding, "order_funding");
        funding.Property(e => e.Method).HasMaxLength(50);
        funding.HasOne<OrderReference>().WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.Restrict);
        funding.HasOne<Payment>().WithMany().HasForeignKey(e => e.PaymentId).OnDelete(DeleteBehavior.Restrict);
        funding.HasIndex(e => e.PaymentId).IsUnique();
        funding.ToTable(t => t.HasCheckConstraint("ck_funding_method", "btrim(method) <> ''"));

        Reference<VendorReference>(model, "vendors", "vendors");
        Reference<OrderReference>(model, "purchasing", "purchase_orders");
        Reference<OrderLineReference>(model, "purchasing", "purchase_order_lines");
        Reference<ItemReference>(model, "inventory", "items");
        Reference<ReceiptLineReference>(model, "purchasing", "purchase_receipt_lines");
        var operations = model.Entity<PayablesOperation>();
        Columns(operations, "operations");
        operations.Property(e => e.TraceJson).HasColumnType("jsonb");
        operations.Property(e => e.EvidenceJson).HasColumnType("jsonb");
        operations.Property(e => e.Actor).HasMaxLength(200);
        model.HasSequence<long>("operation_seq", Schema);
        operations.Property(e => e.Sequence).HasDefaultValueSql("nextval('payables.operation_seq')");
        operations.HasIndex(e => e.Sequence).IsUnique();
        Reference<JournalReference>(model, "gl", "journal_entries");
        Reference<AccountReference>(model, "gl", "accounts");
        model.HasSequence<long>("invoice_number_seq", Schema);
        model.HasSequence<long>("payment_number_seq", Schema);

        var invoices = model.Entity<Invoice>();
        Columns(invoices, "invoices");
        Number(invoices, "invoice_number_seq");
        invoices.Property(e => e.VendorName).HasMaxLength(200).IsRequired();
        invoices.Property(e => e.VendorInvoiceNumber).HasMaxLength(200).IsRequired();
        invoices.HasIndex(e => new { e.VendorId, e.VendorInvoiceNumber }).IsUnique().HasFilter("status <> 2");
        invoices.ToTable(t => t.HasCheckConstraint("ck_invoices_external_number", "btrim(vendor_invoice_number) <> ''"));
        invoices.Property(e => e.Total).HasPrecision(19, 2);
        invoices.Property(e => e.Kind).HasDefaultValue(InvoiceKind.ReceiptMatched);
        invoices.ToTable(t => t.HasCheckConstraint("ck_invoices_kind",
            "(kind = 0 AND purchase_order_id IS NOT NULL) OR (kind = 1 AND purchase_order_id IS NULL AND freight_amount = 0 AND tax_amount = 0)"));
        invoices.HasMany(e => e.ExpenseLines).WithOne().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        invoices.Navigation(e => e.ExpenseLines).UsePropertyAccessMode(PropertyAccessMode.Field);
        invoices.Property(e => e.FreightAmount).HasPrecision(19, 2).HasDefaultValue(0m);
        invoices.Property(e => e.TaxAmount).HasPrecision(19, 2).HasDefaultValue(0m);
        invoices.Ignore(e => e.GoodsAmount);
        invoices.ToTable(t => t.HasCheckConstraint("ck_invoices_charges",
            "freight_amount >= 0 AND freight_amount <> 'NaN'::numeric AND tax_amount >= 0 AND tax_amount <> 'NaN'::numeric AND total >= freight_amount + tax_amount"));
        invoices.Property(e => e.PaymentTermsJson).HasColumnType("jsonb");
        invoices.HasOne<VendorReference>().WithMany().HasForeignKey(e => e.VendorId).OnDelete(DeleteBehavior.Restrict);
        invoices.HasOne<OrderReference>().WithMany().HasForeignKey(e => e.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        invoices.HasOne<JournalReference>().WithMany().HasForeignKey(e => e.JournalEntryId).OnDelete(DeleteBehavior.Restrict);
        invoices.HasIndex(e => e.JournalEntryId).IsUnique();
        invoices.HasMany(e => e.Lines).WithOne().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        invoices.Navigation(e => e.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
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
            t.HasCheckConstraint("ck_invoices_name", "btrim(vendor_name) <> ''");
        });

        var lines = model.Entity<InvoiceLine>();
        Columns(lines, "invoice_lines");
        lines.Property(e => e.Description).HasMaxLength(200).IsRequired();
        lines.Property(e => e.Quantity).HasPrecision(19, 4);
        lines.Property(e => e.UnitCost).HasPrecision(19, 4);
        lines.Property(e => e.Amount).HasPrecision(19, 2);
        lines.HasIndex(e => new { e.InvoiceId, e.LineNumber }).IsUnique();
        lines.HasIndex(e => new { e.InvoiceId, e.PurchaseReceiptLineId }).IsUnique();
        lines.HasOne<ReceiptLineReference>().WithMany().HasForeignKey(e => e.PurchaseReceiptLineId).OnDelete(DeleteBehavior.Restrict);
        lines.HasOne<OrderLineReference>().WithMany().HasForeignKey(e => e.PurchaseOrderLineId).OnDelete(DeleteBehavior.Restrict);
        lines.HasOne<ItemReference>().WithMany().HasForeignKey(e => e.ItemId).OnDelete(DeleteBehavior.Restrict);
        lines.ToTable("invoice_lines", t =>
        {
            t.HasCheckConstraint("ck_invoice_lines_values", "line_number > 0 AND quantity > 0 AND quantity <> 'NaN'::numeric AND unit_cost >= 0 AND unit_cost <> 'NaN'::numeric AND amount >= 0 AND amount <> 'NaN'::numeric");
            t.HasCheckConstraint("ck_invoice_lines_description", "btrim(description) <> ''");
        });

        var expenseLines = model.Entity<ExpenseInvoiceLine>();
        Columns(expenseLines, "expense_invoice_lines");
        expenseLines.Property(e => e.Description).HasMaxLength(200).IsRequired();
        expenseLines.Property(e => e.Amount).HasPrecision(19, 2);
        expenseLines.HasOne<AccountReference>().WithMany().HasForeignKey(e => e.AccountId).OnDelete(DeleteBehavior.Restrict);
        expenseLines.HasIndex(e => new { e.InvoiceId, e.LineNumber }).IsUnique();
        expenseLines.ToTable(t =>
        {
            t.HasCheckConstraint("ck_expense_invoice_lines_values", "line_number > 0 AND line_number <= 100 AND amount > 0 AND amount <> 'NaN'::numeric");
            t.HasCheckConstraint("ck_expense_invoice_lines_description", "btrim(description) <> ''");
        });

        var payments = model.Entity<Payment>();
        Columns(payments, "payments");
        Number(payments, "payment_number_seq");
        payments.Property(e => e.Amount).HasPrecision(19, 2);
        payments.Property(e => e.Reference).HasMaxLength(200).IsRequired();
        payments.HasOne<VendorReference>().WithMany().HasForeignKey(e => e.VendorId).OnDelete(DeleteBehavior.Restrict);
        payments.HasOne<JournalReference>().WithMany().HasForeignKey(e => e.JournalEntryId).OnDelete(DeleteBehavior.Restrict);
        payments.HasIndex(e => e.JournalEntryId).IsUnique();
        payments.HasOne<OrderReference>().WithMany().HasForeignKey(e => e.SourceOrderId).OnDelete(DeleteBehavior.Restrict);
        payments.HasIndex(e => e.SourceOrderId);
        PostingConstraints(payments, "payments");
        payments.ToTable("payments", t =>
        {
            t.HasCheckConstraint("ck_payments_amount", "amount > 0 AND amount <> 'NaN'::numeric");
            t.HasCheckConstraint("ck_payments_reference", "btrim(reference) <> ''");
        });

        var applications = model.Entity<PaymentApplication>();
        Columns(applications, "payment_applications");
        applications.Property(e => e.Amount).HasPrecision(19, 2);
        applications.HasOne<Invoice>().WithMany().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        applications.HasOne<Payment>().WithMany().HasForeignKey(e => e.PaymentId).OnDelete(DeleteBehavior.Restrict);
        applications.ToTable("payment_applications", t => t.HasCheckConstraint("ck_applications_amount", "amount > 0 AND amount <> 'NaN'::numeric"));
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
            .HasDefaultValueSql($"replace(format('%6s', nextval('payables.{sequence}')), ' ', '0')");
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
        if (ChangeTracker.Entries().Any(e => e.Entity is OrderFunding _ or OrderFinancialTerms
            && e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Order terms and payment assignments are retained and immutable.");
        var changedSettings = ChangeTracker.Entries<VendorFinancialSettings>().Where(e => e.State is EntityState.Added or EntityState.Modified).ToArray();
        var ledgerId = changedSettings.Length == 0 ? Guid.Empty
            : await Set<LedgerReference>().Select(l => l.Id).SingleOrDefaultAsync(cancellationToken);
        foreach (var entry in changedSettings)
        {
            if (ledgerId == Guid.Empty) throw new InvalidOperationException("Configure financial books before financial settings.");
            if (entry.State == EntityState.Added && entry.Entity.LedgerId == Guid.Empty) entry.Entity.LedgerId = ledgerId;
            if (entry.Entity.LedgerId != ledgerId || entry.State == EntityState.Modified && entry.Property(e => e.LedgerId).IsModified)
                throw new InvalidOperationException("Financial settings ledger ownership cannot change.");
        }
        if (ChangeTracker.Entries<VendorFinancialSettings>().Any(e => e.State == EntityState.Deleted))
            throw new InvalidOperationException("Financial settings must be retained.");

        if (!Workflow && ChangeTracker.Entries().Any(e => e.Entity is not VendorFinancialSettings
            && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Mutate Payables through PurchasingAccounting, not EF CRUD.");
        if (ChangeTracker.Entries<PayablesOperation>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Payables history is immutable.");
        var changed = ChangeTracker.Entries().Where(e => e.Entity is Invoice or InvoiceLine or ExpenseInvoiceLine or Payment or PaymentApplication
            && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList();
        if (changed.Any(e => e.State == EntityState.Deleted || e.State == EntityState.Modified && e.Entity is InvoiceLine or ExpenseInvoiceLine or PaymentApplication))
            throw new InvalidOperationException("Documents are retained; lines and applications are append-only.");

        var invoiceIds = changed.Where(e => e.Entity is Invoice).Select(e => ((Invoice)e.Entity).Id)
            .Concat(changed.Where(e => e.Entity is InvoiceLine).Select(e => ((InvoiceLine)e.Entity).InvoiceId))
            .Concat(changed.Where(e => e.Entity is ExpenseInvoiceLine).Select(e => ((ExpenseInvoiceLine)e.Entity).InvoiceId)).Distinct();
        foreach (var id in invoiceIds)
        {
            var invoice = Invoices.Local.SingleOrDefault(i => i.Id == id) ?? await Invoices.SingleAsync(i => i.Id == id, cancellationToken);
            var stored = await Invoices.AsNoTracking().SingleOrDefaultAsync(i => i.Id == id, cancellationToken);
            if (stored is not null && stored.Status != DocumentStatus.Draft)
                throw new InvalidOperationException("Posted and cancelled invoices are immutable.");
            if (Entry(invoice).State != EntityState.Added)
            {
                await Entry(invoice).Collection(i => i.Lines).LoadAsync(cancellationToken);
                await Entry(invoice).Collection(i => i.ExpenseLines).LoadAsync(cancellationToken);
                Touch(invoice, stored!.Version);
            }
            invoice.ValidateTotal();
        }
        foreach (var entry in changed.Where(e => e.Entity is Payment && e.State == EntityState.Modified))
        {
            var stored = await Payments.AsNoTracking().SingleAsync(r => r.Id == ((Payment)entry.Entity).Id, cancellationToken);
            if (stored.SourceOrderId != ((Payment)entry.Entity).SourceOrderId)
                throw new InvalidOperationException("Cash document origin is immutable.");
            if (stored.Status == DocumentStatus.Posted)
                throw new InvalidOperationException("Posted payments are immutable.");
            Touch((Payment)entry.Entity, stored.Version);
        }

        var added = changed.Where(e => e.Entity is PaymentApplication && e.State == EntityState.Added)
            .Select(e => (PaymentApplication)e.Entity).ToList();
        foreach (var group in added.GroupBy(a => a.InvoiceId))
        {
            var invoice = await Invoices.SingleAsync(i => i.Id == group.Key, cancellationToken);
            var used = await Applications.Where(a => a.InvoiceId == group.Key).SumAsync(a => a.Amount, cancellationToken);
            if (invoice.Status != DocumentStatus.Posted || used + group.Sum(a => a.Amount) > invoice.Total)
                throw new InvalidOperationException("Applications require a posted invoice and cannot exceed its remaining amount.");
            foreach (var app in group)
            {
                var payment = await Payments.SingleAsync(r => r.Id == app.PaymentId, cancellationToken);
                var funding = await OrderFunding.SingleOrDefaultAsync(f => f.PaymentId == payment.Id, cancellationToken);
                if (funding is not null && funding.OrderId != invoice.PurchaseOrderId)
                    throw new InvalidOperationException("This payment is assigned to another order.");
                if (payment.Status != DocumentStatus.Posted || payment.VendorId != invoice.VendorId
                    || app.ApplicationDate < invoice.AccountingDate || app.ApplicationDate < payment.AccountingDate)
                    throw new InvalidOperationException("Apply posted documents of the same vendor on or after both accounting dates.");
            }
            Touch(invoice, (await Invoices.AsNoTracking().SingleAsync(i => i.Id == group.Key, cancellationToken)).Version);
        }
        foreach (var group in added.GroupBy(a => a.PaymentId))
        {
            var payment = await Payments.SingleAsync(r => r.Id == group.Key, cancellationToken);
            var used = await Applications.Where(a => a.PaymentId == group.Key).SumAsync(a => a.Amount, cancellationToken);
            if (used + group.Sum(a => a.Amount) > payment.Amount)
                throw new InvalidOperationException("Applications cannot exceed the payment's unapplied amount.");
            Touch(payment, (await Payments.AsNoTracking().SingleAsync(r => r.Id == group.Key, cancellationToken)).Version);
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

internal sealed class ReceiptLineReference { public Guid Id { get; set; } }
internal sealed class VendorReference { public Guid Id { get; set; } }
internal sealed class OrderReference { public Guid Id { get; set; } }
internal sealed class OrderLineReference { public Guid Id { get; set; } }
internal sealed class ItemReference { public Guid Id { get; set; } }
internal sealed class LedgerReference { public Guid Id { get; set; } }
internal sealed class JournalReference { public Guid Id { get; set; } }
internal sealed class AccountReference { public Guid Id { get; set; } }
