using Microsoft.EntityFrameworkCore;

namespace DERP.EdiIntegration;

internal static class PartnerReferenceModel
{
    internal sealed class ItemReference { public Guid Id { get; set; } }
    internal sealed class ShipToReference { public Guid Id { get; set; } public Guid CustomerId { get; set; } }
    internal sealed class BillToReference { public Guid Id { get; set; } public Guid CustomerId { get; set; } }

    internal static void Configure(ModelBuilder model)
    {
        var item = model.Entity<PartnerItemReference>();
        item.ToTable("partner_item_references", t =>
        {
            t.HasCheckConstraint("ck_edi_item_qualifier", "qualifier IN ('VP', 'BP', 'UP', 'VN')");
            t.HasCheckConstraint("ck_edi_item_external", "external_identifier !~ '^ *$' AND external_identifier ~ '^[ -~]+$'");
        });
        item.HasKey(x => x.Id); item.Property(x => x.Id).ValueGeneratedNever();
        item.Property(x => x.Qualifier).HasMaxLength(2); item.Property(x => x.ExternalIdentifier).HasMaxLength(48);
        item.HasOne<PartnerEnrollment>().WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<ItemReference>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
        item.HasIndex(x => new { x.PartnerId, x.Qualifier, x.ExternalIdentifier }).IsUnique();
        var location = model.Entity<PartnerLocationReference>();
        location.ToTable("partner_location_references", t =>
        {
            t.HasCheckConstraint("ck_edi_location_role", "(location_role = 'ST' AND ship_to_id IS NOT NULL AND bill_to_id IS NULL) OR (location_role = 'BT' AND bill_to_id IS NOT NULL AND ship_to_id IS NULL)");
            t.HasCheckConstraint("ck_edi_location_qualifier", "qualifier ~ '^[A-Z0-9]{1,2}$'");
            t.HasCheckConstraint("ck_edi_location_external", "external_identifier !~ '^ *$' AND external_identifier ~ '^[ -~]+$'");
        });
        location.HasKey(x => x.Id); location.Property(x => x.Id).ValueGeneratedNever();
        location.Property(x => x.LocationRole).HasMaxLength(2); location.Property(x => x.Qualifier).HasMaxLength(2);
        location.Property(x => x.ExternalIdentifier).HasMaxLength(80);
        location.HasOne<PartnerEnrollment>().WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);
        location.HasOne<ShipToReference>().WithMany().HasForeignKey(x => new { x.ShipToId, x.CustomerId })
            .HasPrincipalKey(x => new { x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        location.HasOne<BillToReference>().WithMany().HasForeignKey(x => new { x.BillToId, x.CustomerId })
            .HasPrincipalKey(x => new { x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        location.HasIndex(x => new { x.PartnerId, x.LocationRole, x.Qualifier, x.ExternalIdentifier }).IsUnique();
        foreach (var type in new[] { item.Metadata, location.Metadata })
            foreach (var property in type.GetProperties())
                property.SetColumnName(System.Text.RegularExpressions.Regex.Replace(property.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
        model.Entity<ItemReference>(b => { b.ToTable("items", "inventory", t => t.ExcludeFromMigrations()); b.HasKey(x => x.Id); b.Property(x => x.Id).HasColumnName("id"); });
        model.Entity<ShipToReference>(b => { b.ToTable("ship_tos", "customers", t => t.ExcludeFromMigrations()); b.HasKey(x => x.Id); b.Property(x => x.Id).HasColumnName("id"); b.Property(x => x.CustomerId).HasColumnName("customer_id"); });
        model.Entity<BillToReference>(b => { b.ToTable("bill_tos", "customers", t => t.ExcludeFromMigrations()); b.HasKey(x => x.Id); b.Property(x => x.Id).HasColumnName("id"); b.Property(x => x.CustomerId).HasColumnName("customer_id"); });
    }
}
