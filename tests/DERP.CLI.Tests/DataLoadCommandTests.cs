using System.Text.Json;
using DERP.GL;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.CLI.Tests;

[NonParallelizable]
public sealed class DataLoadParsingTests
{
    internal static string DataDirectory
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "derp.slnx"))) dir = dir.Parent;
            return Path.Combine(dir!.FullName, "test-data/test-companies/v23/data");
        }
    }
    [TestCase("data-load", "--help")]
    [TestCase("data-load", "validate", "--help")]
    [TestCase("data-load", "preview", "--help")]
    [TestCase("data-load", "run", "--help")]
    public async Task Help_is_offline(params string[] args)
    {
        var output = new StringWriter();
        Assert.That(await new CliApp(new StringReader(""), output, new StringWriter()).RunAsync(args), Is.Zero);
        Assert.That(output.ToString(), Does.Contain("Usage:"));
    }
    [Test]
    public async Task Validation_is_offline_and_emits_structured_counts()
    {
        var oldConnection = Environment.GetEnvironmentVariable("ConnectionStrings__Derp");
        var oldActor = Environment.GetEnvironmentVariable("DERP_ACTOR");
        try
        {
            Environment.SetEnvironmentVariable("ConnectionStrings__Derp", null);
            Environment.SetEnvironmentVariable("DERP_ACTOR", null);
            var output = new StringWriter(); var error = new StringWriter();
            var code = await new CliApp(new StringReader(""), output, error).RunAsync(["data-load", "validate", DataDirectory, "--json"]);
            Assert.That(code, Is.Zero, error.ToString());
            using var doc = JsonDocument.Parse(output.ToString());
            Assert.That(doc.RootElement.GetProperty("counts").GetProperty("items").GetInt32(), Is.EqualTo(12));
            output.GetStringBuilder().Clear();
            code = await new CliApp(new StringReader(""), output, error).RunAsync(["data-load", "validate", Path.Combine(DataDirectory, "absent"), "--json"]);
            Assert.That(code, Is.EqualTo(2));
            using var failure = JsonDocument.Parse(error.ToString());
            Assert.That(failure.RootElement.GetProperty("diagnostics")[0].GetProperty("file").GetString(), Is.EqualTo("manifest.json"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("ConnectionStrings__Derp", oldConnection);
            Environment.SetEnvironmentVariable("DERP_ACTOR", oldActor);
        }
    }
    [Test]
    public async Task Default_validation_output_is_a_readable_file_report_not_nested_JSON()
    {
        var output = new StringWriter(); var error = new StringWriter();
        var code = await new CliApp(new StringReader(""), output, error).RunAsync(["data-load", "validate", DataDirectory]);
        var report = output.ToString();
        Assert.Multiple(() =>
        {
            Assert.That(code, Is.Zero, error.ToString());
            Assert.That(error.ToString(), Is.Empty);
            Assert.That(report, Does.Contain("Validation passed"));
            Assert.That(report, Does.Contain("v23 (v23)"));
            Assert.That(report, Does.Contain("USD"));
            Assert.That(report, Does.Contain("Records"));
            Assert.That(report, Does.Contain("supplier-items.json"));
            Assert.That(report, Does.Contain("posting-accounts.json"));
            Assert.That(report, Does.Contain("No database was checked or changed"));
            Assert.That(report, Does.Not.Contain("{"));
            Assert.That(report, Does.Not.Contain("currencyCode"));
            Assert.That(report.Contains('\u001b'), Is.False, "Captured output must not contain terminal escape codes.");
            Assert.That(report, Does.Not.Contain("\"counts\""));
        });
    }

    [Test]
    public async Task Default_validation_failure_reports_file_location_and_next_step_on_stderr()
    {
        var output = new StringWriter(); var error = new StringWriter();
        var code = await new CliApp(new StringReader(""), output, error).RunAsync(
            ["data-load", "validate", Path.Combine(DataDirectory, "absent")]);
        Assert.Multiple(() =>
        {
            Assert.That(code, Is.EqualTo(2));
            Assert.That(output.ToString(), Is.Empty);
            Assert.That(error.ToString(), Does.Contain("Validation failed"));
            Assert.That(error.ToString(), Does.Contain("manifest.json"));
            Assert.That(error.ToString(), Does.Contain("No changes committed"));
            Assert.That(error.ToString(), Does.Not.Contain("{"));
            Assert.That(error.ToString().Contains('\u001b'), Is.False);
        });
    }

    [Test]
    public async Task Human_reports_treat_brackets_as_literal_text_and_group_multiple_issues()
    {
        var root = Path.Combine(Path.GetTempPath(), "derp_validation_" + Guid.NewGuid().ToString("N"));
        var directory = Path.Combine(root, "v23", "data");
        Directory.CreateDirectory(directory);
        try
        {
            foreach (var file in Directory.GetFiles(DataDirectory, "*.json"))
                File.Copy(file, Path.Combine(directory, Path.GetFileName(file)));
            // Two broken references produce grouped semantic diagnostics, including array indices.
            var path = Path.Combine(directory, "supplier-items.json");
            var node = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(path))!;
            node["items"]![0]!["itemNumber"] = "MISSING-ONE";
            node["items"]![1]!["itemNumber"] = "MISSING-TWO";
            await File.WriteAllTextAsync(path, node.ToJsonString());
            var output = new StringWriter(); var error = new StringWriter();
            var code = await new CliApp(new StringReader(""), output, error).RunAsync(["data-load", "validate", directory]);
            var report = error.ToString();
            Assert.Multiple(() =>
            {
                Assert.That(code, Is.EqualTo(2));
                Assert.That(report, Does.Contain("Validation failed · 2 issues"));
                Assert.That(report.Split("supplier-items.json").Length - 1, Is.EqualTo(1));
                Assert.That(report, Does.Contain("$.items[0]"));
                Assert.That(report, Does.Contain("$.items[1]"));
                Assert.That(report, Does.Contain("MISSING-ONE"));
                Assert.That(report, Does.Contain("MISSING-TWO"));
            });
        }
        finally { Directory.Delete(root, true); }
    }

    [Test]
    public async Task Invalid_modes_and_missing_actors_are_rejected_before_database_access()
    {
        var output = new StringWriter(); var error = new StringWriter();
        var app = new CliApp(new StringReader(""), output, error);
        Assert.That(await app.RunAsync(["data-load", "run", "--mode", "overwrite"]), Is.EqualTo(1));
        Assert.That(await app.RunAsync(["--connection", "Host=invalid", "--actor", "", "data-load", "run", DataDirectory]), Is.EqualTo(2));
        Assert.That(error.ToString(), Does.Contain("Writes require"));
    }
}

