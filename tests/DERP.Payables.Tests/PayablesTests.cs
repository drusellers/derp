using DERP.Abstractions;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Payables.Tests;

public sealed class PayablesTests
{
    private static Invoice Draft() => new(Guid.NewGuid(),Guid.NewGuid(),"Vendor",Guid.NewGuid(),new(2026,10,20),new(2026,11,20)," V-001 ");
    [Test]
    public void Receipt_match_retains_cost_and_allocated_value_not_a_recomputed_extension()
    {
        var invoice = Draft();
        var receiptLineId = Guid.NewGuid();
        invoice.AddLine(receiptLineId,Guid.NewGuid(),Guid.NewGuid(),"Item",1,0.3333m,0.34m);
        Assert.That(invoice.Total,Is.EqualTo(0.34m));
        Assert.That(invoice.VendorInvoiceNumber,Is.EqualTo("V-001"));
        Assert.That(invoice.Lines.Single().PurchaseReceiptLineId,Is.EqualTo(receiptLineId));
        Assert.Throws<InvalidOperationException>(() => invoice.AddLine(receiptLineId,Guid.NewGuid(),Guid.NewGuid(),"Item",1,1,1));
        invoice.Post(Guid.NewGuid(),new(2026,10,20),DateTimeOffset.UtcNow,"test");
        Assert.Throws<InvalidOperationException>(() => invoice.AddLine(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),"Item",1,1,1));
        Assert.Throws<InvalidOperationException>(() => invoice.Cancel(DateTimeOffset.UtcNow,"test","No"));
    }
    [Test]
    public void Cancellation_retains_content_and_money_rejects_silent_rounding()
    {
        var invoice = Draft();
        invoice.AddLine(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),"Item",1,5,5);
        invoice.Cancel(DateTimeOffset.UtcNow,"test","Duplicate");
        Assert.That(invoice.Lines,Has.Count.EqualTo(1));
        Assert.That(invoice.Status,Is.EqualTo(DocumentStatus.Cancelled));
        Assert.Throws<InvalidOperationException>(() => invoice.Post(Guid.NewGuid(),new(2026,10,20),DateTimeOffset.UtcNow,"test"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Payment(Guid.NewGuid(),Guid.NewGuid(),new(2026,10,20),0.001m,"Bank"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PaymentApplication(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),0,new(2026,10,20)));
    }
    [Test]
    public void Registration_uses_shared_concurrency_and_schema_and_blocks_direct_crud()
    {
        var collection = new ServiceCollection();
        collection.AddDerpPayables(o => o.ConnectionString = "Host=localhost;Database=unused;Username=derp;Password=derp");
        using var services = collection.BuildServiceProvider(); using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PayablesDbContext>();
        foreach (var type in new[] { typeof(Invoice),typeof(InvoiceLine),typeof(Payment),typeof(PaymentApplication),typeof(PayablesOperation) })
        {
            var entity = db.Model.FindEntityType(type)!;
            Assert.That(entity.GetSchema(),Is.EqualTo("payables"));
            Assert.That(entity.FindProperty(nameof(Entity<Guid>.Version))!.IsConcurrencyToken,Is.True);
        }
        db.Add(Draft()); Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }
    [Test]
    public void Retained_history_can_be_rendered_without_re_evaluation()
    {
        var evaluation = new DecisionEvaluation("posted",[new("state",DecisionState.Passed,"Draft?")])
            { GraphId = "PostVendorInvoice", DefinitionVersion = 7 };
        var operation = new PayablesOperation(Guid.NewGuid(),Guid.NewGuid(),"PostVendorInvoice","{}","actor",DateTimeOffset.UtcNow,evaluation,"{}");
        Assert.That(operation.Evaluation().Outcome,Is.EqualTo("posted"));
        Assert.That(operation.Evaluation().Steps.Single().State,Is.EqualTo(DecisionState.Passed));
        Assert.That(operation.DefinitionVersion,Is.EqualTo(7));
        Assert.That(operation.Evaluation().DefinitionVersion, Is.EqualTo(7));
    }
}
