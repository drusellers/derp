using System.CommandLine;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private void GovernedJournals(Command group)
    {
        var validateId = new Argument<Guid>("id");
        var validateCommand = CallerId("--command-id");
        var validateVersion = new Option<Guid>("--version") { Required = true };
        var validate = new Command("mark-validated", "Retain validation evidence; future posting still rechecks all rules.") { validateId, validateCommand, validateVersion };
        Bind(validate, true, async (db, p, ct) => new(await JournalMaintenanceForCli(db, p).Validate(
            new(p.GetValue(validateCommand), p.GetValue(validateId), p.GetValue(validateVersion)), ct)));
        group.Subcommands.Add(validate);

        var cancelId = new Argument<Guid>("id");
        var cancelCommand = CallerId("--command-id");
        var cancelVersion = new Option<Guid>("--version") { Required = true };
        var cancelReason = Required("--reason", "Single-line audit reason (1–500 characters).");
        var cancel = new Command("cancel", "Retain an unposted manual journal as cancelled; no balance effects.") { cancelId, cancelCommand, cancelVersion, cancelReason };
        Bind(cancel, true, async (db, p, ct) => new(await JournalMaintenanceForCli(db, p).Cancel(
            new(p.GetValue(cancelCommand), p.GetValue(cancelId), p.GetValue(cancelVersion), p.GetValue(cancelReason)!), ct)));
        group.Subcommands.Add(cancel);

        var reverseId = new Argument<Guid>("id");
        var reverseCommand = CallerId("--command-id");
        var reverseVersion = new Option<Guid>("--version") { Required = true };
        var reversalId = new Option<Guid>("--reversal-id") { Required = true, Description = "Stable new compensating journal UUID." };
        var date = Required("--date", "Explicit accounting date for the compensating journal.");
        var reason = Required("--reason", "Single-line audit reason (1–500 characters).");
        var reverse = new Command("reverse", "Create one exact compensating journal; original stays posted. Source documents must be corrected by their owner.")
            { reverseId, reverseCommand, reverseVersion, reversalId, date, reason };
        Bind(reverse, true, async (db, p, ct) => new(await JournalMaintenanceForCli(db, p).Reverse(
            new(p.GetValue(reverseCommand), p.GetValue(reverseId), p.GetValue(reverseVersion), p.GetValue(reversalId), Date(p.GetValue(date)!), p.GetValue(reason)!), ct)));
        group.Subcommands.Add(reverse);

        var historyId = new Argument<Guid>("id");
        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 100 };
        var offset = new Option<int>("--offset") { DefaultValueFactory = _ => 0 };
        var history = new Command("history", "Read bounded immutable journal command receipts.") { historyId, limit, offset };
        Bind(history, false, async (db, p, ct) => new(await JournalMaintenanceForCli(db, p).History(p.GetValue(historyId), p.GetValue(limit), p.GetValue(offset), ct)));
        group.Subcommands.Add(history);
    }
}
