using System.Globalization;

public static class SearchKey
{
    private static string Part(string value) => Uri.EscapeDataString(value);

    private static string Instant(DateTimeOffset value) =>
        value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

    public static string Build(SearchRequest q)
    {
        if (string.IsNullOrWhiteSpace(q.CityId) ||
            string.IsNullOrWhiteSpace(q.FromStopId) ||
            string.IsNullOrWhiteSpace(q.ToStopId))
        {
            throw new ArgumentException("City, origin and destination are required.");
        }

        if (q.End <= q.Start)
            throw new ArgumentException("End must be after start.");

        return string.Join(":",
            "search", "LAB06", "v2",
            Part(q.CityId),
            Part(q.FromStopId),
            Part(q.ToStopId),
            Part(Instant(q.Start)),
            Part(Instant(q.End)));
    }
}