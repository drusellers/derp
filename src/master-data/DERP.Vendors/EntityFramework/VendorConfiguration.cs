using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Vendors;

internal sealed class VendorConfiguration : IEntityTypeConfiguration<Vendor>
{
    public void Configure(EntityTypeBuilder<Vendor> builder)
    {
        builder.ToTable("vendors", table =>
        {
            table.HasCheckConstraint("ck_vendors_number", "vendor_number ~ '^[A-Z0-9][A-Z0-9._-]{0,49}$'");
            table.HasCheckConstraint("ck_vendors_name", "btrim(name) <> ''");
            table.HasCheckConstraint("ck_vendors_contact_name", "contact_name IS NULL OR btrim(contact_name) <> ''");
            table.HasCheckConstraint("ck_vendors_email", "email IS NULL OR btrim(email) <> ''");
            table.HasCheckConstraint("ck_vendors_phone", "phone IS NULL OR btrim(phone) <> ''");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.Number).HasColumnName("vendor_number")
            .HasMaxLength(Vendor.NumberMaxLength).IsRequired()
            .HasSentinel(string.Empty)
            // format's width is a minimum: unlike lpad(..., 6), it never truncates larger numbers.
            .HasDefaultValueSql("replace(format('%6s', nextval('vendors.vendor_number_seq')), ' ', '0')");
        builder.HasIndex(c => c.Number).IsUnique().HasDatabaseName("ux_vendors_number");
        builder.Property(c => c.Name).HasColumnName("name").HasMaxLength(Vendor.NameMaxLength).IsRequired();
        builder.Property(c => c.ContactName).HasColumnName("contact_name").HasMaxLength(Vendor.ContactNameMaxLength);
        builder.Property(c => c.Email).HasColumnName("email").HasMaxLength(Vendor.EmailMaxLength);
        builder.Property(c => c.Phone).HasColumnName("phone").HasMaxLength(Vendor.PhoneMaxLength);
        builder.Property(c => c.IsActive).HasColumnName("is_active");
        builder.Property(c => c.CreatedAt).HasColumnName("created_at");
        builder.Property(c => c.CreatedBy).HasColumnName("created_by");
        builder.Property(c => c.ModifiedAt).HasColumnName("modified_at");
        builder.Property(c => c.ModifiedBy).HasColumnName("modified_by");
        builder.Property(c => c.Version).HasColumnName("version");
    }
}
