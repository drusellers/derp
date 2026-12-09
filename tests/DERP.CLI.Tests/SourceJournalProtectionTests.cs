using DERP.GL;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.CLI.Tests;

public sealed partial class CliPostgresTests
{
    [TestCase("--source-module", "Sales")]
    [TestCase("--source-document-id", "SO-001")]
    public async Task Manual_CLI_cannot_create_process_tagged_journals(string flag, string value)
    {
        var result = await Run(["gl", "journal", "create", "--date", "2026-08-01", "--description", "Manual", flag, value]);
        Assert.That(result.Code, Is.EqualTo(2));
        await using var scope = services.CreateAsyncScope();
        Assert.That(await scope.ServiceProvider.GetRequiredService<GlDbContext>().JournalEntries.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Manual_CLI_cannot_append_to_or_post_process_owned_journals_even_with_trusted_credentials()
    {
        await Accounts();
        var id = Guid.NewGuid();
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GlDbContext>();
            var cash = await db.Accounts.SingleAsync(a => a.Number == "1000");
            var equity = await db.Accounts.SingleAsync(a => a.Number == "3000");
            var journal = new JournalEntry(new(2026, 8, 1), "Process draft", "Sales", "SO-001") { Id = id };
            journal.AddPosting(cash.Id, 10, 0); journal.AddPosting(equity.Id, 0, 10);
            db.JournalEntries.Add(journal); await db.SaveChangesAsync();
        }
        Assert.That((await Run(["gl", "journal", "add-line", id.ToString(), "--account", "1000", "--debit", "5"])).Code, Is.EqualTo(2));
        Assert.That((await Run(["gl", "journal", "post", id.ToString()])).Code, Is.EqualTo(2));
        await using var verify = services.CreateAsyncScope();
        var retained = await verify.ServiceProvider.GetRequiredService<GlDbContext>().JournalEntries.Include(j => j.Postings).SingleAsync(j => j.Id == id);
        Assert.That(retained.Status, Is.EqualTo(JournalEntryStatus.Draft));
        Assert.That(retained.Postings, Has.Count.EqualTo(2));
        Assert.That(retained.PostedAt, Is.Null);
    }
}
