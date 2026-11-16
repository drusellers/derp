using DERP.Abstractions;
using DERP.Web.Processes;

namespace DERP.Web.Tests;

public sealed class DepartmentWorkTests
{
    [TestCase(0, "quiet", "No queued work")]
    [TestCase(1, "active", "Work to do")]
    [TestCase(250, "active", "Work to do")]
    public void Cards_reflect_queue_counts(long count, string state, string label)
    {
        var card = new DepartmentWork(ErpRoles.Get("sales"), [new("draft-orders", "Drafts", 1, count, [])]);
        Assert.Multiple(() =>
        {
            Assert.That(card.Count, Is.EqualTo(count));
            Assert.That(card.State, Is.EqualTo(state));
            Assert.That(card.Label, Is.EqualTo(label));
        });
    }

    [Test]
    public void Unavailable_queue_never_looks_empty_or_complete()
    {
        var card = new DepartmentWork(ErpRoles.Get("warehouse"),
            [new("shipping", "Shipping", 1, 5, []), new("receiving", "Receiving", 1, null, [], true)]);
        Assert.That(card.State, Is.EqualTo("unavailable"));
        Assert.That(card.Label, Is.EqualTo("Work unavailable"));
    }

    [Test]
    public void Counts_sum_entries_not_just_the_visible_page()
    {
        var card = new DepartmentWork(ErpRoles.Get("warehouse"),
            [new("shipping", "Shipping", 1, 32, []), new("receiving", "Receiving", 1, 9, [])]);
        Assert.That(card.Count, Is.EqualTo(41));
    }
}
