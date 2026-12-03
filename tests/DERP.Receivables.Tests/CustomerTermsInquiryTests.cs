using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace DERP.Receivables.Tests;

public sealed class CustomerTermsInquiryTests
{
    private sealed class Denied : IOperationAuthorizer
    {
        public Guid? RequestedCustomer;
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default)
        {
            Assert.That(operation, Is.EqualTo("ReadCustomerFinancialSettings"));
            RequestedCustomer = resourceId;
            return Task.FromResult(false);
        }
    }

    [Test]
    public void Owner_inquiry_authorizes_customer_resource_before_any_database_work()
    {
        using var db = new ReceivablesDbContext(new DbContextOptionsBuilder<ReceivablesDbContext>().Options);
        var denied = new Denied();
        var id = Guid.NewGuid();
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new CustomerTermsInquiry(db, denied).Get(id));
        Assert.That(denied.RequestedCustomer, Is.EqualTo(id));
    }

    [Test]
    public void Empty_identity_and_cancellation_are_rejected_without_querying()
    {
        using var db = new ReceivablesDbContext(new DbContextOptionsBuilder<ReceivablesDbContext>().Options);
        var denied = new Denied();
        var inquiry = new CustomerTermsInquiry(db, denied);
        Assert.ThrowsAsync<ArgumentException>(() => inquiry.Get(Guid.Empty));
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.ThrowsAsync<OperationCanceledException>(() => inquiry.Get(Guid.NewGuid(), cancel.Token));
        Assert.That(denied.RequestedCustomer, Is.Null);
    }
}
