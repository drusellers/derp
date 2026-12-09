using DERP.Data;

namespace DERP.GL;

public enum AccountType { Asset, Liability, Equity, Revenue, Expense }

/// <summary>A posting account in the chart of accounts; deactivate rather than delete.</summary>
public sealed class Account : Entity<Guid>
{
    private Account() { }

    public Account(string number, string name, AccountType type, Guid chartOfAccountsId = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (number.Length > 50 || name.Length > 200 || !Enum.IsDefined(type))
            throw new ArgumentException("Invalid account number, name, or type.");
        Id = Guid.NewGuid();
        ChartOfAccountsId = chartOfAccountsId;
        Number = number.Trim();
        Name = name.Trim();
        Type = type;
    }

    public Guid ChartOfAccountsId { get; internal set; }
    public string Number { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public AccountType Type { get; private set; }
    public bool IsActive { get; private set; } = true;

    public void Rename(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Length > 200)
            throw new ArgumentException("Account name must not exceed 200 characters.", nameof(name));
        Name = name.Trim();
    }

    public void Activate() => IsActive = true;
    public void Deactivate() => IsActive = false;
}
