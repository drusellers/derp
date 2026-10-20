using DERP.Data;

namespace DERP.GL;

public enum AccountType { Asset, Liability, Equity, Revenue, Expense }

/// <summary>A posting account in the chart of accounts; deactivate rather than delete.</summary>
public sealed class Account : Entity<Guid>
{
    private Account() { }

    public Account(string number, string name, AccountType type)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (number.Length > 50 || name.Length > 200 || !Enum.IsDefined(type))
            throw new ArgumentException("Invalid account number, name, or type.");
        Id = Guid.NewGuid();
        Number = number.Trim();
        Name = name.Trim();
        Type = type;
    }

    public string Number { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public AccountType Type { get; private set; }
    public bool IsActive { get; private set; } = true;

    public void Deactivate() => IsActive = false;
}
