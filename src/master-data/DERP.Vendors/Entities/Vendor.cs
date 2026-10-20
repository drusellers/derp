using DERP.Data;

namespace DERP.Vendors;

/// <summary>The vendor master for future Purchasing and Payables, not a payable balance or IAM user.</summary>
public sealed class Vendor : Entity<Guid>
{
    public const int NumberMaxLength = 50;
    public const int NameMaxLength = 200;
    public const int ContactNameMaxLength = 200;
    public const int EmailMaxLength = 320;
    public const int PhoneMaxLength = 50;

    private Vendor() { }

    /// <summary>The public number is assigned by PostgreSQL on insert.</summary>
    public Vendor(string name)
    {
        Rename(name);
        Id = Guid.NewGuid();
    }

    public Vendor(string number, string name) : this(name)
    {
        ChangeNumber(number);
    }

    /// <summary>Editable public key; empty only until a default-numbered vendor is inserted.</summary>
    public string Number { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string? ContactName { get; private set; }
    public string? Email { get; private set; }
    public string? Phone { get; private set; }
    public bool IsActive { get; private set; } = true;

    /// <summary>Canonical lookup key: uppercase ASCII letters/digits, dots, underscores and hyphens.</summary>
    public static string NormalizeNumber(string number)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        var normalized = number.Trim().ToUpperInvariant();
        if (normalized.Length > NumberMaxLength || !IsLetterOrDigit(normalized[0])
            || normalized.Any(c => !IsLetterOrDigit(c) && c is not ('.' or '_' or '-')))
            throw new ArgumentException("Vendor numbers must start with a letter or digit and contain only ASCII letters, digits, '.', '_' or '-' (up to 50 characters).", nameof(number));
        return normalized;
    }

    public void ChangeNumber(string number) => Number = NormalizeNumber(number);

    public void Rename(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmed = name.Trim();
        if (trimmed.Length > NameMaxLength)
            throw new ArgumentException("Vendor names must be at most 200 characters.", nameof(name));
        Name = trimmed;
    }

    /// <summary>Replaces the primary contact details; blank values clear the corresponding field.</summary>
    public void UpdateContact(string? contactName, string? email, string? phone)
    {
        // Validate everything before mutating the entity.
        var newName = NormalizeOptional(contactName, ContactNameMaxLength, nameof(contactName));
        var newEmail = NormalizeOptional(email, EmailMaxLength, nameof(email));
        var newPhone = NormalizeOptional(phone, PhoneMaxLength, nameof(phone));
        ContactName = newName;
        Email = newEmail;
        Phone = newPhone;
    }

    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;

    private static bool IsLetterOrDigit(char c) => c is >= 'A' and <= 'Z' or >= '0' and <= '9';

    private static string? NormalizeOptional(string? value, int maxLength, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw new ArgumentException($"Value must be at most {maxLength} characters.", parameterName);
        return trimmed;
    }
}
