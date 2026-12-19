using System.Globalization;
using System.Text.Json;
using DERP.GL;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.CLI.Tests;

public sealed class CliParsingTests
{
    [TestCase("--help")]
    [TestCase("gl", "--help")]
    [TestCase("gl", "account", "--help")]
    [TestCase("gl", "journal", "--help")]
    public async Task Help_needs_no_database(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = await new CliApp(new StringReader(""), output, error).RunAsync(args);
        Assert.Multiple(() =>
        {
            Assert.That(code, Is.Zero);
            Assert.That(output.ToString(), Does.Contain("Usage:"));
            Assert.That(error.ToString(), Is.Empty);
        });
    }

    [TestCase("gl", "journal", "show", "not-a-guid")]
    [TestCase("gl", "account", "create", "1000", "--name", "Cash")]
    [TestCase("gl", "account", "create", "1000", "--name", "Cash", "--type", "nonsense")]
    [TestCase("gl", "trial-balance")]
    [TestCase("gl", "journal", "unpost")]
    public async Task Invalid_commands_fail_before_database_access(params string[] args)
    {
        var error = new StringWriter();
        var code = await new CliApp(new StringReader(""), new StringWriter(), error).RunAsync(args);
        Assert.Multiple(() =>
        {
            Assert.That(code, Is.EqualTo(1));
            Assert.That(error.ToString(), Is.Not.Empty);
        });
    }

    [Test]
    public async Task Missing_connection_produces_structured_error_without_stdout()
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = await new CliApp(new StringReader(""), output, error)
            .RunAsync(["gl", "account", "list", "--connection", "", "--json"]);
        var failure = JsonDocument.Parse(error.ToString()).RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(code, Is.EqualTo(2));
            Assert.That(output.ToString(), Is.Empty);
            Assert.That(failure.GetProperty("code").GetInt32(), Is.EqualTo(2));
            Assert.That(failure.GetProperty("error").GetString(), Does.Contain("explicitly"));
        });
    }

    [TestCase("warehouse-execution", "wms.warehouse-execution.warehouse-execution-operations.confirm-pick", "wms.warehouse-execution.confirm-pick", "warehouse-work confirm-pick")]
    [TestCase("sales-operations", "sales-operations.sales-accounting.submit-order", "sales-operations.submit-sales-order", "sales order submit")]
    [TestCase("general-ledger", "fms.general-ledger.gl-reports.trial-balance", "fms.general-ledger.gl-reports.trial-balance", "gl trial-balance")]
    public async Task Module_discovery_verifies_bound_cli_commands_without_database(string module, string operationId,
        string capabilityId, string invocation)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = await new CliApp(TextReader.Null, output, error).RunAsync(["modules", "show", module, "--json", "--connection", ""]);
        Assert.That(code, Is.Zero, error.ToString());
        using var document = JsonDocument.Parse(output.ToString());
        var snapshot = document.RootElement;
        var binding = snapshot.GetProperty("surfaces").EnumerateArray().Single(s => s.GetProperty("invocation").GetString() == invocation);
        Assert.That(binding.GetProperty("bindingVerified").GetBoolean(), Is.True);
        Assert.That(binding.GetProperty("operationId").GetString(), Is.EqualTo(operationId));
        Assert.That(binding.GetProperty("businessCapabilityId").GetProperty("value").GetString(), Is.EqualTo(capabilityId));
        var coverage = snapshot.GetProperty("interfaceCoverage");
        var row = coverage.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("operationId").GetString() == operationId
            && r.GetProperty("interface").GetString() == "cli");
        Assert.That(row.GetProperty("state").GetString(), Is.EqualTo("supported"));
        Assert.That(coverage.GetProperty("totals").GetProperty("assessedRequired").GetInt32(), Is.EqualTo(1));
    }

    [Test]
    public void Account_rename_and_reactivation_are_domain_operations()
    {
        var account = new Account("1000", "Cash", AccountType.Asset);
        account.Deactivate();
        account.Activate();
        account.Rename(" Operating Cash ");
        Assert.Multiple(() =>
        {
            Assert.That(account.IsActive, Is.True);
            Assert.That(account.Name, Is.EqualTo("Operating Cash"));
            Assert.Throws<ArgumentException>(() => account.Rename(" "));
            Assert.Throws<ArgumentException>(() => account.Rename(new string('x', 201)));
        });
    }
}

[TestFixture]
[NonParallelizable]
public sealed partial class CliPostgresTests
{
    private string ConnectionString = null!;
    private ServiceProvider services = null!;

