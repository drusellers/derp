using System.Text.Json.Nodes;

namespace DERP.DataLoader.Tests;

public sealed class DataFixture : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "derp_loader_" + Guid.NewGuid().ToString("N"));
    public string Directory => Path.Combine(Root, "v23", "data");
    public static string Repo
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "derp.slnx"))) dir = dir.Parent;
            return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
        }
    }
    public DataFixture()
    {
        System.IO.Directory.CreateDirectory(Directory);
        foreach (var file in System.IO.Directory.GetFiles(Path.Combine(Repo, "test-data/test-companies/v23/data"), "*.json"))
            File.Copy(file, Path.Combine(Directory, Path.GetFileName(file)));
    }
    public void Change(string file, Action<JsonNode> change)
    {
        var path = Path.Combine(Directory, file);
        var node = JsonNode.Parse(File.ReadAllText(path))!;
        change(node); File.WriteAllText(path, node.ToJsonString());
    }
    public void Dispose() => System.IO.Directory.Delete(Root, true);
}

public sealed class DirectoryTests
{
    [Test]
    public async Task Reads_v23_and_preserves_optional_presence_without_fetching_schemas()
    {
        using var fixture = new DataFixture();
        fixture.Change("items.json", n => n["$schema"] = "https://invalid.example/never-fetch");
        fixture.Change("customers.json", n =>
        {
            n["items"]![0]!.AsObject().Remove("email");
            n["items"]![1]!["email"] = null;
        });
        var data = await new DataDirectoryReader().ReadAsync(fixture.Directory);
        Assert.That(data.Items.Length, Is.EqualTo(12));
        Assert.That(data.PostingAccounts.Length, Is.EqualTo(11));
        Assert.That(data.Customers[0].Email.IsPresent, Is.False);
        Assert.That(data.Customers[1].Email, Is.EqualTo(new OptionalText(true, null)));
    }

    [Test]
    public async Task Starter_chart_follows_common_US_ranges_without_inventing_new_account_types()
    {
        using var fixture = new DataFixture();
        var data = await new DataDirectoryReader().ReadAsync(fixture.Directory);
        Assert.That(data.Accounts.Length, Is.EqualTo(13));
        foreach (var account in data.Accounts)
        {
            var prefix = account.Number[0];
            var expectedType = prefix switch
            {
                '1' => DERP.GL.AccountType.Asset,
                '2' => DERP.GL.AccountType.Liability,
                '3' => DERP.GL.AccountType.Equity,
                '4' => DERP.GL.AccountType.Revenue,
                '5' or '6' => DERP.GL.AccountType.Expense,
                _ => throw new AssertionException($"Unexpected starter account {account.Number}")
            };
            Assert.That(account.Type, Is.EqualTo(expectedType), account.Number);
        }
        Assert.Multiple(() =>
        {
            Assert.That(data.Accounts.Single(a => a.Number == "5000").Name, Is.EqualTo("Cost of Goods Sold"));
            Assert.That(data.Accounts.Single(a => a.Number == "6000").Name, Is.EqualTo("Operating Expenses"));
            Assert.That(data.Accounts.All(a => a.IsActive), Is.True);
        });
    }

    [Test]
    public async Task Optional_posting_roles_can_be_omitted_for_legacy_datasets()
    {
        using var fixture = new DataFixture();
        fixture.Change("posting-accounts.json", n =>
        {
            n["orderToCash"]!.AsObject().Remove("shippingRevenue");
            n["orderToCash"]!.AsObject().Remove("taxPayable");
            n["procureToPay"]!.AsObject().Remove("freightExpense");
            n["procureToPay"]!.AsObject().Remove("purchaseTaxExpense");
        });
        var data = await new DataDirectoryReader().ReadAsync(fixture.Directory);
        Assert.That(data.PostingAccounts.Length, Is.EqualTo(7));
    }

    [TestCase("shippingRevenue", "4000")]
    [TestCase("shippingRevenue", "1000")]
    [TestCase("taxPayable", "4000")]
    [TestCase("taxPayable", "MISSING")]
    [TestCase("taxPayable", null)]
    public void Invalid_optional_posting_roles_are_rejected(string field, string? number)
    {
        using var fixture = new DataFixture();
        fixture.Change("posting-accounts.json", n => n["orderToCash"]![field] = number);
        Assert.ThrowsAsync<DataLoadException>(async () => await new DataDirectoryReader().ReadAsync(fixture.Directory));
    }

