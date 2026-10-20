using DERP.CLI;

return await new CliApp(Console.In, Console.Out, Console.Error).RunAsync(args);
