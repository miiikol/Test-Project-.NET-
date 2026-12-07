using GraphDemo;

var options = GraphDemoOptions.Parse(args);

if (options.ShowHelp)
{
    Console.WriteLine(GraphDemoOptions.Usage);
    return 0;
}

if (!options.TryValidate(out var error))
{
    Console.Error.WriteLine(error);
    Console.Error.WriteLine();
    Console.Error.WriteLine(GraphDemoOptions.Usage);
    return 2;
}

using var http = new HttpClient
{
    BaseAddress = new Uri("https://graph.microsoft.com/v1.0/"),
};

IGraphTokenProvider tokens = options.Mode == GraphDemoOptions.ApplicationMode
    ? new ApplicationTokenProvider(options)
    : new DelegatedTokenProvider(options);

var runner = new GraphSmokeRunner(new GraphSmokeClient(http, tokens));
var results = await runner.RunAsync(options.Mode);

foreach (var result in results)
{
    Console.WriteLine(result.Summary);

    if (!result.Success)
    {
        Console.Error.WriteLine(result.Body.Length > 800 ? result.Body[..800] + "..." : result.Body);
    }
}

return results.All(r => r.Success) ? 0 : 3;
