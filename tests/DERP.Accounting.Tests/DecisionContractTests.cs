using DERP.Abstractions;
using DERP.Payables;
using DERP.Purchasing;
using DERP.Sales;
using System.Text.Json;

using DERP.OrderToCash;
using DERP.ProcureToPay;

namespace DERP.Accounting.Tests;

public sealed class DecisionContractTests
{
    [Test]
    public void Every_sales_and_purchasing_explanation_uses_the_common_inspection_envelope()
    {
        foreach (var boundary in new[] { typeof(SalesAccounting), typeof(PurchasingAccounting) })
        {
            foreach (var method in boundary.GetMethods().Where(m => m.Name.StartsWith("Explain", StringComparison.Ordinal)))
                Assert.That(method.ReturnType, Is.EqualTo(typeof(Task<OperationPreview>)), $"{boundary.Name}.{method.Name}");
            Assert.That(boundary.GetMethod("OrderActions")!.ReturnType, Is.EqualTo(typeof(Task<IReadOnlyList<OperationPreview>>)));
        }
    }

    [Test]
    public void Evidence_records_actual_evaluated_version_not_a_default_or_current_lookup()
    {
        var definition = new DecisionGraph("ExampleCommand", 37, "allowed",
            [new("allowed", "Allowed?", "recorded", "blocked")], [new("recorded", "Recorded"), new("blocked", "Blocked")]);
        var evaluation = definition.Evaluate(_ => true);
        var id = Guid.NewGuid();
        var resource = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var sales = new OrderOperation(id, resource, definition.Id, "{}", "actor", now, OrderStatus.Draft, OrderStatus.Draft,
            evaluation, Guid.NewGuid(), "{}");
        var purchase = new PurchaseOperation(id, resource, definition.Id, "{}", "actor", now, PurchaseOrderStatus.Draft,
            PurchaseOrderStatus.Draft, evaluation, Guid.NewGuid(), "{}");
        var payable = new PayablesOperation(id, resource, definition.Id, "{}", "actor", now, evaluation, "{}");
        Assert.That(sales.DefinitionVersion, Is.EqualTo(37));
        Assert.That(purchase.DefinitionVersion, Is.EqualTo(37));
        Assert.That(payable.DefinitionVersion, Is.EqualTo(37));
        Assert.That(payable.Evaluation().GraphId, Is.EqualTo(definition.Id));
        Assert.That(sales.Evaluation().DefinitionVersion, Is.EqualTo(37));
        Assert.Throws<ArgumentException>(() => new PayablesOperation(id, resource, "OtherCommand", "{}", "actor", now, evaluation, "{}"));
        var legacy = JsonSerializer.Deserialize<DecisionEvaluation>("""{"Outcome":"ready","Steps":[]}""")!;
        Assert.That(legacy.DefinitionVersion, Is.Null, "Legacy metadata comes from its retained row, never today's definition.");
        Assert.Throws<ArgumentException>(() => new PayablesOperation(id, resource, definition.Id, "{}", "actor", now, legacy, "{}"));
    }

    [Test]
    public void Sales_definition_lookup_does_not_silently_substitute_for_an_unknown_version()
    {
        Assert.That(SalesAccounting.OperationGraph("SubmitOrder", 1).Version, Is.EqualTo(1));
        Assert.Throws<ArgumentException>(() => SalesAccounting.OperationGraph("SubmitOrder", 37));
    }
}
