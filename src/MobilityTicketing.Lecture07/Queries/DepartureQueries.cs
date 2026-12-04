using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MobilityTicketing.Lecture07.Contracts;
using MobilityTicketing.Lecture07.Data;

namespace MobilityTicketing.Lecture07.Queries;

public static class DepartureQueries
{
    public static Task<List<RouteOverviewDto>> ReadBoardAsync(
        LectureDbContext db, TimeWindow window, CancellationToken ct)
    {
        window.Validate();

        var scheduled = db.Trips.Where(trip =>
            trip.Status == "Scheduled" &&
            trip.DepartureUtc >= window.FromUtc &&
            trip.DepartureUtc < window.ToUtc);

        return db.Routes
            .AsNoTracking()
            .OrderBy(route => route.Id)
            .Select(route => new RouteOverviewDto(
                route.Id,
                route.Name,
                scheduled.Count(trip => trip.RouteId == route.Id),
                scheduled
                    .Where(trip => trip.RouteId == route.Id)
                    .Min(trip => (DateTime?)trip.DepartureUtc)))
            .ToListAsync(ct);
    }

    public static async Task<PublishedSnapshot> ReadPlanAsync(
        LectureDbContext db, string id, CancellationToken ct)
    {
        DatabaseSession.RequireText(id, nameof(id));

        var plan = await db.DispatchPlans
            .AsNoTracking()
            .SingleOrDefaultAsync(plan => plan.Id == id, ct);

        if (plan is null)
            throw new SnapshotNotFoundException(id);

        var rows = JsonSerializer.Deserialize<List<RouteOverviewDto>>(plan.RowsJson)
            ?? throw new InvalidOperationException("The saved plan has no route array.");

        return new PublishedSnapshot(
            plan.Id,
            new TimeWindow(plan.FromUtc, plan.ToUtc),
            plan.PublishedAtUtc,
            rows);
    }
}