    [TestCase("freightExpense", "6200")]
    [TestCase("purchaseTaxExpense", "6100")]
    [TestCase("freightExpense", "1000")]
    [TestCase("purchaseTaxExpense", "4000")]
    [TestCase("freightExpense", "MISSING")]
    [TestCase("purchaseTaxExpense", null)]
    public void Invalid_optional_purchase_charge_roles_are_rejected(string field, string? number)
    {
        using var fixture = new DataFixture();
        fixture.Change("posting-accounts.json", n => n["procureToPay"]![field] = number);
        Assert.ThrowsAsync<DataLoadException>(async () => await new DataDirectoryReader().ReadAsync(fixture.Directory));
    }

    [TestCase("6100")]
    [TestCase("6200")]
    [TestCase("4000-10")]
    [TestCase("2000-10")]
    public void Optional_posting_roles_require_active_accounts(string number)
    {
        using var fixture = new DataFixture();
        fixture.Change("accounts.json", n => n["items"]!.AsArray().Single(a => a!["number"]!.GetValue<string>() == number)!["isActive"] = false);
        Assert.ThrowsAsync<DataLoadException>(async () => await new DataDirectoryReader().ReadAsync(fixture.Directory));
    }

    [TestCase("paymentTermCode", "bad code")]
    [TestCase("paymentTermCode", null)]
    [TestCase("creditLimit", -1)]
    [TestCase("creditLimit", 0.001)]
    [TestCase("creditLimit", null)]
    public void Invalid_financial_setup_has_source_diagnostics(string field, object? value)
    {
        using var fixture = new DataFixture();
        fixture.Change("customers.json", n => n["items"]![0]![field] = System.Text.Json.JsonSerializer.SerializeToNode(value));
        var error = Assert.ThrowsAsync<DataLoadException>(async () => await new DataDirectoryReader().ReadAsync(fixture.Directory));
        Assert.That(error!.Diagnostics[0].File, Is.EqualTo("customers.json"));
        Assert.That(error.Diagnostics[0].Path, Does.Contain(field));
    }

    [Test]
    public void Conflicting_preferred_suppliers_are_rejected_before_loading()
    {
        using var fixture = new DataFixture();
        fixture.Change("supplier-items.json", n =>
        {
            var rows = n["items"]!.AsArray();
            rows[0]!["isPreferred"] = true;
            var second = rows[0]!.DeepClone();
            second["vendorNumber"] = "VEND-INK";
            rows.Add(second);
        });
        var error = Assert.ThrowsAsync<DataLoadException>(async () => await new DataDirectoryReader().ReadAsync(fixture.Directory));
        Assert.That(error!.Diagnostics.Any(d => d.Code == "preferred"), Is.True);
    }

    [TestCase("unitPrice", -1)]
    [TestCase("unitPrice", 0.00001)]
    [TestCase("vendorItemNumber", " ")]
    [TestCase("vendorItemNumber", null)]
    [TestCase("isPreferred", "true")]
    public void Invalid_supplier_commercial_fields_have_source_diagnostics(string field, object? value)
    {
        using var fixture = new DataFixture();
        fixture.Change("supplier-items.json", n => n["items"]![0]![field] = System.Text.Json.JsonSerializer.SerializeToNode(value));
        var error = Assert.ThrowsAsync<DataLoadException>(async () => await new DataDirectoryReader().ReadAsync(fixture.Directory));
        Assert.That(error!.Diagnostics[0].File, Is.EqualTo("supplier-items.json"));
        Assert.That(error.Diagnostics[0].Path, Does.Contain(field));
    }

