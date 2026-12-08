using System.Text.Json;
using DERP.UserInterfaceManagement;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.Customers;
using DERP.Web.Widgets.Receivables;

namespace DERP.Web.Tests;

public sealed class ScreenLayoutTests
{
    private static WidgetRegistry Registry() => new([CustomerDetailsWidget.Definition, CustomerTermsWidget.Definition],
        [new(ScreenKeys.CustomerDetail, "main", "sales.customer-details"), new(ScreenKeys.CustomerDetail, "main", "receivables.customer-terms", 100)]);
    private static PlacementWrite Placement(string json = "{}", int version = 1) => new(Guid.NewGuid(), "sales.customer-details", "main",
        Configuration: JsonSerializer.SerializeToElement(JsonDocument.Parse(json).RootElement), ConfigurationVersion: version);
    [Test]
    public void Normalization_is_typed_versioned_and_preserves_duplicate_widget_occurrences()
    {
        var placements = new ScreenLayoutValidator(Registry()).Normalize(ScreenKeys.CustomerDetail, [Placement(), Placement("{\"showContactDetails\":false}")]);
        Assert.That(placements[0].Configuration.GetProperty("showContactDetails").GetBoolean(), Is.True);
        Assert.That(placements[1].Configuration.GetProperty("showContactDetails").GetBoolean(), Is.False);
        Assert.That(placements[0].Id, Is.Not.EqualTo(placements[1].Id));
    }
    [TestCase("{\"partialView\":\"/tmp/custom.cshtml\"}", 1)]
    [TestCase("{\"showContactDetails\":\"yes\"}", 1)]
    [TestCase("{\"ShowContactDetails\":false}", 1)]
    [TestCase("null", 1)]
    [TestCase("[]", 1)]
    [TestCase("{}", 2)]
    public void Unknown_members_types_and_versions_are_rejected(string json, int version) =>
        Assert.Throws<ArgumentException>(() => new ScreenLayoutValidator(Registry()).Normalize(ScreenKeys.CustomerDetail, [Placement(json, version)]));
    [Test]
    public void Screen_region_identity_and_geometry_are_code_owned()
    {
        var catalog = new ScreenLayoutValidator(Registry());
        var p = Placement();
        foreach (var invalid in new[] { p with { RegionKey = "other" }, p with { WidgetKey = "unknown.widget" },
            p with { ColumnStart = 12, ColumnSpan = 2 }, p with { RowStart = int.MaxValue }, p with { Id = Guid.Empty } })
            Assert.Throws<ArgumentException>(() => catalog.Normalize(ScreenKeys.CustomerDetail, [invalid]));
        Assert.Throws<ArgumentException>(() => catalog.Normalize("unknown.screen", [p]));
        Assert.Throws<ArgumentException>(() => catalog.Normalize(ScreenKeys.CustomerDetail, [p, p]));
        Assert.Throws<ArgumentException>(() => catalog.Normalize(ScreenKeys.CustomerDetail, [null!]));
        Assert.Throws<ArgumentException>(() => catalog.Normalize(ScreenKeys.CustomerDetail, Enumerable.Range(0,129).Select(_ => Placement()).ToArray()));
    }
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }
    [Test]
    public void Cache_is_revision_keyed_bounded_and_expires()
    {
        var clock = new Clock(); var cache = new ScreenLayoutCache(clock);
        LayoutSnapshot Snapshot(Guid id, Guid version) => new(id, ScreenKeys.CustomerDetail, "Test", "global", true, version, clock.Now, null,
            Array.AsReadOnly(new[] { Placement() }));
        var first = new LayoutSelection(Guid.NewGuid(), Guid.NewGuid());
        cache.Put(first, Snapshot(first.Id, first.Version));
        Assert.That(cache.Get(first), Is.Not.Null);
        Assert.That(cache.Get(first with { Version = Guid.NewGuid() }), Is.Null);
        for (var i = 0; i < 256; i++)
        {
            clock.Now += TimeSpan.FromMilliseconds(1);
            var key = new LayoutSelection(Guid.NewGuid(), Guid.NewGuid()); cache.Put(key, Snapshot(key.Id, key.Version));
        }
        Assert.That(cache.Get(first), Is.Null);
        var last = new LayoutSelection(Guid.NewGuid(), Guid.NewGuid()); cache.Put(last, Snapshot(last.Id, last.Version));
        clock.Now += TimeSpan.FromMinutes(2);
        Assert.That(cache.Get(last), Is.Null);
        var huge = Snapshot(last.Id, last.Version) with { Placements = Array.AsReadOnly(Enumerable.Range(0,128).Select(_ => Placement()).ToArray()) };
        cache.Put(last, huge);
        Assert.That(cache.Get(last), Is.Null, "Oversized snapshots are not retained.");
    }
}
