using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Sales;

internal sealed class SalesFreightConfiguration : IEntityTypeConfiguration<SalesOrderFreightCalculation>
{
    public void Configure(EntityTypeBuilder<SalesOrderFreightCalculation> b)
    {
        b.ToTable("sales_order_freight_calculations", t => t.HasCheckConstraint("ck_freight_values",
            "amount >= 0 AND amount <> 'NaN'::numeric AND simulated AND currency = 'USD' AND ((calendar_days IS NULL AND estimated_delivery_date IS NULL) OR (calendar_days IS NOT NULL AND calendar_days BETWEEN 1 AND 365 AND estimated_delivery_date IS NOT NULL AND estimated_delivery_date = planned_ship_date + calendar_days)) AND ((carrier_id IS NULL AND carrier_name IS NULL) OR (carrier_id IS NOT NULL AND carrier_name IS NOT NULL))"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasAlternateKey(x => new { x.Id, x.SalesOrderId });
        b.HasOne<SalesOrder>().WithMany().HasForeignKey(x => x.SalesOrderId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<WarehouseReference>().WithMany().HasForeignKey(x => x.OriginWarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Amount).HasPrecision(19, 2);
        foreach (var name in new[] { "OriginAddressJson", "DestinationAddressJson", "RequestJson", "ResponseJson" })
            b.Property<string>(name).HasColumnType("jsonb");
        foreach (var p in b.Metadata.GetProperties()) p.SetColumnName(SalesTaxCalculationConfiguration.Snake(p.Name));
    }
}
