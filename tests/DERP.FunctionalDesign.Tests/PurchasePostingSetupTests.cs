using DERP.Abstractions;
using DERP.GL;
using DERP.ProcureToPay;
using Microsoft.EntityFrameworkCore;

namespace DERP.FunctionalDesign.Tests;

public sealed partial class FunctionalDesignOperationsTests
{
    [Test]
    public async Task Purchasing_settings_and_FDD_share_freshness_and_posted_control_protection()
    {
        Gl.AddRange(new Account("1200", "Inventory", AccountType.Asset),
            new Account("2100", "Receipt accrual", AccountType.Liability),
            new Account("2000", "AP", AccountType.Liability),
            new Account("1210", "Alternate inventory", AccountType.Asset));
        await Gl.SaveChangesAsync();
        var service = Service();
        var created = await service.Create(new(Guid.NewGuid(), Guid.NewGuid(), "Purchasing", "purchasing-posting", 1, "Development"));
        var answers = new[] {
            DesignDocumentTests.Answer("inventory", "1200"), DesignDocumentTests.Answer("receipt-accrual", "2100"),
            DesignDocumentTests.Answer("payables", "2000"), DesignDocumentTests.Answer("cash", "1000")
        };
        var saved = await service.SaveAnswers(created.SessionId, new(Guid.NewGuid(), created.Version, answers));
        var plan = await service.Preview(saved.SessionId);
        Assert.That(plan.CanApply, Is.True);
        var settings = new PurchasePostingSettingsOperations(source, TimeProvider.System, new Actor(), new Access());
        var snapshot = await settings.Read("Development");
        await settings.Save("Development", new(snapshot.Version, "1200", "2100", "2000", "1000"));
        Assert.ThrowsAsync<OperationBlockedException>(() => service.Apply(saved.SessionId, ApplyRequest(plan)));
        var before = await settings.Read("Development");
        var changed = await service.SaveAnswers(saved.SessionId, new(Guid.NewGuid(), saved.Version, [
            DesignDocumentTests.Answer("inventory", "1210"), .. answers.Skip(1)
        ]));
        var fresh = await service.Preview(changed.SessionId);
        Assert.That((await service.Apply(changed.SessionId, ApplyRequest(fresh))).Status, Is.EqualTo("DatabaseConfigured"));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => settings.Save("Development", new(before.Version, "1200", "2100", "2000", "1000")));

        var inventory = await Gl.Accounts.SingleAsync(a => a.Number == "1210");
        var ap = await Gl.Accounts.SingleAsync(a => a.Number == "2000");
        var journal = new JournalEntry(new DateOnly(2026, 1, 15), "Control history");
        journal.AddPosting(inventory.Id, 1, 0); journal.AddPosting(ap.Id, 0, 1);
        journal.Post(DateTimeOffset.UtcNow, "test");
        Gl.Add(journal); await Gl.SaveChangesAsync();
        var current = await service.Preview(changed.SessionId);
        await service.SaveAnswers(changed.SessionId, new(Guid.NewGuid(), current.SessionVersion, answers));
        var blocked = await service.Preview(changed.SessionId);
        Assert.That(blocked.CanApply, Is.False);
        Assert.That(blocked.Items.Any(i => i.Explanation.Contains("posted activity")), Is.True);
        Assert.ThrowsAsync<OperationBlockedException>(() => service.Apply(changed.SessionId, ApplyRequest(blocked)));
    }
}
