using System.CommandLine;
using DERP.PaymentTerms;

namespace DERP.CLI;
public sealed partial class CliApp
{
    private Command PaymentTerms()
    {
        var group = new Command("terms", "Shared payment-term definitions. PREPAY is the built-in default.");
        var list = new Command("list", "List shared payment terms.");
        BindHost(list, false, async (connectionString, actorId, p, ct) =>
        {
            await using var source = Npgsql.NpgsqlDataSource.Create(connectionString);
            return new(await new PaymentTermOperations(source, TimeProvider.System, new CliActor(actorId),
                new TrustedLocalWorkflowAuthorizer()).List(ct));
        });
        group.Subcommands.Add(list);
        var code = Required("--code", "Unique term code.");
        var description = Required("--description", "Business-readable description.");
        var kind = new Option<PaymentTermKind>("--kind") { Required = true };
        var days = new Option<int>("--days");
        var id = new Option<Guid?>("--id") { Description = "Stable definition UUID for retry-safe setup; omitted generates a new UUID." };
        var create = new Command("create", "Define immutable payment-term rules; use a new code to change a rule.") { code, description, kind, days, id };
        BindHost(create, true, async (connectionString, actorId, p, ct) =>
        {
            await using var source = Npgsql.NpgsqlDataSource.Create(connectionString);
            var terms = new PaymentTermOperations(source, TimeProvider.System, new CliActor(actorId), new TrustedLocalWorkflowAuthorizer());
            return new(await terms.Create(new(p.GetValue(id) ?? Guid.NewGuid(), p.GetValue(code)!, p.GetValue(description)!, p.GetValue(kind), p.GetValue(days)), ct));
        });
        group.Subcommands.Add(create);
        return group;
    }

    private void SalesCreditCommands(Command group, Command orders, SalesCliOptions options)
    {
        var party = new Argument<string>("customer");
        var term = Required("--term", "Default term code, e.g. PREPAY.");
        var limit = new Option<decimal>("--credit-limit") { Required = true };
        var version = new Option<Guid?>("--version") { Description = "Current settings UUID version; omit only for first setup." };
        var set = new Command("set-financial-settings", "Set customer AR defaults and credit limit.") { party, term, limit, version };
        BindSales(set, options, true, async (s, p, ct) => new(await s.Workflow.SetCustomerFinancialSettings(
            await s.Customer(p.GetValue(party)!, ct), p.GetValue(term)!, p.GetValue(limit), p.GetValue(version), ct)));
        group.Subcommands.Add(set);
        var customer = new Argument<string>("customer");
        var show = new Command("financial-settings", "Inspect customer AR defaults; missing settings mean PREPAY / zero credit.") { customer };
        BindSales(show, options, false, async (s, p, ct) => new(new { Settings = await s.Workflow.GetCustomerFinancialSettings(await s.Customer(p.GetValue(customer)!, ct), ct), FallbackTerm = "PREPAY", FallbackLimit = 0 }));
        group.Subcommands.Add(show);
        var id = new Argument<Guid>("order-id");
        var check = new Command("credit", "Inspect current exposure, funding and headroom.") { id };
        BindSales(check, options, false, async (s, p, ct) => new(await s.Workflow.CheckOrderCredit(p.GetValue(id), ct)));
        orders.Subcommands.Add(check);
        var order = new Argument<Guid>("order-id");
        var receipt = new Option<Guid>("--receipt") { Required = true };
        var method = Required("--method", "Payment method label only, e.g. CreditCard. Never supply card details.");
        var command = CallerId("--command-id");
        var assign = new Command("assign-payment", "Assign an entire posted on-account receipt to one order.") { order, receipt, method, command };
        BindSales(assign, options, true, async (s, p, ct) => new(await s.Workflow.AssignOrderPayment(
            Nonempty(p.GetValue(command)), p.GetValue(order), p.GetValue(receipt), p.GetValue(method)!, ct)));
        orders.Subcommands.Add(assign);
    }

    private void PurchasingCreditCommands(Command group, Command orders, PurchasingCliOptions options)
    {
        var party = new Argument<string>("vendor");
        var term = Required("--term", "Default term code, e.g. PREPAY.");
        var limit = new Option<decimal>("--credit-limit") { Required = true };
        var version = new Option<Guid?>("--version") { Description = "Current settings UUID version; omit only for first setup." };
        var set = new Command("set-financial-settings", "Set vendor AP defaults and supplier-provided credit limit.") { party, term, limit, version };
        BindPurchasing(set, options, true, async (s, p, ct) => new(await s.Workflow.SetVendorFinancialSettings(
            await s.Vendor(p.GetValue(party)!, ct), p.GetValue(term)!, p.GetValue(limit), p.GetValue(version), ct)));
        group.Subcommands.Add(set);
        var vendor = new Argument<string>("vendor");
        var show = new Command("financial-settings", "Inspect vendor AP defaults; missing settings mean PREPAY / zero credit.") { vendor };
        BindPurchasing(show, options, false, async (s, p, ct) => new(new { Settings = await s.Workflow.GetVendorFinancialSettings(await s.Vendor(p.GetValue(vendor)!, ct), ct), FallbackTerm = "PREPAY", FallbackLimit = 0 }));
        group.Subcommands.Add(show);
        var id = new Argument<Guid>("order-id");
        var check = new Command("credit", "Inspect current supplier exposure, funding and headroom.") { id };
        BindPurchasing(check, options, false, async (s, p, ct) => new(await s.Workflow.CheckOrderCredit(p.GetValue(id), ct)));
        orders.Subcommands.Add(check);
        var order = new Argument<Guid>("order-id");
        var payment = new Option<Guid>("--payment") { Required = true };
        var method = Required("--method", "Payment method label only, e.g. CreditCard. Never supply card details.");
        var command = CallerId("--command-id");
        var assign = new Command("assign-payment", "Assign an entire posted on-account payment to one PO.") { order, payment, method, command };
        BindPurchasing(assign, options, true, async (s, p, ct) => new(await s.Workflow.AssignOrderPayment(
            Nonempty(p.GetValue(command)), p.GetValue(order), p.GetValue(payment), p.GetValue(method)!, ct)));
        orders.Subcommands.Add(assign);
    }
}
