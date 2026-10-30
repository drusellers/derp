using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Sales;

internal sealed class SalesFreightConfiguration : IEntityTypeConfiguration<SalesOrderFreightCalculation>
{
    public void Configure(EntityTypeBuilder<SalesOrderFreightCalculation> b)
    {
        b.ToTable("sales_order_freight_calculations", t => t.HasCheckConstraint("ck_freight_values",
            "amount >= 0 AND amount <> 'NaN'::numeric AND calendar_days > 0 AND simulated AND currency = 'USD' AND estimated_delivery_date = planned_ship_date + calendar_days"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasAlternateKey(x => new { x.Id, x.SalesOrderId });
        b.HasOne<SalesOrder>().WithMany().HasForeignKey(x => x.SalesOrderId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<LocationReference>().WithMany().HasForeignKey(x => x.OriginLocationId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Amount).HasPrecision(19, 2);
        foreach (var name in new[] { "OriginAddressJson", "DestinationAddressJson", "RequestJson", "ResponseJson" })
            b.Property<string>(name).HasColumnType("jsonb");
        foreach (var p in b.Metadata.GetProperties()) p.SetColumnName(SalesTaxCalculationConfiguration.Snake(p.Name));
    }
}
