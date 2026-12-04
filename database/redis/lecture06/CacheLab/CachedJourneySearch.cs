using System.Text.Json;
using System.Text.Json.Serialization;
using StackExchange.Redis;

public record CacheEntry(
    [property: JsonRequired] int SchemaVersion,
    [property: JsonRequired] DateTimeOffset CachedAtUtc,
    [property: JsonRequired] List<Journey> Items);

public record SearchResult(string Source, List<Journey> Items);

public sealed class CachedJourneySearch(
    IDatabase cache,
    MongoJourneySearch source,
    TimeSpan ttl)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static List<Journey>? Read(string raw, SearchRequest q)
    {
        try
        {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("cachedAtUtc", out var timestamp) ||
                timestamp.ValueKind != JsonValueKind.String)
                return null;

            var time = timestamp.GetString()!;
            if (!(time.EndsWith("Z", StringComparison.Ordinal) ||
                  time.EndsWith("+00:00", StringComparison.Ordinal)))
                return null;

            var entry = root.Deserialize<CacheEntry>(Json);

            if (entry is null || entry.SchemaVersion != 2 ||
                entry.CachedAtUtc == default || entry.Items is null)
                return null;

            foreach (var trip in entry.Items)
            {
                if (trip is null ||
                    trip.CityId != q.CityId ||
                    trip.FromStopId != q.FromStopId ||
                    trip.ToStopId != q.ToStopId ||
                    string.IsNullOrWhiteSpace(trip.RouteId) ||
                    string.IsNullOrWhiteSpace(trip.TripId) ||
                    string.IsNullOrWhiteSpace(trip.Currency) ||
                    trip.DepartureUtc < q.Start ||
                    trip.DepartureUtc >= q.End ||
                    trip.ArrivalUtc < trip.DepartureUtc ||
                    trip.AvailableSeats < 0 ||
                    trip.Price < 0)
                    return null;
            }

            return entry.Items;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task<SearchResult> Search(SearchRequest q)
    {
        var key = SearchKey.Build(q);

        try
        {
            var raw = await cache.StringGetAsync(key);

            if (raw.HasValue)
            {
                var items = Read(raw.ToString(), q);

                if (items is not null)
                {
                    Console.WriteLine("hit");
                    return new("Redis", items);
                }

                Console.WriteLine("invalid");
            }

            Console.WriteLine("miss");
        }
        catch (RedisException e)
        {
            Console.WriteLine($"cache unavailable (read): {e.Message}");
        }

        var fresh = await source.Fetch(q);
        var entry = new CacheEntry(2, DateTimeOffset.UtcNow, fresh);
        var json = JsonSerializer.Serialize(entry, Json);

        try
        {
            await cache.StringSetAsync(key, json, ttl);
        }
        catch (RedisException e)
        {
            Console.WriteLine($"cache unavailable (write): {e.Message}");
        }

        return new("MongoDB", fresh);
    }
}