    [SetUp]
    public async Task SetUp()
    {
        var settings = new Npgsql.NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_CLI_TEST_POSTGRES_CONNECTION_STRING")
            ?? "Host=localhost;Port=54329;Username=derp;Password=derp") { Database = "derp_cli_journal_" + Guid.NewGuid().ToString("N") };
        ConnectionString = settings.ConnectionString;
        var collection = new ServiceCollection();
        collection.AddDerpGl(o => { o.ConnectionString = ConnectionString; o.EnableRetryOnFailure = false; });
        services = collection.BuildServiceProvider(validateScopes: true);
        var contexts = DERP.Migrations.ModuleContexts.CreateAll(ConnectionString);
        try { foreach (var module in contexts) await module.Database.MigrateAsync(); }
        finally { foreach (var module in contexts) await module.DisposeAsync(); }
        await DERP.Testing.AccountingPeriodTestSetup.CreateYear(ConnectionString);
    }

    [TearDown]
    public async Task TearDown()
    {
        if (services is not null) await services.DisposeAsync();
        if (ConnectionString is not null)
        {
            await using var cleanup = new GlDbContext(new DbContextOptionsBuilder<GlDbContext>().UseNpgsql(ConnectionString).Options);
            await cleanup.Database.EnsureDeletedAsync(); // Only this test's unique disposable database.
        }
    }

    [Test]
    public async Task Complete_account_and_manual_journal_loop()
    {
        await Accounts();
        var created = await Ok("gl", "journal", "create", "--date", "2026-08-01", "--description", "Owner [investment]");
        var id = created.GetProperty("id").GetString()!;
        var blocked = await Run(["gl", "journal", "validate", id]);
        Assert.That(blocked.Code, Is.EqualTo(2));
        Assert.That(JsonDocument.Parse(blocked.Output).RootElement.GetProperty("canPost").GetBoolean(), Is.False);
        await Ok("gl", "journal", "add-line", id, "--account", "1000", "--debit", "1000.00");
        await Ok("gl", "journal", "add-line", id, "--account", "3000", "--credit", "1000.00");
        var valid = await Ok("gl", "journal", "validate", id);
        Assert.That(valid.GetProperty("canPost").GetBoolean(), Is.True);
        var before = await Ok("gl", "account", "balance", "1000", "--as-of", "2026-08-31");
        Assert.That(before.GetProperty("signedBalance").GetDecimal(), Is.Zero);
        var posted = await Ok("gl", "journal", "post", id);
        Assert.Multiple(() =>
        {
            Assert.That(posted.GetProperty("status").GetString(), Is.EqualTo("Posted"));
            Assert.That(posted.GetProperty("createdBy").GetString(), Is.EqualTo("cli-tester"));
            Assert.That(posted.GetProperty("postedBy").GetString(), Is.EqualTo("cli-tester"));
            Assert.That(posted.GetProperty("difference").GetDecimal(), Is.Zero);
        });
        Assert.That((await Run(["gl", "journal", "post", id])).Code, Is.EqualTo(2));
        Assert.That((await Run(["gl", "journal", "add-line", id, "--account", "1000", "--debit", "1"])).Code, Is.EqualTo(2));
        var shown = await Ok("gl", "journal", "show", id);
        Assert.That(shown.GetProperty("lines").GetArrayLength(), Is.EqualTo(2));
        var human = await Run(["gl", "journal", "show", id], json: false);
        Assert.Multiple(() =>
        {
            Assert.That(human.Code, Is.Zero, human.Error);
            Assert.That(human.Output, Does.Contain("Owner [investment]"));
        });
        var list = await Ok("gl", "journal", "list", "--status", "posted", "--from", "2026-08-01", "--to", "2026-08-31", "--limit", "1");
        Assert.That(list.GetArrayLength(), Is.EqualTo(1));
        Assert.That((await Ok("gl", "journal", "list", "--offset", "1")).GetArrayLength(), Is.Zero);
    }

    [Test]
    public async Task File_import_is_atomic_strict_and_decimal_safe()
    {
        await Accounts();
        const string invalid = """{"date":"2026-08-01","description":"Invalid","lines":[{"account":"1000","debit":10},{"account":"missing","credit":10}]}""";
        Assert.That((await Run(["gl", "journal", "create", "--file", "-"], invalid)).Code, Is.EqualTo(3));
        Assert.That((await Ok("gl", "journal", "list")).GetArrayLength(), Is.Zero);
        const string precision = """{"date":"2026-08-01","description":"Precision","lines":[{"account":"1000","debit":1.001}]}""";
        Assert.That((await Run(["gl", "journal", "create", "--file", "-"], precision)).Code, Is.EqualTo(2));
        const string unknown = """{"date":"2026-08-01","description":"Typo","limes":[]}""";
        Assert.That((await Run(["gl", "journal", "create", "--file", "-"], unknown)).Code, Is.EqualTo(2));
        Assert.That((await Ok("gl", "journal", "list")).GetArrayLength(), Is.Zero);
        var created = await Import("2026-08-01", 12.34m, post: false);
        Assert.That(created.GetProperty("debit").GetDecimal(), Is.EqualTo(12.34m));
        Assert.That(created.GetProperty("status").GetString(), Is.EqualTo("Draft"));
    }

    [Test]
    public async Task Reports_use_posted_accounting_dates_opening_balances_and_credit_conventions()
    {
        await Accounts();
        await Import("2026-07-31", 100, post: true);
        await Import("2026-08-01", 20, post: true);
        await Import("2026-08-31", 30, post: true);
        await Import("2026-09-01", 90, post: true);
        await Import("2026-08-15", 999, post: false);
        await Ok("gl", "account", "deactivate", "3000");
        var trial = await Ok("gl", "trial-balance", "--as-of", "2026-08-31");
        Assert.Multiple(() =>
        {
            Assert.That(trial.GetProperty("totalDebit").GetDecimal(), Is.EqualTo(150));
            Assert.That(trial.GetProperty("totalCredit").GetDecimal(), Is.EqualTo(150));
        });
        var equity = await Ok("gl", "account", "balance", "3000", "--as-of", "2026-08-31");
        Assert.Multiple(() =>
        {
            Assert.That(equity.GetProperty("signedBalance").GetDecimal(), Is.EqualTo(-150));
            Assert.That(equity.GetProperty("creditBalance").GetDecimal(), Is.EqualTo(150));
        });
        var ledger = await Ok("gl", "account", "ledger", "1000", "--from", "2026-08-01", "--to", "2026-08-31");
        Assert.Multiple(() =>
        {
            Assert.That(ledger.GetProperty("openingBalance").GetDecimal(), Is.EqualTo(100));
            Assert.That(ledger.GetProperty("closingBalance").GetDecimal(), Is.EqualTo(150));
            Assert.That(ledger.GetProperty("lines").GetArrayLength(), Is.EqualTo(2));
            Assert.That(ledger.GetProperty("lines")[0].GetProperty("runningBalance").GetDecimal(), Is.EqualTo(120));
        });
        var early = await Ok("gl", "account", "ledger", "1000", "--from", "2026-01-01", "--to", "2026-01-31");
        Assert.That(early.GetProperty("closingBalance").GetDecimal(), Is.Zero);
    }

    [Test]
    public async Task Inactive_accounts_block_preview_and_execution_without_writes()
    {
        await Accounts();
        var journal = await Import("2026-08-01", 10, post: false);
        var id = journal.GetProperty("id").GetString()!;
        await Ok("gl", "account", "deactivate", "1000");
        Assert.That((await Run(["gl", "journal", "validate", id])).Code, Is.EqualTo(2));
        Assert.That((await Run(["gl", "journal", "post", id])).Code, Is.EqualTo(2));
        var shown = await Ok("gl", "journal", "show", id);
        Assert.That(shown.GetProperty("status").GetString(), Is.EqualTo("Draft"));
        Assert.That(shown.GetProperty("version").GetString(), Is.EqualTo(journal.GetProperty("version").GetString()));
        await Ok("gl", "account", "activate", "1000");
        await Ok("gl", "account", "update", "1000", "--name", "Operating Cash");
        var active = await Ok("gl", "account", "list", "--type", "asset");
        Assert.That(active[0].GetProperty("name").GetString(), Is.EqualTo("Operating Cash"));
        await Ok("gl", "journal", "post", id);
    }

    [Test]
    public async Task File_path_input_works_and_cannot_mix_with_header_flags()
    {
        await Accounts();
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, """{"date":"2026-08-01","description":"From file","lines":[{"account":"1000","debit":50},{"account":"3000","credit":50}]}""");
            var imported = await Ok("gl", "journal", "create", "--file", path);
            Assert.That(imported.GetProperty("debit").GetDecimal(), Is.EqualTo(50));
            var invalid = await Run(["gl", "journal", "create", "--file", path, "--description", "Conflict"]);
            Assert.That(invalid.Code, Is.EqualTo(2));
            Assert.That((await Ok("gl", "journal", "list")).GetArrayLength(), Is.EqualTo(1));
        }
        finally { File.Delete(path); }
    }

    [Test]
    public async Task Shared_reports_work_with_default_retrying_registration()
    {
        var collection = new ServiceCollection();
        collection.AddDerpGl(o => o.ConnectionString = ConnectionString);
        await using var provider = collection.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<GlDbContext>();
        var account = new Account("1000", "Cash", AccountType.Asset);
        db.Accounts.Add(account);
        await db.SaveChangesAsync();
        var reports = new GlReports(db);
        var trial = await reports.TrialBalanceAsync(new DateOnly(2026, 8, 31));
        var ledger = await reports.LedgerAsync("1000", new DateOnly(2026, 8, 1), new DateOnly(2026, 8, 31));
        Assert.Multiple(() =>
        {
            Assert.That(db.Database.CreateExecutionStrategy().RetriesOnFailure, Is.True);
            Assert.That(trial.Accounts.Count, Is.EqualTo(1));
            Assert.That(trial.TotalDebit, Is.Zero);
            Assert.That(ledger.ClosingBalance, Is.Zero);
        });
    }

    [Test]
    public async Task Invalid_inputs_and_missing_actor_fail_cleanly()
    {
        Assert.That((await Run(["gl", "account", "create", "1000", "--name", "Cash", "--type", "asset", "--actor", ""])).Code, Is.EqualTo(2));
        Assert.That((await Run(["gl", "account", "show", "missing"])).Code, Is.EqualTo(3));
        Assert.That((await Run(["gl", "journal", "list", "--limit", "0"])).Code, Is.EqualTo(2));
        Assert.That((await Run(["gl", "trial-balance", "--as-of", "08/31/2026"])).Code, Is.EqualTo(2));
        Assert.That((await Run(["gl", "account", "ledger", "1000", "--from", "2026-09-01", "--to", "2026-08-01"])).Code, Is.EqualTo(2));
        var empty = await Ok("gl", "trial-balance", "--as-of", "2026-08-31");
        Assert.That(empty.GetProperty("totalDebit").GetDecimal(), Is.Zero);
    }

    [Test]
    public async Task Decimal_flags_use_invariant_culture()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            await Accounts();
            var journal = await Ok("gl", "journal", "create", "--date", "2026-08-01", "--description", "Culture");
            var id = journal.GetProperty("id").GetString()!;
            var line = await Ok("gl", "journal", "add-line", id, "--account", "1000", "--debit", "12.34");
            Assert.That(line.GetProperty("debit").GetDecimal(), Is.EqualTo(12.34m));
            Assert.That((await Run(["gl", "journal", "add-line", id, "--account", "1000", "--debit", "12,34"])).Code, Is.EqualTo(2));
        }
        finally { CultureInfo.CurrentCulture = original; }
    }

    private async Task Accounts()
    {
        await Ok("gl", "account", "create", "1000", "--name", "Cash", "--type", "asset");
        await Ok("gl", "account", "create", "3000", "--name", "Owner Equity", "--type", "equity");
    }

    private async Task<JsonElement> Import(string date, decimal amount, bool post)
    {
        var content = JsonSerializer.Serialize(new { date, description = "Imported entry", lines = new[]
        {
            new { account = "1000", debit = amount, credit = 0m },
            new { account = "3000", debit = 0m, credit = amount }
        }});
        var result = await Run(["gl", "journal", "create", "--file", "-"], content);
        Assert.That(result.Code, Is.Zero, result.Error);
        var journal = JsonDocument.Parse(result.Output).RootElement.Clone();
        if (post) return await Ok("gl", "journal", "post", journal.GetProperty("id").GetString()!);
        return journal;
    }

    private async Task<JsonElement> Ok(params string[] args)
    {
        var result = await Run(args);
        Assert.That(result.Code, Is.Zero, result.Error);
        Assert.That(result.Error, Is.Empty);
        return JsonDocument.Parse(result.Output).RootElement.Clone();
    }

    private async Task<(int Code, string Output, string Error)> Run(string[] args, string stdin = "", bool json = true)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var options = new List<string> { "--connection", ConnectionString };
        if (!args.Contains("--actor")) options.AddRange(["--actor", "cli-tester"]);
        if (json) options.Add("--json");
        options.AddRange(args);
        var code = await new CliApp(new StringReader(stdin), output, error).RunAsync(options.ToArray());
        return (code, output.ToString(), error.ToString());
    }
}
