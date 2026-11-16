using DERP.Abstractions;
using DERP.GL;
using DERP.ProcureToPay;
using Microsoft.EntityFrameworkCore;

namespace DERP.FunctionalDesign.Tests;

public sealed partial class FunctionalDesignOperationsTests
{
    [Test]
    public async Task Purchase_invoice_settings_and_FDD_share_validation_and_invalidate_each_others_stale_snapshots()
    {
        Gl.AddRange(new Account("6100", "Inbound freight", AccountType.Expense),
            new Account("6200", "Purchase tax", AccountType.Expense));
        await Gl.SaveChangesAsync();
        var service = Service();
        var created = await service.Create(new(Guid.NewGuid(), Guid.NewGuid(), "Purchase charges", "purchase-invoice-charges", 1, "Development"));
        var saved = await service.SaveAnswers(created.SessionId, new(Guid.NewGuid(), created.Version, [
            DesignDocumentTests.Answer("freight-expense", "6100"),
            DesignDocumentTests.Answer("purchase-tax-expense", "6200")
        ]));
        var plan = await service.Preview(saved.SessionId);
        Assert.That(plan.CanApply, Is.True);
        var settings = new PurchaseInvoiceChargesSettingsOperations(source, TimeProvider.System, new Actor(), new Access());
        var snapshot = await settings.Read("Development");
        await settings.Save("Development", new(snapshot.Version, "6100", "6200"));
        Assert.ThrowsAsync<OperationBlockedException>(() => service.Apply(saved.SessionId, ApplyRequest(plan)));
        var beforeFdd = await settings.Read("Development");
        await service.SaveAnswers(saved.SessionId, new(Guid.NewGuid(), saved.Version, [
            DesignDocumentTests.Answer("freight-expense", "6200"),
            DesignDocumentTests.Answer("purchase-tax-expense", "6100")
        ]));
        var fresh = await service.Preview(saved.SessionId);
        var applied = await service.Apply(saved.SessionId, ApplyRequest(fresh));
        Assert.That(applied.Status, Is.EqualTo("DatabaseConfigured"));
        var verify = await settings.Read("Development");
        Assert.That(verify.Values["Purchasing:Accounts:FreightExpense"].Value, Is.EqualTo("6200"));
        Assert.That(verify.Values["Purchasing:Accounts:PurchaseTaxExpense"].Value, Is.EqualTo("6100"));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => settings.Save("Development", new(beforeFdd.Version, "6200", "6100")));
        Assert.That(await Config.ConfigurationEntries.AsNoTracking().CountAsync(), Is.EqualTo(2));
    }
}
