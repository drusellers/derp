using System.Text.Json;
using DERP.Abstractions;
using DERP.UserInterfaceManagement;

namespace DERP.UserInterfaceManagement.Tests;

public sealed class ScreenAddressTests
{
    public interface ICustomer;
    private sealed class Context : ICustomer;
    private sealed record Arguments(Guid CustomerId);
    private sealed class Inventory : IScreenInventoryProvider
    {
        public IReadOnlyList<RegisteredScreen> Read() => [new("mvc:Customer.Detail", "Customer", "MVC", "Master", "customer.detail", false, ["/customers/{id}"], null)];
    }
    private sealed class Adapter : IScreenContextAdapter
    {
        public int Reads;
        public string Key => "customer";
        public Task<ResolvedScreenContext> ResolveAsync(JsonElement args, CancellationToken ct)
        { Reads++; return Task.FromResult(new ResolvedScreenContext(new Context(), args.GetProperty("customerId").GetGuid())); }
    }
    private sealed class Routes : IScreenRouteAdapter
    {
        public string Generate(NavigationTarget target, IReadOnlyDictionary<string, object?> values) => "/base/customers/" + values["id"];
    }
    private sealed class Authorizer(bool allow = true) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(operation == "ReadScreenLayouts" || allow);
    }
    private static (ScreenAddressResolver Resolver, Adapter Adapter) Create(bool allow = true)
    {
        var screens = new ScreenRegistry(new Inventory(), [new("customer.detail", "mvc:Customer.Detail", "Customer", "DERP.Customers", "Review customer.", new NamedRouteTarget("customer.detail"), "customer", [new("customerId", "id")], "ReadCustomer")]);
        var widgets = new WidgetRegistry([], [], [new ScreenDefinition("customer.detail", ["main"])]);
        var contexts = new ScreenContextRegistry([new("customer", typeof(Arguments), [new("customer", typeof(ICustomer))])]);
        var adapter = new Adapter();
        return (new(screens, contexts, new ScreenTabRegistry([], widgets), [adapter], new Routes(), new Authorizer(allow), new CodeUiFeatures([])), adapter);
    }
    [Test]
    public async Task Typed_context_binds_to_canonical_route_and_returns_only_capability_ids()
    {
        var (resolver, adapter) = Create(); var id = Guid.NewGuid();
        var result = await resolver.ResolveAsync(new("customer.detail", UiJson.Object(new { customerId = id })), default);
        Assert.That(result.Url, Is.EqualTo("/base/customers/" + id));
        Assert.That(result.Capabilities, Is.EqualTo(new[] { "customer" }));
        Assert.That(adapter.Reads, Is.EqualTo(1));
    }
    [TestCase("{}")]
    [TestCase("{\"customerId\":\"bad\"}")]
    [TestCase("{\"customerId\":null}")]
    [TestCase("{\"customerId\":\"00000000-0000-0000-0000-000000000000\"}")]
    [TestCase("{\"extra\":1}")]
    [TestCase("{\"customerId\":1,\"customerId\":2}")]
    public void Invalid_arguments_never_invoke_adapter(string json)
    {
        var (resolver, adapter) = Create();
        Assert.ThrowsAsync<ArgumentException>(() => resolver.ResolveAsync(new("customer.detail", JsonDocument.Parse(json).RootElement), default));
        Assert.That(adapter.Reads, Is.Zero);
    }
    [Test]
    public void Resource_permission_is_not_granted_by_inspection_permission()
    {
        var (resolver, _) = Create(false);
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => resolver.ResolveAsync(new("customer.detail", UiJson.Object(new { customerId = Guid.NewGuid() })), default));
    }
}
