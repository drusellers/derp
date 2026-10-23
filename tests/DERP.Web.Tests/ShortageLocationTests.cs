using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Shortage_dropdowns_load_initially_and_preserve_selections_on_errors()
    {
        var code = "SHORT-L-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        await Master("locations", code, "Shortage test location");
        var item = "SHORT-I-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        await Master("items", item, "Shortage test item");
        var paths = new[]
        {
            "/planning/shortages",
            $"/planning/shortages?ItemNumber=MISSING-{Guid.NewGuid():N}&LocationCode={code}&PlanningDate=2026-01-15",
            $"/planning/shortages?ItemNumber={item}&LocationCode={code}&PlanningDate=invalid",
            $"/planning/shortages?ItemNumber={item}&LocationCode={code}&PlanningDate=2026-01-15",
        };
        foreach (var path in paths)
        {
            var html = await Get(path);
            var select = Regex.Match(html, """<select\b[^>]*name="LocationCode"[^>]*>.*?</select>""", RegexOptions.Singleline).Value;
            Assert.That(select, Does.Contain("Select a location").And.Contain($"value=\"{code}\"").And.Contain("Shortage test location"));
            var itemSelect = Regex.Match(html, """<select\b[^>]*name="ItemNumber"[^>]*>.*?</select>""", RegexOptions.Singleline).Value;
            Assert.That(itemSelect, Does.Contain("Select an item").And.Contain($"value=\"{item}\"").And.Contain("Shortage test item"));
            if (path.Contains($"ItemNumber={item}"))
            {
                var selectedItem = Regex.Match(itemSelect, """<option\b[^>]*selected[^>]*>.*?</option>""", RegexOptions.Singleline).Value;
                Assert.That(selectedItem, Does.Contain(item));
            }
            if (path.Contains('?'))
            {
                var selected = Regex.Match(select, """<option\b[^>]*selected[^>]*>.*?</option>""", RegexOptions.Singleline).Value;
                Assert.That(selected, Does.Contain(code));
            }
        }
    }
}
