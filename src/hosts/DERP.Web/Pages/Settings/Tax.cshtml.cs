using DERP.OrderToCash;
using DERP.Tax;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TaxModel(TaxSettingsOperations settings, IWebHostEnvironment environment, IConfiguration configuration) : WritePageModel
{
    public string Scope => environment.EnvironmentName;
    public TaxSettingsSnapshot? Current { get; private set; }
    public TaxResult? Preview { get; private set; }
    public string? ActiveSection { get; private set; }
    public string? RatesWarning { get; private set; }
    public string? ExemptionsWarning { get; private set; }
    [BindProperty] public RatesInput Input { get; set; } = new();
    [BindProperty] public ExemptionsInput Exemptions { get; set; } = new();
    [TempData] public string? SavedMessage { get; set; }
    public class ExampleInput
    {
        public string ExpectedVersion { get; set; } = "";
        public Guid PreviewCustomerId { get; set; }
        public decimal Subtotal { get; set; } = 100;
        public decimal Shipping { get; set; } = 10;
        public string CountryCode { get; set; } = "US";
        public string Region { get; set; } = "TX";
    }
    public sealed class RatesInput : ExampleInput
    {
        public List<RateInput> Rates { get; set; } = [];
        public bool ShippingTaxable { get; set; }
    }
    public sealed class ExemptionsInput : ExampleInput
    {
        public List<ExemptionInput> Rows { get; set; } = [];
    }
    public sealed class RateInput
    {
        public string? Jurisdiction { get; set; }
        public string? TaxType { get; set; }
        public string? CountryCode { get; set; }
        public string? Region { get; set; }
        public decimal? Percent { get; set; }
        public bool Remove { get; set; }
    }
    public sealed class ExemptionInput
    {
        public Guid? CustomerId { get; set; }
        public string? Reason { get; set; }
        public bool Remove { get; set; }
    }
    public string Runtime(string key) => configuration[key] ?? (key == StubTaxOptions.ShippingKey ? "true" : "[]");
    private StubTaxRate[] BuildRates()
    {
        var rates = Input.Rates.Where(r => !r.Remove && (r.Jurisdiction is not null || r.TaxType is not null || r.Percent is not null || r.CountryCode is not null || r.Region is not null))
            .Select(r => new StubTaxRate(r.Jurisdiction?.Trim() ?? "", r.TaxType?.Trim() ?? "", (r.Percent ?? throw new ArgumentException("Enter a percentage for every rate row.")) / 100,
                string.IsNullOrWhiteSpace(r.CountryCode) ? null : r.CountryCode.Trim().ToUpperInvariant(),
                string.IsNullOrWhiteSpace(r.Region) ? null : r.Region.Trim().ToUpperInvariant())).ToArray();
        StubTaxOptions.ValidateRates(rates);
        return rates;
    }
    private StubTaxExemption[] BuildExemptions()
    {
        var exemptions = Exemptions.Rows.Where(e => !e.Remove && (e.CustomerId is not null || e.Reason is not null))
            .Select(e => new StubTaxExemption(e.CustomerId ?? Guid.Empty, e.Reason?.Trim() ?? "")).ToArray();
        StubTaxOptions.ValidateExemptions(exemptions);
        if (exemptions.Any(e => !Current!.Customers.Any(c => c.Id == e.CustomerId)))
            throw new ArgumentException("Every exempt customer must exist.");
        return exemptions;
    }
    private void LoadRates()
    {
        Input = new() { ExpectedVersion = Current!.RatesVersion };
        try
        {
            var rates = StubTaxOptions.Parse<StubTaxRate>(Current.Values[StubTaxOptions.RatesKey].Value);
            StubTaxOptions.ValidateRates(rates);
            Input.Rates = rates.Select(r => new RateInput { Jurisdiction = r.Jurisdiction, TaxType = r.TaxType, Percent = r.Rate * 100,
                CountryCode = r.CountryCode, Region = r.Region }).ToList();
            Input.ShippingTaxable = bool.Parse(Current.Values[StubTaxOptions.ShippingKey].Value);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        { RatesWarning = "Saved rate settings are invalid. Review the saved values below and replace them explicitly."; }
        Input.Rates.Add(new());
    }
    private void LoadExemptions()
    {
        Exemptions = new() { ExpectedVersion = Current!.ExemptionsVersion };
        try
        {
            var exemptions = StubTaxOptions.Parse<StubTaxExemption>(Current.Values[StubTaxOptions.ExemptionsKey].Value);
            StubTaxOptions.ValidateExemptions(exemptions);
            Exemptions.Rows = exemptions.Select(e => new ExemptionInput { CustomerId = e.CustomerId, Reason = e.Reason }).ToList();
        }
        catch (ArgumentException)
        { ExemptionsWarning = "Saved exemptions are invalid. Review the saved values below and replace them explicitly."; }
        Exemptions.Rows.Add(new());
    }
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            Current = await settings.Read(Scope, ct);
            LoadRates();
            LoadExemptions();
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public Task<IActionResult> OnPostAsync(CancellationToken ct) => Handle(false, false, ct);
    public Task<IActionResult> OnPostExemptionsAsync(CancellationToken ct) => Handle(true, false, ct);
    public Task<IActionResult> OnPostPreviewAsync(CancellationToken ct) => Handle(false, true, ct);
    public Task<IActionResult> OnPostPreviewExemptionsAsync(CancellationToken ct) => Handle(true, true, ct);
    private async Task<IActionResult> Handle(bool exemptions, bool preview, CancellationToken ct)
    {
        ActiveSection = exemptions ? "exemptions" : "rates";
        // Only this form's binding/validation participates, even if unrelated fields are forged.
        var inactivePrefix = exemptions ? "Input" : "Exemptions";
        foreach (var key in ModelState.Keys.Where(k => k == inactivePrefix || k.StartsWith(inactivePrefix + ".", StringComparison.Ordinal)).ToArray())
            ModelState.Remove(key);
        if (!preview)
        {
            var prefix = exemptions ? "Exemptions" : "Input";
            foreach (var field in new[] { "PreviewCustomerId", "Subtotal", "Shipping", "CountryCode", "Region" }) ModelState.Remove(prefix + "." + field);
        }
        try
        {
            Current = await settings.Read(Scope, ct);
            if (ModelState.IsValid && await TryWriteAsync(async () =>
            {
                if (!preview)
                {
                    if (exemptions) await settings.SaveExemptions(Scope, new(Exemptions.ExpectedVersion, BuildExemptions()), ct);
                    else await settings.SaveRates(Scope, new(Input.ExpectedVersion, BuildRates(), Input.ShippingTaxable), ct);
                    return;
                }
                var rates = exemptions ? StubTaxOptions.Parse<StubTaxRate>(Current.Values[StubTaxOptions.RatesKey].Value) : BuildRates();
                var shippingTaxable = Input.ShippingTaxable;
                if (exemptions && !bool.TryParse(Current.Values[StubTaxOptions.ShippingKey].Value, out shippingTaxable))
                    throw new ArgumentException("Saved shipping taxability is invalid. Correct it in Rate components before previewing.");
                var customerExemptions = exemptions ? BuildExemptions() : StubTaxOptions.Parse<StubTaxExemption>(Current.Values[StubTaxOptions.ExemptionsKey].Value);
                ExampleInput example = exemptions ? Exemptions : Input;
                if (example.Subtotal < 0 || example.Shipping < 0 || example.Subtotal > 1_000_000 || example.Shipping > 1_000_000
                    || decimal.Round(example.Subtotal, 2) != example.Subtotal || decimal.Round(example.Shipping, 2) != example.Shipping)
                    throw new ArgumentException("Preview amounts must be from zero to 1,000,000 with at most two decimals.");
                if (example.PreviewCustomerId != Guid.Empty && !Current.Customers.Any(c => c.Id == example.PreviewCustomerId))
                    throw new ArgumentException("Choose an existing customer for the preview.");
                try
                {
                    Preview = await new StubTaxProvider(rates, shippingTaxable, customerExemptions).Calculate(
                        new(Guid.NewGuid(), Guid.Empty, example.PreviewCustomerId, DateOnly.FromDateTime(DateTime.Today), "USD",
                            new("Preview", "", null, "", example.Region?.Trim() ?? "", "", example.CountryCode?.Trim() ?? ""), null,
                            [new("merchandise", 1, example.Subtotal, example.Subtotal), new("shipping", 1, example.Shipping, example.Shipping, true)]), ct);
                }
                catch (TaxProviderException ex) { throw new InvalidOperationException(ex.Message, ex); }
            }) && !preview)
            {
                SavedMessage = exemptions
                    ? "Customer exemptions saved. Rate components and shipping taxability were not changed."
                    : "Rate components and shipping taxability saved. Customer exemptions were not changed.";
                return RedirectToPage(null, null, null, ActiveSection);
            }
            if (exemptions) { LoadRates(); Exemptions.Rows.Add(new()); }
            else { LoadExemptions(); Input.Rates.Add(new()); }
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