[NonParallelizable]
public sealed class DataLoadPostgresTests
{
    private static async Task SetupFinancialBooks(string connection)
    {
        await DERP.Testing.AccountingPeriodTestSetup.CreateBooks(connection);
        // The directory explicitly references NET30; configuration is not invented by the loader.
        var error = new StringWriter();
        var code = await new CliApp(new StringReader(""), TextWriter.Null, error).RunAsync(
            ["--connection", connection, "--actor", "cli-loader", "terms", "create", "--code", "NET30",
                "--description", "Net 30", "--kind", "NetDays", "--days", "30"]);
        Assert.That(code, Is.Zero, error.ToString());
    }
    [TestCase(false)]
    [TestCase(true)]
    public async Task Human_run_reports_committed_results_with_opt_in_detail_and_unchanged_JSON(bool detailed)
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "derp_cli_run_report_" + Guid.NewGuid().ToString("N") };
        var contexts = ModuleContexts.CreateAll(settings.ConnectionString);
        try
        {
            foreach (var db in contexts) await db.Database.MigrateAsync();
            await SetupFinancialBooks(settings.ConnectionString);
            async Task<(int Code, string Output, string Error)> Execute(string directory, params string[] options)
            {
                var output = new StringWriter(); var error = new StringWriter();
                var code = await new CliApp(new StringReader(""), output, error).RunAsync(
                    ["--connection", settings.ConnectionString, "--actor", "cli-loader", "data-load", "run", directory, .. options]);
                return (code, output.ToString(), error.ToString());
            }
            async Task<string> Report(params string[] options)
            {
                var flags = detailed ? new[] { "--detailed" } : Array.Empty<string>();
                var result = await Execute(DataLoadParsingTests.DataDirectory, [.. flags, .. options]);
                Assert.That(result.Code, Is.Zero, result.Error);
                Assert.That(result.Error, Is.Empty);
                Assert.That(result.Output, Does.Contain("Load completed"));
                Assert.That(result.Output, Does.Contain("Load committed successfully"));
                Assert.That(result.Output, Does.Contain("Posting accounts: ready"));
                Assert.That(result.Output, Does.Not.Contain("Read-only preview"));
                Assert.That(result.Output, Does.Not.Contain("Planned actions"));
                Assert.That(result.Output, Does.Not.Contain("{"));
                Assert.That(result.Output, Does.Not.Contain("accountId"));
                Assert.That(result.Output.Contains((char)27), Is.False);
                if (!detailed)
                {
                    Assert.That(result.Output, Does.Not.Contain("Completed actions"));
                    Assert.That(result.Output, Does.Not.Contain("Public key"));
                }
                return result.Output;
            }
            var inserted = await Report();
            Assert.That(inserted, Does.Contain("Inserted"));
            Assert.That(inserted, Does.Contain("Configuration scope: global"));
            Assert.That(inserted, Does.Contain("Sales:Accounts:Cash"));
            Assert.That(inserted, detailed ? Does.Contain("Completed actions") : Does.Contain("Use --detailed"));
            Assert.That(inserted, detailed ? Does.Contain("0001") : Does.Not.Contain("0001"));
            Assert.That(await contexts.OfType<GlDbContext>().Single().Accounts.CountAsync(), Is.EqualTo(13));

            var repeated = await Report();
            Assert.That(repeated, Does.Contain("No records changed."));
            Assert.That(repeated, Does.Not.Contain("Completed actions"));
            Assert.That(repeated, Does.Not.Contain("Use --detailed"));

            var customers = contexts.OfType<DERP.Customers.CustomersDbContext>().Single();
            var customer = await customers.Customers.SingleAsync(c => c.Number == "0001");
            var originalName = customer.Name;
            customer.Rename("Needs correction");
            await customers.SaveChangesAsync();
            var updated = await Report();
            Assert.That(updated, Does.Contain("Updated"));
            Assert.That(updated, detailed ? Does.Contain("0001") : Does.Not.Contain("0001"));
            Assert.That(await customers.Customers.AsNoTracking().Where(c => c.Id == customer.Id).Select(c => c.Name).SingleAsync(),
                Is.EqualTo(originalName), "The run report describes updates that were actually committed.");

            var skipped = await Report("--mode", "insert-only");
            Assert.That(skipped, Does.Contain("Skipped"));
            Assert.That(skipped, detailed ? Does.Contain("Already exists") : Does.Not.Contain("Already exists"));

            var json = await Execute(DataLoadParsingTests.DataDirectory, "--json");
            var detailedJson = await Execute(DataLoadParsingTests.DataDirectory, "--json", "--detailed");
            Assert.That(json.Code, Is.Zero, json.Error);
            Assert.That(detailedJson.Code, Is.Zero, detailedJson.Error);
            Assert.That(detailedJson.Output, Is.EqualTo(json.Output));
            using var document = JsonDocument.Parse(json.Output);
            Assert.That(document.RootElement.GetProperty("committed").GetBoolean(), Is.True);
            Assert.That(document.RootElement.GetProperty("changes").GetArrayLength(), Is.EqualTo(64),
                "The current directory includes explicit customer/vendor financial-setting records as well as master/bin/posting records.");

            var failure = await Execute(Path.Combine(DataLoadParsingTests.DataDirectory, "missing"), "--detailed");
            Assert.That(failure.Code, Is.EqualTo(2));
            Assert.That(failure.Output, Is.Empty);
            Assert.That(failure.Error, Does.Contain("No changes committed"));
            Assert.That(failure.Error, Does.Not.Contain("Load completed"));
        }
        finally
        {
            foreach (var db in contexts) await db.DisposeAsync();
            await using var gl = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", settings.ConnectionString));
            await gl.Database.EnsureDeletedAsync();
        }
    }

    [Test]
    public async Task CLI_preview_load_reloads_modes_and_existing_master_inquiries_work_end_to_end()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "derp_cli_loader_" + Guid.NewGuid().ToString("N") };
        var contexts = ModuleContexts.CreateAll(settings.ConnectionString);
        try
        {
            foreach (var db in contexts) await db.Database.MigrateAsync();
            await SetupFinancialBooks(settings.ConnectionString);
            async Task<JsonElement> Run(params string[] args)
            {
                var output = new StringWriter(); var error = new StringWriter();
                var prefix = new List<string> { "--connection", settings.ConnectionString, "--json" };
                if (!args.Contains("--actor")) prefix.AddRange(["--actor", "cli-loader"]);
                var code = await new CliApp(new StringReader(""), output, error).RunAsync([.. prefix, .. args]);
                Assert.That(code, Is.Zero, error.ToString() + output.ToString());
                return JsonDocument.Parse(output.ToString()).RootElement.Clone();
            }
            async Task<string> HumanPreview(params string[] options)
            {
                var output = new StringWriter(); var error = new StringWriter();
                var code = await new CliApp(new StringReader(""), output, error).RunAsync(
                    ["--connection", settings.ConnectionString, "--actor", "", "data-load", "preview", DataLoadParsingTests.DataDirectory, .. options]);
                Assert.That(code, Is.Zero, error.ToString());
                var report = output.ToString();
                Assert.That(error.ToString(), Is.Empty);
                Assert.That(report, Does.Contain("Load preview"));
                if (options.Contains("--detailed"))
                    Assert.That(report, Does.Contain("Public key").Or.Contain("No changes to apply."));
                else
                {
                    Assert.That(report, Does.Not.Contain("Planned actions"));
                    Assert.That(report, Does.Not.Contain("Public key"));
                }
                Assert.That(report, Does.Contain("Read-only preview. No changes committed"));
                Assert.That(report, Does.Not.Contain("{"));
                Assert.That(report, Does.Not.Contain("accountId"));
                Assert.That(report.Contains('\u001b'), Is.False);
                return report;
            }
            var human = await HumanPreview();
            Assert.That(human, Does.Contain("GL accounts"));
            Assert.That(human, Does.Contain("Sales:Accounts:Cash"));
            Assert.That(human, Does.Contain("Posting accounts: ready"));
            Assert.That(human, Does.Contain("Mode: upsert"));
            Assert.That(human, Does.Contain("Configuration scope: global"));
            Assert.That(human, Does.Contain("Insert"));
            Assert.That(human, Does.Contain("Use --detailed"));
            var detailedHuman = await HumanPreview("--detailed");
            Assert.That(detailedHuman, Does.Contain("Planned actions"));
            Assert.That(detailedHuman, Does.Contain("0001"));
            Assert.That(detailedHuman, Does.Not.Contain("Use --detailed"));
            Assert.That(await contexts.OfType<GlDbContext>().Single().Accounts.CountAsync(), Is.Zero);
            var missing = await HumanPreview("--mode", "update-only");
            Assert.That(missing, Does.Contain("Posting accounts: incomplete"));
            Assert.That(missing, Does.Contain("Not configured"));
            Assert.That(missing, Does.Not.Contain("Not found"));
            Assert.That(await HumanPreview("--mode", "update-only", "--detailed"), Does.Contain("Not found"));
            var preview = await Run("data-load", "preview", DataLoadParsingTests.DataDirectory, "--actor", "");
            Assert.That(preview.GetProperty("committed").GetBoolean(), Is.False);
            var result = await Run("data-load", "run", DataLoadParsingTests.DataDirectory);
            Assert.That(result.GetProperty("postingReady").GetBoolean(), Is.True);
            Assert.That(result.GetProperty("mode").GetString(), Is.EqualTo("Upsert"));
            var unchangedHuman = await HumanPreview();
            Assert.That(unchangedHuman, Does.Contain("No changes to apply."));
            Assert.That(unchangedHuman, Does.Not.Contain("Planned actions"));
            Assert.That(await HumanPreview("--mode", "insert-only"), Does.Not.Contain("Already exists"));
            Assert.That(await HumanPreview("--mode", "insert-only", "--detailed"), Does.Contain("Already exists"));
            Assert.That(await HumanPreview("--detailed"), Does.Not.Contain("Planned actions"));
            var summaryJson = await Run("data-load", "preview", DataLoadParsingTests.DataDirectory);
            var detailedJson = await Run("data-load", "preview", DataLoadParsingTests.DataDirectory, "--detailed");
            Assert.That(detailedJson.GetRawText(), Is.EqualTo(summaryJson.GetRawText()), "--detailed must not alter JSON output.");
            Assert.That(await HumanPreview("--environment", "Development"), Does.Contain("Configuration scope: Development"));
            var customers = contexts.OfType<DERP.Customers.CustomersDbContext>().Single();
            var customer = await customers.Customers.SingleAsync(c => c.Number == "0001");
            var originalName = customer.Name;
            customer.Rename("Edited outside the dataset");
            await customers.SaveChangesAsync();
            Assert.That(await HumanPreview(), Does.Contain("Update"));
            Assert.That(await customers.Customers.AsNoTracking().Where(c => c.Id == customer.Id).Select(c => c.Name).SingleAsync(),
                Is.EqualTo("Edited outside the dataset"), "Preview must not apply the proposed update.");
            customer.Rename(originalName);
            await customers.SaveChangesAsync();
            var repeated = await Run("data-load", "run", DataLoadParsingTests.DataDirectory);
            Assert.That(repeated.GetProperty("changes").EnumerateArray().All(c => c.GetProperty("kind").GetString() == "Unchanged"), Is.True);
            var skipped = await Run("data-load", "run", DataLoadParsingTests.DataDirectory, "--mode", "insert-only");
            Assert.That(skipped.GetProperty("changes").EnumerateArray().All(c => c.GetProperty("kind").GetString() == "Skipped"), Is.True);
            await Run("data-load", "run", DataLoadParsingTests.DataDirectory, "--mode", "update-only");
            Assert.That((await Run("customer", "list")).GetArrayLength(), Is.EqualTo(3));
            Assert.That((await Run("item", "list")).GetArrayLength(), Is.EqualTo(12));
            Assert.That((await Run("config", "get", "Sales:Accounts:Cash")).GetProperty("value").GetString(), Is.EqualTo("1000"));
            var suppliers = await Run("purchasing", "supplier-item", "list", "--item",
                (await Run("item", "list"))[0].GetProperty("number").GetString()!);
            Assert.That(suppliers.GetArrayLength(), Is.GreaterThanOrEqualTo(1));
        }
        finally
        {
            foreach (var db in contexts) await db.DisposeAsync();
            await using var gl = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", settings.ConnectionString));
            await gl.Database.EnsureDeletedAsync();
        }
    }
}
