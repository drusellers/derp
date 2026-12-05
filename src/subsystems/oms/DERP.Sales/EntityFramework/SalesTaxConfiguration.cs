using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Sales;

internal sealed class SalesTaxCalculationConfiguration : IEntityTypeConfiguration<SalesOrderTaxCalculation>
{
    public void Configure(EntityTypeBuilder<SalesOrderTaxCalculation> b)
    {
        b.ToTable("sales_order_tax_calculations", t => t.HasCheckConstraint("ck_tax_calculation_total", "total >= 0 AND total <> 'NaN'::numeric"));
        b.Property(e => e.Total).HasPrecision(19, 2);
        SalesColumns.Configure(b); b.HasAlternateKey(e => new { e.Id, e.SalesOrderId });
        b.HasOne<SalesOrder>().WithMany().HasForeignKey(e => e.SalesOrderId).OnDelete(DeleteBehavior.Restrict);
        b.Property(e => e.RequestJson).HasColumnType("jsonb"); b.Property(e => e.ResponseJson).HasColumnType("jsonb");
        foreach (var p in b.Metadata.GetProperties()) p.SetColumnName(Snake(p.Name));
    }
    internal static string Snake(string name) => string.Concat(name.Select((c,i) => char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
}
internal sealed class SalesTaxConfiguration : IEntityTypeConfiguration<SalesOrderTax>
{
    public void Configure(EntityTypeBuilder<SalesOrderTax> b)
    {
        b.ToTable("sales_orders_tax", t => t.HasCheckConstraint("ck_order_tax_values", "amount >= 0 AND amount <> 'NaN'::numeric AND taxable_amount >= 0 AND taxable_amount <> 'NaN'::numeric AND rate BETWEEN 0 AND 1"));
        SalesColumns.Configure(b);
        b.HasOne<SalesOrderTaxCalculation>().WithMany().HasForeignKey(e => new { e.CalculationId, e.SalesOrderId })
            .HasPrincipalKey(e => new { e.Id, e.SalesOrderId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SalesOrderLine>().WithMany().HasForeignKey(e => new { e.SalesOrderLineId, e.SalesOrderId })
            .HasPrincipalKey(e => new { e.Id, e.SalesOrderId }).OnDelete(DeleteBehavior.Restrict);
        b.Property(e => e.Rate).HasPrecision(12, 8);
        b.Property(e => e.Amount).HasPrecision(19, 2); b.Property(e => e.TaxableAmount).HasPrecision(19, 2);
        foreach (var p in b.Metadata.GetProperties()) p.SetColumnName(SalesTaxCalculationConfiguration.Snake(p.Name));
    }
}
internal sealed class ShipToReference { public Guid Id { get; set; } public Guid CustomerId { get; set; } }
internal sealed class BillToReference { public Guid Id { get; set; } public Guid CustomerId { get; set; } }
