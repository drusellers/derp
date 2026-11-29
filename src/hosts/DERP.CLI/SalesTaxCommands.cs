using System.CommandLine;
using DERP.Customers;
using Microsoft.EntityFrameworkCore;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private async Task<SaveCustomerAddress> AddressInput(string path, CancellationToken ct)
    {
        var json = path == "-" ? await input.ReadToEndAsync(ct) : await File.ReadAllTextAsync(path, ct);
        return System.Text.Json.JsonSerializer.Deserialize<SaveCustomerAddress>(json, CliOutput.JsonOptions)
            ?? throw new ArgumentException("An address request is required.");
    }
    private void AddSalesTaxCommands(Command sales, Command orders, SalesCliOptions options)
    {
        AddFreightSettingsCommands(sales);
        var taxSettings = new Command("tax-settings", "Read/save simulated tax rates; does not change customer exemptions.");
        foreach (var verb in new[] { "show", "save-rates" })
        {
            var environment = new Option<string?>("--environment") { Description = "Exact scope; omitted means global." };
            var file = Required("--file", "SaveTaxRates JSON with expectedVersion, rates and shippingTaxable; '-' for stdin.");
            var command = new Command(verb) { environment };
            if (verb == "save-rates") command.Options.Add(file);
            BindHost(command, verb == "save-rates", async (connection, actor, p, ct) =>
            {
                await using var source = Npgsql.NpgsqlDataSource.Create(connection);
                var settings = new DERP.OrderToCash.TaxSettingsOperations(source, TimeProvider.System,
                    new CliActor(actor), new TrustedLocalWorkflowAuthorizer());
                var scope = ConfigurationScope(p.GetValue(environment));
                if (verb == "show") return new(await settings.Read(scope, ct));
                var path = p.GetValue(file)!;
                var json = path == "-" ? await input.ReadToEndAsync(ct) : await File.ReadAllTextAsync(path, ct);
                var request = System.Text.Json.JsonSerializer.Deserialize<DERP.OrderToCash.SaveTaxRates>(json, CliOutput.JsonOptions)
                    ?? throw new ArgumentException("A tax rate request is required.");
                if (request.Rates is null) throw new ArgumentException("Supply a rates array.");
                await settings.SaveRates(scope, request, ct);
                return new(new { saved = true, environment = scope });
            });
            taxSettings.Subcommands.Add(command);
        }
        sales.Subcommands.Add(taxSettings);
        var addresses = new Command("address", "Customer-owned bill-to and ship-to setup; deactivate rather than delete.");
        foreach (var verb in new[] { "list", "set-ship-to", "set-bill-to" })
        {
            var customer = Required("--customer", "Customer number.");
            var file = Required("--file", "SaveCustomerAddress JSON: id, code, address, isActive, optional version. '-' for stdin.");
            var command = new Command(verb) { customer };
            if (verb != "list") command.Options.Add(file);
            BindSales(command, options, verb != "list", async (s, p, ct) =>
            {
                var customerId = await s.Customer(p.GetValue(customer)!, ct);
                return verb == "list" ? new(await s.Addresses.List(customerId, ct))
                    : new(await s.Addresses.Save(customerId, verb == "set-ship-to", await AddressInput(p.GetValue(file)!, ct), ct));
            });
            addresses.Subcommands.Add(command);
        }
        sales.Subcommands.Add(addresses);
        foreach (var verb in new[] { "delivery", "calculate-tax", "tax", "quote-freight", "freight" })
        {
            var id = new Argument<Guid>("order-id");
            var commandId = CallerId("--command-id");
            var ship = Required("--ship-to", "Ship-to code belonging to the order customer.");
            var bill = new Option<string?>("--bill-to");
            var freight = new Option<decimal>("--shipping") { Required = true };
            var origin = new Option<string?>("--origin") { Description = "Warehouse code; omitted uses freight setup." };
            var service = new Option<string?>("--service");
            var shipVia = new Option<string?>("--ship-via") { Description = "Ship Via ID; automatically routes to the cheapest eligible demo offering. Cannot combine with --service or --carrier." };
            var carrier = new Option<string?>("--carrier") { Description = "Optional carrier ID; must own the selected service level." };
            var shipDate = new Option<DateOnly?>("--ship-date");
            var readOnly = verb is "tax" or "freight";
            var command = new Command(verb) { id };
            if (!readOnly) command.Options.Add(commandId);
            if (verb == "quote-freight")
            {
                command.Options.Add(ship); command.Options.Add(bill);
                command.Options.Add(shipVia); command.Options.Add(origin); command.Options.Add(service); command.Options.Add(carrier); command.Options.Add(shipDate);
            }
            if (verb == "delivery") { command.Options.Add(ship); command.Options.Add(bill); command.Options.Add(freight); }
            BindSales(command, options, !readOnly, async (s, p, ct) =>
            {
                var orderId = Nonempty(p.GetValue(id));
                if (verb == "tax") return new(await s.Workflow.TaxHistory(orderId, ct));
                if (verb == "freight") return new(await s.Workflow.FreightHistory(orderId, ct));
                if (verb == "calculate-tax") return new(await s.Workflow.CalculateOrderTax(Nonempty(p.GetValue(commandId)), orderId, ct));
                var order = await s.Order(orderId, ct);
                var code = Customer.NormalizeNumber(p.GetValue(ship)!);
                var shipId = await s.Customers.ShipTos.Where(a => a.CustomerId == order.CustomerId && a.Code == code).Select(a => (Guid?)a.Id).SingleOrDefaultAsync(ct)
                    ?? throw new KeyNotFoundException("Ship-to code was not found.");
                Guid? billId = null;
                if (p.GetValue(bill) is { } billCode)
                {
                    var key = Customer.NormalizeNumber(billCode);
                    billId = await s.Customers.BillTos.Where(a => a.CustomerId == order.CustomerId && a.Code == key).Select(a => (Guid?)a.Id).SingleOrDefaultAsync(ct)
                        ?? throw new KeyNotFoundException("Bill-to code was not found.");
                }
                if (verb == "quote-freight")
                {
                    var prior = (await s.Workflow.FreightHistory(orderId, ct)).Calculations.SingleOrDefault(f => f.Id == p.GetValue(commandId));
                    var originId = p.GetValue(origin) is { } codeValue ? await s.WarehouseFacility(codeValue, ct)
                        : prior?.OriginWarehouseId ?? (Guid.TryParse(await s.Setting(DERP.OrderToCash.FreightOptions.OriginKey, options, p, ct), out var configured)
                            ? configured : throw new ArgumentException("Configure a default origin or supply --origin."));
                    var shipViaId = p.GetValue(shipVia);
                    if (shipViaId is not null && (p.GetValue(service) is not null || p.GetValue(carrier) is not null))
                        throw new ArgumentException("Choose --ship-via or --service/--carrier, not both.");
                    var serviceId = p.GetValue(service) ?? prior?.ServiceId ?? await s.Setting(DERP.OrderToCash.FreightOptions.ServiceKey, options, p, ct)
                        ?? DERP.OrderToCash.SimulatedFreightProvider.DefaultService;
                    return new(await s.Workflow.QuoteOrderFreight(Nonempty(p.GetValue(commandId)), orderId, originId, shipId, billId,
                        shipViaId is null ? serviceId : "", p.GetValue(shipDate) ?? prior?.PlannedShipDate ?? DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime), ct, p.GetValue(carrier), shipViaId));
                }
                return new(await s.Workflow.SetOrderDelivery(Nonempty(p.GetValue(commandId)), orderId, shipId, billId, p.GetValue(freight), ct));
            });
            orders.Subcommands.Add(command);
        }
    }
}
