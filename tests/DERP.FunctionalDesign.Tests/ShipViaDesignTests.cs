using DERP.OrderToCash;

namespace DERP.FunctionalDesign.Tests;

public sealed class ShipViaDesignTests
{
    [Test]
    public void Catalog_and_default_use_validated_reviewed_configuration_without_creating_documents()
    {
        var definition = DesignCatalog.Get("ship-via", 1);
        Assert.That(DesignDocuments.ReadDefinition(definition.Markdown).Hash, Is.EqualTo(definition.Hash));
        var session = new DesignSession(Guid.NewGuid(), "Ship Via", definition, "Development");
        session.ReplaceAnswers([
            DesignDocumentTests.Answer("ship-via-catalog", ShipViaCatalog.Defaults),
            DesignDocumentTests.Answer("ship-via-default", "standard")]);
        var plan = DesignBindings.Plan(session, definition, new("test", [], [], []), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes.Select(c => c.Key), Is.EquivalentTo(new[] { ShipViaCatalog.Key, ShipViaCatalog.DefaultKey }));
        Assert.That(DesignDocuments.ReadAnswers(DesignDocuments.Export(session)).Answers.Count, Is.EqualTo(2));
        session.ReplaceAnswers([
            DesignDocumentTests.Answer("ship-via-catalog", new[] { new ShipViaPolicy("a", "Unknown", 3, ["first-class"]) }),
            DesignDocumentTests.Answer("ship-via-default", "a")]);
        Assert.That(DesignBindings.Plan(session, definition, new("test", [], [], []), DateTimeOffset.UtcNow).CanApply, Is.False);
    }
}

public sealed partial class FunctionalDesignOperationsTests
{
    [Test]
    public async Task Ship_via_settings_fence_FDD_and_preserve_carriers_origin_and_other_scopes()
    {
        var (_, origin) = await FreightInterview();
        var settings = FreightSettings();
        var initial = await settings.Read("Development");
        await settings.Save("Development", new(initial.Version, origin.Id, "three-day"));
        var before = await settings.Read("Development");
        await settings.SaveShipVia("Development", new(before.Version, ShipViaCatalog.Defaults, "standard"));
        Assert.ThrowsAsync<Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException>(() => settings.SaveShipVia("Development", new(before.Version, ShipViaCatalog.Defaults, "standard")));
        var after = await settings.Read("Development");
        Assert.That(after.Origin, Is.EqualTo(before.Origin));
        Assert.That(after.Catalog, Is.EqualTo(before.Catalog));
        Assert.That(after.ShipVia.SourceEnvironment, Is.EqualTo("Development"));
        Assert.That((await settings.Read("")).ShipVia.SourceEnvironment, Is.Null);
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => FreightSettings("WriteConfiguration").SaveShipVia("Development", new(after.Version, ShipViaCatalog.Defaults, "standard")));
        Assert.ThrowsAsync<ArgumentException>(() => settings.SaveCatalog("Development", new(after.Version,
            [new("postal", "Postal", [new("first-class", "First Class", null, 5)])], "first-class")));
        var created = await Service().Create(new(Guid.NewGuid(), Guid.NewGuid(), "Ship Via", "ship-via", 1, "Development"));
        var answered = await Service().SaveAnswers(created.SessionId, new(Guid.NewGuid(), created.Version, [
            DesignDocumentTests.Answer("ship-via-catalog", ShipViaCatalog.Defaults),
            DesignDocumentTests.Answer("ship-via-default", "next-day")]));
        var plan = await Service().Preview(answered.SessionId);
        Assert.That(plan.CanApply, Is.True);
        await settings.SaveShipVia("Development", new(after.Version, ShipViaCatalog.Defaults, "two-day"));
        Assert.ThrowsAsync<DERP.Abstractions.OperationBlockedException>(() => Service().Apply(answered.SessionId, ApplyRequest(plan)));
        var fresh = await Service().Preview(answered.SessionId);
        await Service().Apply(answered.SessionId, ApplyRequest(fresh));
        Assert.That((await settings.Read("Development")).DefaultShipVia.Value, Is.EqualTo("next-day"));
    }
}
