using System.Text.Json;
using DERP.CLI;
using DERP.EDI;

namespace DERP.CLI.Tests;

public class EdiCommandTests
{
    private const string Sample = "ISA*00*          *00*          *ZZ*ACME           *ZZ*DERP           *261020*1200*^*00501*000000001*0*T*:~GS*PO*ACME*DERP*20261020*1200*1*X*005010~ST*850*0001~BEG*00*SA*PO123**20261020~PO1*1*2*EA*10.00**VP*PART1~CTT*1~SE*5*0001~GE*1*1~IEA*1*000000001~";

    private static async Task<(int Code, string Output, string Error)> Run(string input, params string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var code = await new CliApp(new StringReader(input), stdout, stderr).RunAsync(args);
        return (code, stdout.ToString(), stderr.ToString());
    }

    [Test]
    public async Task ReadAndWriteThroughStdioWithoutDatabase()
    {
        var read = await Run(Sample, "edi", "read", "-");
        Assert.That(read.Code, Is.Zero, read.Error);
        Assert.That(read.Error, Is.Empty);
        using var json = JsonDocument.Parse(read.Output);
        Assert.That(json.RootElement.GetProperty("segments")[0].GetProperty("tag").GetString(), Is.EqualTo("ISA"));
        var write = await Run(read.Output, "edi", "write", "-");
        Assert.That(write.Code, Is.Zero, write.Error);
        Assert.That(write.Output, Is.EqualTo(Sample));
        Assert.That(write.Error, Is.Empty);
    }

    [Test]
    public async Task ValidateSeparatesErrorsFromStdout()
    {
        var valid = await Run(Sample, "edi", "validate", "-");
        Assert.That(valid.Code, Is.Zero);
        var invalid = await Run(Sample.Replace("SE*5", "SE*4"), "edi", "validate", "-");
        Assert.That(invalid.Code, Is.EqualTo(2));
        Assert.That(invalid.Output, Is.Empty);
        Assert.That(invalid.Error, Does.Contain("SE01"));
    }

    [Test]
    public async Task InvalidJsonAndUnknownOptionsFail()
    {
        var json = await Run("{", "edi", "write", "-");
        Assert.That(json.Code, Is.EqualTo(2));
        Assert.That(json.Output, Is.Empty);
        var unknown = await Run(Sample, "edi", "read", "-", "--unknown");
        Assert.That(unknown.Code, Is.Not.Zero);
        var direction = await Run(Sample, "edi", "read", "-", "--direction", "sideways");
        Assert.That(direction.Code, Is.Not.Zero);
    }

    [Test]
    public async Task OutputFilesAreCreatedOnlyAfterValidationAndNeverOverwritten()
    {
        var directory = Path.Combine(Path.GetTempPath(), "derp-edi-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "document.json");
            var invalid = await Run("bad", "edi", "read", "-", "--output", path);
            Assert.That(invalid.Code, Is.EqualTo(2));
            Assert.That(File.Exists(path), Is.False);
            var first = await Run(Sample, "edi", "read", "-", "--output", path);
            Assert.That(first.Code, Is.Zero, first.Error);
            Assert.That(first.Output, Is.Empty);
            var original = await File.ReadAllTextAsync(path);
            var second = await Run(Sample, "edi", "read", "-", "--output", path);
            Assert.That(second.Code, Is.EqualTo(2));
            Assert.That(await File.ReadAllTextAsync(path), Is.EqualTo(original));
            var write = await Run("", "edi", "write", path);
            Assert.That(write.Output, Is.EqualTo(Sample));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Test]
    public async Task PartnerProfileCanBeCheckedAndApplied()
    {
        var profile = new TradingPartner
        {
            Id = Guid.NewGuid(), Code = "ACME", Name = "Acme",
            Local = new() { InterchangeId = "DERP", ApplicationId = "DERP" },
            Remote = new() { InterchangeId = "ACME", ApplicationId = "ACME" },
            TransactionSets = ["850"]
        };
        var json = JsonSerializer.Serialize(profile);
        var validateProfile = await Run(json, "edi", "partner-validate", "-");
        Assert.That(validateProfile.Code, Is.Zero, validateProfile.Error);
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, json);
            var valid = await Run(Sample, "edi", "validate", "-", "--partner", path);
            Assert.That(valid.Code, Is.Zero, valid.Error);
            var mismatch = await Run(Sample, "edi", "validate", "-", "--partner", path, "--direction", "outbound");
            Assert.That(mismatch.Code, Is.EqualTo(2));
            Assert.That(mismatch.Output, Is.Empty);
        }
        finally { File.Delete(path); }
    }
}
