using DERP.CLI;

namespace DERP.CLI.Tests;

public sealed class CommandReferenceTests
{
    [Test]
    public async Task Published_reference_matches_registered_commands_without_database_access()
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var app = new CliApp(TextReader.Null, output, error);
        var result = await app.RunAsync(["reference"]);
        Assert.That(result, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(output.ToString().Trim(), Is.EqualTo(
            File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "cli-reference.json")).Trim()),
            "Regenerate: dotnet run --project src/hosts/DERP.CLI --no-launch-profile -- reference > src/hosts/DERP.Host/Reference/cli.json (build first, then use --no-build).");
    }
}
