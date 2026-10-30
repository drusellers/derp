using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.Locations;

internal sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> builder)
    {
        builder.ToTable("locations", table =>
        {
            table.HasCheckConstraint("ck_locations_code", "location_code ~ '^[A-Z0-9][A-Z0-9._-]{0,49}$'");
            table.HasCheckConstraint("ck_locations_name", "btrim(name) <> ''");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.Code).HasColumnName("location_code")
            .HasMaxLength(Location.CodeMaxLength).IsRequired()
            .HasSentinel(string.Empty)
            // format's width is a minimum: unlike lpad(..., 6), it never truncates larger codes.
            .HasDefaultValueSql("replace(format('%6s', nextval('locations.location_code_seq')), ' ', '0')");
        builder.HasIndex(c => c.Code).IsUnique().HasDatabaseName("ux_locations_code");
        builder.Property(c => c.Name).HasColumnName("name").HasMaxLength(Location.NameMaxLength).IsRequired();
        builder.Property(c => c.IsActive).HasColumnName("is_active");
        builder.Property(c => c.AddressJson).HasColumnName("address").HasColumnType("jsonb");
        builder.Property(c => c.CreatedAt).HasColumnName("created_at");
        builder.Property(c => c.CreatedBy).HasColumnName("created_by");
        builder.Property(c => c.ModifiedAt).HasColumnName("modified_at");
        builder.Property(c => c.ModifiedBy).HasColumnName("modified_by");
        builder.Property(c => c.Version).HasColumnName("version");
    }
}
