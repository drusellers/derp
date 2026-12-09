using DERP.EventManagement;
using DERP.GL;
using Microsoft.EntityFrameworkCore;

namespace DERP.Accounting.Tests;

public sealed partial class SalesAccountingTests
{
    [Test]
    public async Task Receipt_journal_retains_business_occurrence_accounting_date_and_system_recording_time_separately()
    {
        var receipt = await workflow.CreateReceipt(Guid.NewGuid(), customer.Id, Date.AddDays(-2), 10, "Later accounting recognition");
        var id = await workflow.PostReceipt(receipt.Id, Date);
        var journal = await Gl.JournalEntries.AsNoTracking().SingleAsync(j => j.Id == id);
        Assert.Multiple(() =>
        {
            Assert.That(journal.OccurrenceDate, Is.EqualTo(receipt.ReceiptDate));
            Assert.That(journal.AccountingDate, Is.EqualTo(Date));
            Assert.That(journal.RecordedAt, Is.EqualTo(Now));
        });
        var events = contexts.OfType<EventDbContext>().Single();
        Assert.That(await events.Events.CountAsync(e => e.Type == JournalEvents.Posted), Is.EqualTo(1));
        Assert.That(await workflow.PostReceipt(receipt.Id, Date), Is.EqualTo(id));
        Assert.That(await events.Events.CountAsync(e => e.Type == JournalEvents.Posted), Is.EqualTo(1));
    }
}