    [TestCase("version")]
    [TestCase("order")]
    [TestCase("type")]
    [TestCase("path")]
    [TestCase("missing")]
    [TestCase("null")]
    [TestCase("unknown")]
    [TestCase("duplicate")]
    [TestCase("reference")]
    [TestCase("boolean")]
    [TestCase("unit")]
    [TestCase("account")]
    [TestCase("days")]
    [TestCase("folder")]
    public void Invalid_contract_is_rejected_with_source_diagnostics(string variant)
    {
        using var fixture = new DataFixture();
        switch (variant)
        {
            case "version": fixture.Change("manifest.json", n => n["formatVersion"] = 2); break;
            case "order": fixture.Change("manifest.json", n => n["files"]![1]!["type"] = "supplierItems"); break;
            case "type": fixture.Change("manifest.json", n => n["files"]![1]!["type"] = "unknown"); break;
            case "path": fixture.Change("manifest.json", n => n["files"]![1]!["path"] = "../customers.json"); break;
            case "missing": fixture.Change("items.json", n => n["items"]![0]!.AsObject().Remove("standardPrice")); break;
            case "null": fixture.Change("items.json", n => n["items"]![0]!["standardPrice"] = null); break;
            case "unknown": fixture.Change("items.json", n => n["items"]![0]!["id"] = "uuid"); break;
            case "duplicate": fixture.Change("items.json", n => n["items"]![1]!["number"] = n["items"]![0]!["number"]!.GetValue<string>()); break;
            case "reference": fixture.Change("supplier-items.json", n => n["items"]![0]!["itemNumber"] = "MISSING"); break;
            case "boolean": fixture.Change("vendors.json", n => n["items"]![0]!["isActive"] = "true"); break;
            case "unit": fixture.Change("items.json", n => n["items"]![0]!["stockingUnit"] = "ea"); break;
            case "account": fixture.Change("accounts.json", n => n["items"]![0]!["type"] = "asset"); break;
            case "days": fixture.Change("supplier-items.json", n => n["items"]![0]!["leadTimeDays"] = 3651); break;
            case "folder": fixture.Change("manifest.json", n => n["companyCode"] = "different"); break;
        }
        var ex = Assert.ThrowsAsync<DataLoadException>(async () => await new DataDirectoryReader().ReadAsync(fixture.Directory));
        Assert.That(ex!.Diagnostics, Is.Not.Empty);
        Assert.That(ex.Diagnostics[0].File, Does.EndWith(".json"));
        Assert.That(ex.Diagnostics[0].Path, Does.StartWith("$"));
    }

    [TestCase("999999999999999.9999", true)]
    [TestCase("1000000000000000", false)]
    [TestCase("0.00010000000000000000000000000000001", false)]
    [TestCase("1e-4", true)]
    [TestCase("1e-5", false)]
    [TestCase("1.23000", true)]
    [TestCase("-1", false)]
    public async Task Money_is_validated_from_the_raw_token_exactly(string token, bool valid)
    {
        using var fixture = new DataFixture();
        fixture.Change("items.json", n => n["items"]![0]!["standardPrice"] = JsonNode.Parse(token));
        if (valid) await new DataDirectoryReader().ReadAsync(fixture.Directory);
        else Assert.ThrowsAsync<DataLoadException>(async () => await new DataDirectoryReader().ReadAsync(fixture.Directory));
    }

    [TestCase("{\"items\":[],\"items\":[]}")]
    [TestCase("{\"items\":[{\"number\":\"X\",\"number\":\"Y\"}]}")]
    public void Duplicate_properties_are_rejected_before_shape_validation(string content)
    {
        using var fixture = new DataFixture();
        File.WriteAllText(Path.Combine(fixture.Directory, "customers.json"), content);
        var ex = Assert.ThrowsAsync<DataLoadException>(async () => await new DataDirectoryReader().ReadAsync(fixture.Directory));
        Assert.That(ex!.Diagnostics[0].Code, Is.EqualTo("duplicate"));
    }

    [Test]
    public void Symlinked_files_are_not_followed()
    {
        using var fixture = new DataFixture();
        var path = Path.Combine(fixture.Directory, "customers.json");
        var target = Path.Combine(fixture.Root, "outside.json");
        File.Move(path, target);
        File.CreateSymbolicLink(path, target);
        Assert.ThrowsAsync<DataLoadException>(async () => await new DataDirectoryReader().ReadAsync(fixture.Directory));
    }
}
