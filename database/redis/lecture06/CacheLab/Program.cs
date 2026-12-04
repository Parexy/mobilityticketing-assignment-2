using System.Diagnostics;
using System.Text.Json;
using StackExchange.Redis;

var morning = new SearchRequest(
    "CPH", "STOP-NORREPORT", "STOP-AIRPORT",
    DateTimeOffset.Parse("2026-10-02T06:00:00Z"),
    DateTimeOffset.Parse("2026-10-02T07:00:00Z"));

var evening = morning with
{
    Start = morning.Start.AddHours(12),
    End = morning.End.AddHours(12)
};

var mode = args.ElementAtOrDefault(0) ?? "search";
var request = args.ElementAtOrDefault(1) == "evening" ? evening : morning;
var key = SearchKey.Build(request);

if (mode == "key")
{
    Console.WriteLine(key);
    return;
}

if (mode == "keys")
{
    void Check(string name, SearchRequest a, SearchRequest b, bool expectSame)
    {
        var first = SearchKey.Build(a);
        var second = SearchKey.Build(b);

        Console.WriteLine($"{name}\n  {first}\n  {second}");

        if ((first == second) != expectSame)
            throw new Exception($"FAIL: {name}");

        Console.WriteLine("PASS");
    }

    Check("Morning and evening", morning, evening, false);

    Check("Reversed stops", morning, morning with
    {
        FromStopId = morning.ToStopId,
        ToStopId = morning.FromStopId
    }, false);

    Check("Equivalent offsets", morning, morning with
    {
        Start = morning.Start.ToOffset(TimeSpan.FromHours(2)),
        End = morning.End.ToOffset(TimeSpan.FromHours(2))
    }, true);

    Check("Colon in stop IDs",
        morning with { FromStopId = "A:B", ToStopId = "C" },
        morning with { FromStopId = "A", ToStopId = "B:C" },
        false);

    return;
}

var source = new MongoJourneySearch();
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var totalTime = Stopwatch.StartNew();

Console.WriteLine($"key={key}");

try
{
    if (mode == "raw")
    {
        var rows = await source.Fetch(request);
        Console.WriteLine($"source=MongoDB items={JsonSerializer.Serialize(rows, json)}");
        return;
    }

    var options = ConfigurationOptions.Parse("127.0.0.1:6379");
    options.AbortOnConnectFail = false;
    options.ConnectTimeout = 500;
    options.AsyncTimeout = 500;
    options.ConnectRetry = 1;

    using var redis = await ConnectionMultiplexer.ConnectAsync(options);

    var expirySeconds = args.Length > 2 ? int.Parse(args[2]) : 20;
    var cached = new CachedJourneySearch(
        redis.GetDatabase(), source, TimeSpan.FromSeconds(expirySeconds));

    async Task RunOne()
    {
        var watch = Stopwatch.StartNew();
        var result = await cached.Search(request);
        watch.Stop();

        Console.WriteLine($"source={result.Source} elapsedMs={watch.ElapsedMilliseconds} " +
                          $"items={JsonSerializer.Serialize(result.Items, json)}");
    }

    if (mode == "batch")
    {
        source.DelayMilliseconds = 200;

        for (int batch = 1; batch <= 2; batch++)
        {
            int before = source.Calls;
            await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => RunOne()));

            Console.WriteLine($"batch={batch} MongoDB calls this batch={source.Calls - before}");
        }

        source.DelayMilliseconds = 0;
    }
    else
    {
        int repeats = mode == "twice" ? 2 : 1;

        for (int i = 0; i < repeats; i++)
        {
            int before = source.Calls;
            await RunOne();

            Console.WriteLine(
                $"MongoDB calls this request={source.Calls - before}; total={source.Calls}");
        }
    }
}
catch (Exception e)
{
    Console.Error.WriteLine($"search error: {e.Message}");
    Environment.ExitCode = 1;
}
finally
{
    Console.WriteLine(
        $"MongoDB calls total={source.Calls}; elapsed including setup={totalTime.ElapsedMilliseconds} ms");
}