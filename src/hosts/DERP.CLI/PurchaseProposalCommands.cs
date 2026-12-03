using System.CommandLine;
using DERP.Abstractions;
using DERP.Planning;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private void AddPurchaseProposals(Command planning, PurchasingCliOptions options)
    {
        var group = new Command("proposals", "Refresh recommendations and explicitly convert buyer selections to draft POs.");
        AddDecisionDiscovery(group, new[] { "RefreshPurchaseProposals", "ConvertPurchaseProposals" }.Select(v =>
            new ProcessOperation(v, "Current demand / recommendation", "Recommendation / draft PO", "Explicit buyer intent; no automatic buying", PurchaseProposalOperations.Graph(v))).ToArray(),
            (verb, version) => PurchaseProposalOperations.Graph(verb, version ?? 1));
        foreach (var verb in new[] { "list", "preview", "refresh", "preview-refresh", "convert", "preview-convert" })
        {
            var item = Required("--item", "Exact item number.");
            var warehouse = Required("--warehouse", "Exact warehouse code.");
            var date = Required("--date", "Current planning date yyyy-MM-dd.");
            var commandId = CallerId("--command-id");
            var vendor = Required("--vendor", "Buyer-selected supplier number.");
            var orderDate = Required("--order-date", "Draft PO date yyyy-MM-dd.");
            var file = Required("--file", "JSON array of proposalId, version, quantity and explicit unitCost; '-' for stdin.");
            var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 100 };
            var offset = new Option<int>("--offset") { DefaultValueFactory = _ => 0 };
            var history = new Option<bool>("--include-superseded");
            var command = new Command(verb, "Use current facts; retain command UUID for retries.") { item, warehouse };
            if (verb == "list") { command.Options.Add(limit); command.Options.Add(offset); command.Options.Add(history); }
            else command.Options.Add(date);
            if (verb is "refresh" or "convert" or "preview-convert") command.Options.Add(commandId);
            if (verb is "convert" or "preview-convert") { command.Options.Add(vendor); command.Options.Add(orderDate); command.Options.Add(file); }
            BindPurchasing(command, options, verb is "refresh" or "convert", async (s, p, ct) =>
            {
                var itemId = await s.Item(p.GetValue(item)!, ct);
                var warehouseId = await s.WarehouseFacility(p.GetValue(warehouse)!, ct);
                if (verb == "list") return new(await s.Proposals.List(itemId, warehouseId, p.GetValue(history), p.GetValue(limit), p.GetValue(offset), ct));
                var planningDate = Date(p.GetValue(date)!);
                if (verb == "preview") return new(await s.Proposals.Preview(itemId, warehouseId, planningDate, ct));
                if (verb is "refresh" or "preview-refresh")
                {
                    var request = new ProposalRefresh(verb == "refresh" ? Nonempty(p.GetValue(commandId)) : Guid.Empty, itemId, warehouseId, planningDate);
                    return verb == "refresh" ? new(await s.Proposals.Refresh(request, ct)) : PreviewResult(await s.Proposals.ExplainRefresh(request, ct));
                }
                var conversion = new ProposalConversion(Nonempty(p.GetValue(commandId)), itemId, warehouseId, planningDate,
                    await s.Vendor(p.GetValue(vendor)!, ct), Date(p.GetValue(orderDate)!), await SelectionInput<ProposalSelection>(p.GetValue(file)!, ct));
                return verb == "convert" ? new(await s.Proposals.Convert(conversion, ct)) : PreviewResult(await s.Proposals.ExplainConversion(conversion, ct));
            });
            group.Subcommands.Add(command);
        }
        foreach (var preview in new[] { true, false })
        {
            var file = Required("--file", "JSON array of fixed ProposalRefresh child requests; '-' for stdin. Retain command UUIDs for retries.");
            var command = new Command(preview ? "preview-refresh-bulk" : "refresh-bulk", "Independent scope refresh; partial success is explicit.") { file };
            BindPurchasing(command, options, !preview, async (s, p, ct) =>
            {
                var requests = await SelectionInput<ProposalRefresh>(p.GetValue(file)!, ct);
                try
                {
                    var result = await new BulkProposalRefresh(s.Proposals).Run(requests, preview, ct);
                    return new(result, result.Rows.Any(r => r.Outcome != BulkRefreshOutcomes.Refreshed) ? 2 : 0);
                }
                catch (BulkRefreshInterruptedException ex) { return new(new { error = ex.Message, partial = ex.Partial }, 1); }
            });
            group.Subcommands.Add(command);
        }
        var id = new Argument<Guid>("proposal-id");
        var show = new Command("show", "Retained demand evidence, PO lineage and command history.") { id };
        BindPurchasing(show, options, false, async (s, p, ct) => new(await s.Proposals.Detail(Nonempty(p.GetValue(id)), ct)));
        group.Subcommands.Add(show);
        planning.Subcommands.Add(group);
    }
}
