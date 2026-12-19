namespace DERP.CLI;

internal static class Program
{
    private static Task<int> Main(string[] args) => new CliApp(Console.In, Console.Out, Console.Error).RunAsync(args);
}
