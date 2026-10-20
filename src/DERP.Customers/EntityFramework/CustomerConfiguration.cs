using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParadeDB.EntityFrameworkCore;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.Customers;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers", table =>
        {
            table.HasCheckConstraint("ck_customers_number", "customer_number ~ '^[A-Z0-9][A-Z0-9._-]{0,49}$'");
            table.HasCheckConstraint("ck_customers_name", "btrim(name) <> ''");
            table.HasCheckConstraint("ck_customers_contact_name", "contact_name IS NULL OR btrim(contact_name) <> ''");
            table.HasCheckConstraint("ck_customers_email", "email IS NULL OR btrim(email) <> ''");
            table.HasCheckConstraint("ck_customers_phone", "phone IS NULL OR btrim(phone) <> ''");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.Number).HasColumnName("customer_number")
            .HasMaxLength(Customer.NumberMaxLength).IsRequired()
            .HasSentinel(string.Empty)
            // format's width is a minimum: unlike lpad(..., 6), it never truncates larger numbers.
            .HasDefaultValueSql("replace(format('%6s', nextval('customers.customer_number_seq')), ' ', '0')");
        builder.HasIndex(c => c.Number).IsUnique().HasDatabaseName("ux_customers_number");
        builder.Property(c => c.Name).HasColumnName("name").HasMaxLength(Customer.NameMaxLength).IsRequired();
        builder.Property(c => c.ContactName).HasColumnName("contact_name").HasMaxLength(Customer.ContactNameMaxLength);
        builder.Property(c => c.Email).HasColumnName("email").HasMaxLength(Customer.EmailMaxLength);
        builder.Property(c => c.Phone).HasColumnName("phone").HasMaxLength(Customer.PhoneMaxLength);
        builder.Property(c => c.IsActive).HasColumnName("is_active");
        builder.Property(c => c.CreatedAt).HasColumnName("created_at");
        builder.Property(c => c.CreatedBy).HasColumnName("created_by");
        builder.Property(c => c.ModifiedAt).HasColumnName("modified_at");
        builder.Property(c => c.ModifiedBy).HasColumnName("modified_by");
        builder.Property(c => c.Version).HasColumnName("version");

        builder.HasParadeDbIndex("ix_customers_search", c => c.Id)
            .HasField(c => c.Number, Tokenizer.Simple())
            .HasField(c => c.Name, Tokenizer.Simple())
            .HasField(c => c.ContactName, Tokenizer.Simple())
            .HasField(c => c.Email, Tokenizer.Simple())
            .HasField(c => c.Phone, Tokenizer.Simple())
            .HasField(c => c.IsActive);
    }
}
