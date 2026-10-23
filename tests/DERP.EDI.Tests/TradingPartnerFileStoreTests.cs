using DERP.EDI;

namespace DERP.EDI.Tests;

public sealed class TradingPartnerFileStoreTests
{
    private string directory = null!;
    private TradingPartnerFileStore store = null!;
    [SetUp] public void SetUp()
    {
        directory = Path.Combine(Path.GetTempPath(), $"derp-edi-{Guid.NewGuid():N}");
        store = new(directory);
    }
    [TearDown] public void TearDown() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    private static TradingPartner Partner(string code = "ACME") => new()
    {
        Id = Guid.NewGuid(), Code = code, Name = "Acme",
        Local = new() { InterchangeId = "DERP", ApplicationId = "DERP" },
        Remote = new() { InterchangeId = "ACME", ApplicationId = "ACME" }, TransactionSets = ["850", "855"]
    };

    [Test]
    public void Profiles_survive_reload_and_edits_preserve_identity_and_latest_actor()
    {
        Assert.That(store.List(), Is.Empty);
        var saved = store.Save(Partner(), Guid.Empty, true, "first");
        var next = new TradingPartnerFileStore(directory).Save(saved.Partner with { Code = "ACME2", Name = "New name" }, saved.Version, false, "second");
        var loaded = store.List().Single();
        Assert.Multiple(() =>
        {
            Assert.That(loaded.Partner.Id, Is.EqualTo(saved.Partner.Id));
            Assert.That(loaded.Partner.Code, Is.EqualTo("ACME2"));
            Assert.That(loaded.IsActive, Is.False);
            Assert.That(loaded.Version, Is.EqualTo(next.Version).And.Not.EqualTo(saved.Version));
            Assert.That(loaded.UpdatedBy, Is.EqualTo("second"));
            Assert.That(loaded.Partner.TransactionSets, Is.EqualTo(new[] { "850", "855" }));
        });
    }

    [Test]
    public void Duplicate_codes_stale_updates_and_replayed_creates_do_not_change_saved_data()
    {
        var saved = store.Save(Partner(), Guid.Empty, true, "first");
        Assert.Throws<ArgumentException>(() => store.Save(Partner("acme"), Guid.Empty, true, "other"));
        Assert.Throws<InvalidOperationException>(() => store.Save(saved.Partner, Guid.Empty, true, "other"));
        var next = store.Save(saved.Partner with { Name = "New" }, saved.Version, true, "second");
        Assert.Throws<InvalidOperationException>(() => store.Save(saved.Partner, saved.Version, false, "other"));
        Assert.That(store.List().Single().Version, Is.EqualTo(next.Version));
    }

    [Test]
    public void Invalid_profile_does_not_create_storage()
    {
        Assert.Throws<X12Exception>(() => store.Save(Partner() with { TransactionSets = ["TA1"] }, Guid.Empty, true, "actor"));
        Assert.That(Directory.Exists(directory), Is.False);
    }

    [Test]
    public void Exclusive_lock_prevents_lost_updates()
    {
        var saved = store.Save(Partner(), Guid.Empty, true, "actor");
        using var gate = new FileStream(Path.Combine(directory, "partners.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Throws<IOException>(() => store.Save(saved.Partner, saved.Version, false, "actor"));
        Assert.That(store.List().Single().Version, Is.EqualTo(saved.Version));
    }

    [Test]
    public void Corrupt_catalog_is_not_silently_overwritten()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "partners.json"), "broken json");
        Assert.Throws<System.Text.Json.JsonException>(() => store.Save(Partner(), Guid.Empty, true, "actor"));
        Assert.That(File.ReadAllText(Path.Combine(directory, "partners.json")), Is.EqualTo("broken json"));
    }

    [Test]
    public void Catalog_does_not_confuse_TA1_with_a_transaction_set()
    {
        Assert.That(X12SupportCatalog.Documents.Select(x => x.Code).Distinct().Count(), Is.EqualTo(23));
        Assert.That(X12SupportCatalog.Documents.Single(x => x.Code == "TA1").Name, Does.Contain("interchange-level segment"));
    }
}
