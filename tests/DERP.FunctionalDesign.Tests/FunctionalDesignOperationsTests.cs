using System.Text.Json;
using DERP.Abstractions;
using DERP.Configuration;
using DERP.Customers;
using DERP.GL;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.FunctionalDesign.Tests;

[NonParallelizable]
public sealed partial class FunctionalDesignOperationsTests
{
    private NpgsqlDataSource source = null!;
    private NpgsqlConnection admin = null!;
    private string database = null!;
    private DbContext[] contexts = [];
    private ConfigurationDbContext Config => contexts.OfType<ConfigurationDbContext>().Single();
    private FunctionalDesignDbContext Db => contexts.OfType<FunctionalDesignDbContext>().Single();
    private GlDbContext Gl => contexts.OfType<GlDbContext>().Single();
    private sealed class Actor(string id = "fdd-test") : ICurrentActor { public string ActorId => id; }
    private sealed class Access(string? deny = null) : IOperationAuthorizer
    { public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(operation != deny); }
    private FunctionalDesignOperations Service(string? deny = null, string actor = "fdd-test") => new(source, TimeProvider.System, new Actor(actor), new Access(deny));

    [SetUp]
    public async Task SetUp()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING") ?? ModuleContexts.DesignTimeConnection) { Database = "postgres" };
        admin = new(settings.ConnectionString); await admin.OpenAsync();
        database = "derp_fdd_test_" + Guid.NewGuid().ToString("N");
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin)) await create.ExecuteNonQueryAsync();
        settings.Database = database; contexts = ModuleContexts.CreateAll(settings.ConnectionString);
        foreach (var context in contexts) await context.Database.MigrateAsync();
        source = NpgsqlDataSource.Create(settings.ConnectionString);
        await DERP.Testing.AccountingPeriodTestSetup.CreateYear(settings.ConnectionString);
        Gl.AddRange(new Account("1100", "AR", AccountType.Asset), new Account("1110", "Other AR", AccountType.Asset), new Account("1000", "Cash", AccountType.Asset),
            new Account("4000", "Revenue", AccountType.Revenue), new Account("4100", "Freight revenue", AccountType.Revenue), new Account("2200", "Tax", AccountType.Liability));
        await Gl.SaveChangesAsync();
    }
    [TearDown]
    public async Task TearDown()
    {
        foreach (var context in contexts) await context.DisposeAsync();
        if (source is not null) await source.DisposeAsync();
        if (admin is not null) { await using var drop = new NpgsqlCommand($"DROP DATABASE \"{database}\" WITH (FORCE)", admin); await drop.ExecuteNonQueryAsync(); await admin.DisposeAsync(); }
    }
    [TestCase("simulated-tax-exemptions", 1)]
    [TestCase("sales-tax-and-posting", 2)]
    public async Task Simulated_exemptions_require_existing_customers_and_direct_edits_invalidate_review(string definitionId, int definitionVersion)
    {
        var customer = new Customer("Exempt test");
        var customers = contexts.OfType<CustomersDbContext>().Single();
        customers.Add(customer); await customers.SaveChangesAsync();
        var service = Service();
        var created = await service.Create(new(Guid.NewGuid(), Guid.NewGuid(), "Tax exemptions", definitionId, definitionVersion, "Development"));
        var answered = await service.SaveAnswers(created.SessionId, new(Guid.NewGuid(), created.Version,
            (definitionId == "sales-tax-and-posting" ? DesignDocumentTests.CompleteAnswers() : [])
                .Append(DesignDocumentTests.Answer("exemptions", new[] { new DERP.Tax.StubTaxExemption(customer.Id, "Resale simulation") })).ToArray()));
        var plan = await service.Preview(answered.SessionId);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.References.Any(r => r.Id == customer.Id && r.Kind == "customer"), Is.True);
        Assert.That(plan.Changes.Select(c => c.Key), Does.Contain(DERP.Tax.StubTaxOptions.ExemptionsKey));
        await Set(DERP.Tax.StubTaxOptions.ExemptionsKey, "[]", "Development");
        Assert.ThrowsAsync<OperationBlockedException>(() => service.Apply(answered.SessionId, ApplyRequest(plan)));
        var fresh = await service.Preview(answered.SessionId);
        await service.Apply(answered.SessionId, ApplyRequest(fresh));
        Assert.That(await Config.ConfigurationEntries.AsNoTracking().Where(c => c.Key == DERP.Tax.StubTaxOptions.ExemptionsKey && c.EnvironmentName == "Development").Select(c => c.Value).SingleAsync(), Does.Contain("Resale simulation"));
    }

    private async Task<DesignCommandResult> Interview(bool complete = true, string scope = "")
    {
        var result = await Service().Create(new(Guid.NewGuid(), Guid.NewGuid(), "Configure sales", "sales-tax-and-posting", 1, scope));
        return complete ? await Service().SaveAnswers(result.SessionId, new(Guid.NewGuid(), result.Version, DesignDocumentTests.CompleteAnswers())) : result;
    }
    private Task Set(string key, string value, string scope = "") => new DerpConfigurationStore(Config).SetAsync(new(key, value, scope));
    private static ApplyDesign ApplyRequest(DesignPlan plan) => new(Guid.NewGuid(), plan.SessionVersion, plan.Fingerprint);

    [Test]
    public async Task Draft_work_counts_all_pages_checks_read_permissions_and_excludes_applied_interviews()
    {
        for (var n = 0; n < 25; n++)
            await Service().Create(new(Guid.NewGuid(), Guid.NewGuid(), "Draft " + n, "email-sending", 1, ""));
        var operations = await Db.Operations.CountAsync();
        var first = await Service().DraftWork();
        var second = await Service().DraftWork(2);
        Assert.That(first.Count, Is.EqualTo(25));
        Assert.That(first.Rows.Count, Is.EqualTo(20));
        Assert.That(second.Rows.Count, Is.EqualTo(5));
        Assert.That(first.Rows.Select(p => p.Id).Intersect(second.Rows.Select(p => p.Id)), Is.Empty);
        Assert.That(await Db.Operations.CountAsync(), Is.EqualTo(operations));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("ListFunctionalDesigns").DraftWork());
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("ReadFunctionalDesign").DraftWork());
        var interview = first.Rows[0];
        await Service().SaveAnswers(interview.Id, new(Guid.NewGuid(), interview.Version,
            [DesignDocumentTests.Answer("email-provider", "null")]));
        var plan = await Service().Preview(interview.Id);
        await Service().Apply(interview.Id, ApplyRequest(plan));
        Assert.That((await Service().DraftWork()).Count, Is.EqualTo(24));
        Assert.That((await Service().DraftWork()).Rows.Select(r => r.Id), Does.Not.Contain(interview.Id));
        Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Service().DraftWork(0));
    }

    [Test]
    public async Task Email_application_is_scoped_reviewed_idempotent_and_independent_of_sales_setup()
    {
        // Broken unrelated Sales configuration must not block an email interview.
        await Set("Sales:Accounts:Receivables", "missing-account");
        await Set("Email:Directory", "/tmp/retained-global-email");
        var interview = await Service().Create(new(Guid.NewGuid(), Guid.NewGuid(), "Email", "email-sending", 1, "Development"));
        var directory = Path.Combine(Path.GetTempPath(), "derp-fdd-no-write-" + Guid.NewGuid().ToString("N"));
        var saved = await Service().SaveAnswers(interview.SessionId, new(Guid.NewGuid(), interview.Version,
            [DesignDocumentTests.Answer("email-provider", "filesystem"), DesignDocumentTests.Answer("email-directory", directory)]));
        var plan = await Service().Preview(interview.SessionId);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes.Count, Is.EqualTo(2));
        Assert.That(plan.Changes.Single(c => c.Key == "Email:Directory").BeforeEffectiveValue, Is.EqualTo("/tmp/retained-global-email"));
        Assert.That(await Config.ConfigurationEntries.CountAsync(), Is.EqualTo(2));
        await Set("Email:Directory", "/tmp/concurrent-change", "Development");
        Assert.ThrowsAsync<OperationBlockedException>(() => Service().Apply(interview.SessionId, ApplyRequest(plan)));
        plan = await Service().Preview(interview.SessionId);
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("WriteConfiguration").Apply(interview.SessionId, ApplyRequest(plan)));
        var request = ApplyRequest(plan);
        var applied = await Service().Apply(interview.SessionId, request);
        Assert.That((await Service().Apply(interview.SessionId, request)).Version, Is.EqualTo(applied.Version));
        Assert.That(await Config.ConfigurationEntries.AsNoTracking().Where(c => c.EnvironmentName == "Development" && c.Key == "Email:Directory").Select(c => c.Value).SingleAsync(), Is.EqualTo(directory));
        Assert.That(Directory.Exists(directory), Is.False);

        // Switching to null preserves the inactive directory answer/config, but stops filesystem delivery.
        await Service().SaveAnswers(interview.SessionId, new(Guid.NewGuid(), applied.Version, [DesignDocumentTests.Answer("email-provider", "null")]));
        var nullPlan = await Service().Preview(interview.SessionId);
        Assert.That(nullPlan.Changes.Single().Value, Is.EqualTo("null"));
        await Service().Apply(interview.SessionId, ApplyRequest(nullPlan));
        Assert.That(await Config.ConfigurationEntries.AsNoTracking().CountAsync(c => c.EnvironmentName == "Development"), Is.EqualTo(2));
    }

    [Test]
    public async Task Interview_names_and_environment_scopes_are_safe_bounded_metadata()
    {
        Assert.ThrowsAsync<ArgumentException>(async () => await Service().Create(new(Guid.NewGuid(), Guid.NewGuid(), "bad\nname", "sales-tax-and-posting", 1)));
        Assert.ThrowsAsync<ArgumentException>(async () => await Service().Create(new(Guid.NewGuid(), Guid.NewGuid(), "Name", "sales-tax-and-posting", 1, new string('x', 101))));
        Assert.That(await Db.Sessions.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Answer_preview_apply_and_markdown_roundtrip_keep_provenance_and_do_not_write_early()
    {
        var interview = await Interview();
        Assert.That(await Config.ConfigurationEntries.CountAsync(), Is.Zero);
        var plan = await Service().Preview(interview.SessionId);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes.Count, Is.EqualTo(6));
        Assert.That(plan.Database, Is.EqualTo(database));
        var markdown = await Service().Export(interview.SessionId);
        var imported = await Service().Import(interview.SessionId, new(Guid.NewGuid(), markdown));
        Assert.That(imported.Version, Is.Not.EqualTo(interview.Version));
        plan = await Service().Preview(interview.SessionId);
        var request = ApplyRequest(plan);
        var applied = await Service().Apply(interview.SessionId, request);
        var retry = await Service().Apply(interview.SessionId, request);
        Assert.That(retry.Version, Is.EqualTo(applied.Version));
        Assert.That(retry.CommandId, Is.EqualTo(applied.CommandId));
        Assert.That(applied.Status, Is.EqualTo("DatabaseConfigured"));
        Assert.That(await Config.ConfigurationEntries.CountAsync(), Is.EqualTo(6));
        Assert.That(await Config.ConfigurationEntries.Where(c => c.NormalizedKey == "SALES:ACCOUNTS:TAXPAYABLE").Select(c => c.Value).SingleAsync(), Is.EqualTo("2200"));
        var detail = await Service().Detail(interview.SessionId);
        Assert.That(detail.History.Count, Is.EqualTo(4));
        Assert.That(detail.History.Last().Actor, Is.EqualTo("fdd-test"));
        Assert.That(detail.History.Last().EvidenceJson, Does.Contain(plan.Fingerprint));
        Assert.That(detail.Session.DefinitionHash, Is.EqualTo(DesignCatalog.Get("sales-tax-and-posting", 1).Hash));
    }

    [Test]
    public async Task Missing_data_is_a_prerequisite_not_implicitly_created_and_shipping_checks_customer_owned_ship_to()
    {
        var interview = await Interview();
        await Service().SaveAnswers(interview.SessionId, new(Guid.NewGuid(), interview.Version,
            [DesignDocumentTests.Answer("manual-shipping", true), DesignDocumentTests.Answer("shipping-revenue-account", "4100"), DesignDocumentTests.Answer("ship-to-customer", "ACME")]));
        var missing = await Service().Preview(interview.SessionId);
        Assert.That(missing.CanApply, Is.False);
        Assert.That(missing.Items.Single(i => i.QuestionId == "ship-to-customer").State, Is.EqualTo("blocked"));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await Service().Apply(interview.SessionId, ApplyRequest(missing)));
        Assert.That(await Config.ConfigurationEntries.CountAsync(), Is.Zero);
        var customers = contexts.OfType<CustomersDbContext>().Single();
        var customer = new Customer("ACME", "Example"); customers.Add(customer); await customers.SaveChangesAsync();
        Assert.That((await Service().Preview(interview.SessionId)).CanApply, Is.False);
        customers.Add(new CustomerShipTo(Guid.NewGuid(), customer.Id, "MAIN", new("Receiver", "1 Main St", null, "Austin", "TX", "78701", "US"))); await customers.SaveChangesAsync();
        Assert.That((await Service().Preview(interview.SessionId)).CanApply, Is.True);
    }

    [Test]
    public async Task Stale_account_or_configuration_facts_require_a_new_review_and_cannot_partially_apply()
    {
        var interview = await Interview(); var plan = await Service().Preview(interview.SessionId);
        await Set("Tax:Stub:ShippingTaxable", "false");
        Assert.ThrowsAsync<OperationBlockedException>(async () => await Service().Apply(interview.SessionId, ApplyRequest(plan)));
        Assert.That(await Config.ConfigurationEntries.CountAsync(), Is.EqualTo(1));
        plan = await Service().Preview(interview.SessionId);
        var account = await Gl.Accounts.SingleAsync(a => a.Number == "2200"); account.Deactivate(); await Gl.SaveChangesAsync();
        Assert.ThrowsAsync<OperationBlockedException>(async () => await Service().Apply(interview.SessionId, ApplyRequest(plan)));
        Assert.That((await Service().Preview(interview.SessionId)).CanApply, Is.False);
    }

    [Test]
    public async Task Read_denials_prevent_partial_plans_and_application_retry_checks_permissions_and_actor()
    {
        var interview = await Interview(); var plan = await Service().Preview(interview.SessionId); var request = ApplyRequest(plan);
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Service("ReadAccount").Preview(interview.SessionId));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Service("WriteConfiguration").Apply(interview.SessionId, request));
        await Service().Apply(interview.SessionId, request);
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Service("ApplyFunctionalDesign").Apply(interview.SessionId, request));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await Service(actor: "other").Apply(interview.SessionId, request));
    }

    [Test]
    public async Task Answer_versions_hashes_and_reused_command_requests_are_enforced()
    {
        var interview = await Interview();
        var request = new SaveDesignAnswers(Guid.NewGuid(), interview.Version, [DesignDocumentTests.Answer("manual-shipping", true)]);
        var first = await Service().SaveAnswers(interview.SessionId, request);
        Assert.That((await Service().SaveAnswers(interview.SessionId, request)).Version, Is.EqualTo(first.Version));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await Service().SaveAnswers(interview.SessionId, request with { Answers = [DesignDocumentTests.Answer("manual-shipping", false)] }));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(async () => await Service().SaveAnswers(interview.SessionId, request with { CommandId = Guid.NewGuid() }));
        var markdown = await Service().Export(interview.SessionId);
        Assert.ThrowsAsync<ArgumentException>(async () => await Service().Import(interview.SessionId, new(Guid.NewGuid(), markdown.Replace("\"definitionVersion\":1", "\"definitionVersion\":99", StringComparison.Ordinal))));
    }

    [Test]
    public async Task Essay_approval_is_explicit_authorized_and_does_not_become_a_setting()
    {
        var interview = await Interview();
        var answer = DesignDocumentTests.Answer("business-context", "Training assumptions", true, "Reviewed by implementation lead.");
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Service("ReviewFunctionalDesignDecision").SaveAnswers(interview.SessionId, new(Guid.NewGuid(), interview.Version, [answer])));
        await Service().SaveAnswers(interview.SessionId, new(Guid.NewGuid(), interview.Version, [answer with { Reviewed = false, Notes = null }]));
        Assert.That((await Service().Preview(interview.SessionId)).Items.Single(i => i.QuestionId == "business-context").State, Is.EqualTo("manual-review"));
    }

    [Test]
    public async Task Environment_specific_apply_preserves_global_values_and_unrelated_settings()
    {
        await Set("Tax:Stub:ShippingTaxable", "false"); await Set("Unrelated:Setting", "keep");
        var interview = await Interview(scope: "Review"); var plan = await Service().Preview(interview.SessionId);
        Assert.That(plan.Changes.Single(c => c.Key == "Tax:Stub:ShippingTaxable").BeforeSourceEnvironment, Is.EqualTo(""));
        await Service().Apply(interview.SessionId, ApplyRequest(plan));
        Assert.That(await Config.ConfigurationEntries.CountAsync(c => c.EnvironmentName == "Review"), Is.EqualTo(6));
        Assert.That(await Config.ConfigurationEntries.Where(c => c.Key == "Tax:Stub:ShippingTaxable" && c.EnvironmentName == "").Select(c => c.Value).SingleAsync(), Is.EqualTo("false"));
        Assert.That(await Config.ConfigurationEntries.Where(c => c.Key == "Unrelated:Setting").Select(c => c.Value).SingleAsync(), Is.EqualTo("keep"));
    }

    [Test]
    public async Task Receipt_failure_rolls_back_every_configuration_change_then_original_request_can_be_retried()
    {
        var interview = await Interview(); var plan = await Service().Preview(interview.SessionId); var request = ApplyRequest(plan);
        await using var connection = await source.OpenConnectionAsync();
        await using (var fail = new NpgsqlCommand("""
            CREATE FUNCTION functional_design.fail_apply() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN IF NEW.operation = 'ApplyDesign' THEN RAISE EXCEPTION 'injected receipt failure'; END IF; RETURN NEW; END $$;
            CREATE TRIGGER fail_apply BEFORE INSERT ON functional_design.operations FOR EACH ROW EXECUTE FUNCTION functional_design.fail_apply();
            """, connection)) await fail.ExecuteNonQueryAsync();
        Assert.ThrowsAsync<DbUpdateException>(async () => await Service().Apply(interview.SessionId, request));
        Assert.That(await Config.ConfigurationEntries.CountAsync(), Is.Zero);
        Assert.That((await Service().Detail(interview.SessionId)).Session.Version, Is.EqualTo(interview.Version));
        await using (var cleanup = new NpgsqlCommand("DROP TRIGGER fail_apply ON functional_design.operations; DROP FUNCTION functional_design.fail_apply();", connection)) await cleanup.ExecuteNonQueryAsync();
        Assert.That((await Service().Apply(interview.SessionId, request)).Status, Is.EqualTo("DatabaseConfigured"));
    }

    [Test]
    public async Task Concurrent_applications_do_not_apply_a_reviewed_plan_twice_or_lose_decision_evidence()
    {
        var interview = await Interview(); var plan = await Service().Preview(interview.SessionId); var request = ApplyRequest(plan);
        var results = await Task.WhenAll(Service().Apply(interview.SessionId, request), Service().Apply(interview.SessionId, request));
        Assert.That(results[0].Version, Is.EqualTo(results[1].Version));
        Assert.That(await Db.Operations.CountAsync(o => o.Operation == "ApplyDesign"), Is.EqualTo(1));
        Assert.That(await Config.ConfigurationEntries.CountAsync(), Is.EqualTo(6));
    }

    [Test]
    public async Task Used_AR_control_accounts_and_cash_disagreement_require_explicit_accounting_setup()
    {
        await Set("Sales:Accounts:Receivables", "1110");
        var old = await Gl.Accounts.SingleAsync(a => a.Number == "1110"); var revenue = await Gl.Accounts.SingleAsync(a => a.Number == "4000");
        var journal = new JournalEntry(new(2026, 10, 20), "Existing AR"); journal.AddPosting(old.Id, 10, 0); journal.AddPosting(revenue.Id, 0, 10); journal.Post(DateTimeOffset.UtcNow, "setup");
        Gl.Add(journal); await Gl.SaveChangesAsync();
        var interview = await Interview(); var plan = await Service().Preview(interview.SessionId);
        Assert.That(plan.Items.Single(i => i.QuestionId == "control-account").State, Is.EqualTo("blocked"));
        var retained = await Config.ConfigurationEntries.SingleAsync(c => c.Key == "Sales:Accounts:Receivables"); retained.IsActive = false; retained.IsDeleted = true; await Config.SaveChangesAsync();
        Assert.That((await Service().Preview(interview.SessionId)).Items.Any(i => i.QuestionId == "control-account" && i.State == "blocked"), Is.True, "Inactive/deleted control-account mappings must not erase accounting history.");
        await Set("Purchasing:Accounts:Cash", "1110");
        Assert.That((await Service().Preview(interview.SessionId)).Items.Any(i => i.QuestionId == "shared-cash" && i.State == "blocked"), Is.True);
    }

    [Test]
    public async Task Concurrent_answer_edits_and_apply_never_commit_a_stale_decision_or_partial_settings()
    {
        var interview = await Interview(); var plan = await Service().Preview(interview.SessionId);
        async Task<bool> Edit()
        {
            try { await Service().SaveAnswers(interview.SessionId, new(Guid.NewGuid(), interview.Version, [DesignDocumentTests.Answer("manual-shipping", true)])); return true; }
            catch (DbUpdateConcurrencyException) { return false; }
        }
        async Task<bool> Apply()
        {
            try { await Service().Apply(interview.SessionId, ApplyRequest(plan)); return true; }
            catch (Exception ex) when (ex is DbUpdateConcurrencyException or OperationBlockedException) { return false; }
        }
        var results = await Task.WhenAll(Edit(), Apply());
        Assert.That(results.Count(r => r), Is.EqualTo(1));
        Assert.That(await Config.ConfigurationEntries.CountAsync(), Is.EqualTo(results[1] ? 6 : 0));
        Assert.That((await Service().Detail(interview.SessionId)).Session.Answers().Single(a => a.QuestionId == "manual-shipping").Value.GetBoolean(), Is.EqualTo(results[0]));
    }

    [Test]
    public async Task SQL_and_EF_guards_retain_definition_and_operation_history()
    {
        var interview = await Interview();
        await using var connection = await source.OpenConnectionAsync();
        foreach (var sql in new[] { "DELETE FROM functional_design.operations", "TRUNCATE functional_design.operations", "DELETE FROM functional_design.sessions", "UPDATE functional_design.sessions SET environment_name = 'silent'" })
        { await using var command = new NpgsqlCommand(sql, connection); Assert.ThrowsAsync<PostgresException>(async () => await command.ExecuteNonQueryAsync()); }
        var session = await Db.Sessions.SingleAsync(s => s.Id == interview.SessionId); session.Version = Guid.NewGuid();
        Assert.ThrowsAsync<InvalidOperationException>(async () => await Db.SaveChangesAsync());
    }
}
