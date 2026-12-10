using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed class FormAutocompleteTests
{
    [TestCase("MasterData/Customers/Edit.cshtml")]
    [TestCase("Shared/_CustomerAddressEditor.cshtml")]
    public void Customer_maintenance_forms_and_fields_explicitly_discourage_1password(string page)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "derp.slnx"))) root = root.Parent;
        Assert.That(root, Is.Not.Null);
        var source = File.ReadAllText(Path.Combine(root!.FullName, "src", "hosts", "DERP.Host", "Pages", page));
        var fields = Regex.Matches(source, """<(?:form|input|select)\b(?:"[^"]*"|'[^']*'|[^'">])*>""")
            .Select(m => m.Value)
            .Where(tag => !tag.Contains("type=\"hidden\"", StringComparison.Ordinal)
                && !tag.Contains("Input.IsActive", StringComparison.Ordinal)).ToArray();
        Assert.That(fields, Is.Not.Empty);
        foreach (var field in fields)
            Assert.That(field, Does.Contain("data-1p-ignore=\"true\""), page + ": " + field);
    }

    [Test]
    public void All_business_forms_explicitly_disable_saved_profile_autofill()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "derp.slnx"))) root = root.Parent;
        Assert.That(root, Is.Not.Null);
        var pages = Path.Combine(root!.FullName, "src", "hosts", "DERP.Host", "Pages");
        var count = 0;
        foreach (var area in new[] { "MasterData", "Finance", "OrderToCash", "ProcureToPay", "Planning", "FunctionalDesign" })
        foreach (var file in Directory.EnumerateFiles(Path.Combine(pages, area), "*.cshtml", SearchOption.AllDirectories))
        {
            var source = File.ReadAllText(file);
            foreach (Match form in Regex.Matches(source, @"<form\b[^>]*>"))
            {
                count++;
                Assert.That(form.Value, Does.Contain("autocomplete=\"off\""), file);
            }
            foreach (Match field in Regex.Matches(source, """<(?:input|textarea|select)\b(?:"[^"]*"|'[^']*'|[^'">])*>"""))
                if (!field.Value.Contains("type=\"hidden\"", StringComparison.Ordinal)
                    && !field.Value.Contains("Input.IsActive", StringComparison.Ordinal))
                    Assert.That(field.Value, Does.Contain("autocomplete=\"off\""), file + ": " + field.Value);
            // Hidden IDs/version/antiforgery inputs must not receive invalid on/off autocomplete tokens.
            foreach (Match input in Regex.Matches(source, @"<input\b[^>]*>"))
                if (input.Value.Contains("type=\"hidden\"", StringComparison.Ordinal))
                    Assert.That(input.Value, Does.Not.Contain("autocomplete="), file);
        }
        Assert.That(count, Is.GreaterThan(0), "The check must discover actual business forms.");
    }
}
