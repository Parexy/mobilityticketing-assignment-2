using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MobilityTicketing.Lecture07.Contracts;
using MobilityTicketing.Lecture07.Data;
using MobilityTicketing.Lecture07.Queries;

namespace MobilityTicketing.Lecture07.Commands;

public sealed class DepartureCommands(StudentApplication app)
{
    public Task<CancelResult> CancelAsync(string tripId, CancellationToken ct)
    {
        DatabaseSession.RequireText(tripId, nameof(tripId));

        return DatabaseSession.WriteAsync(
            app.Connection, $"cancel:{tripId}", async db =>
            {
                var trip = await DatabaseSession.LockTripAsync(db, tripId, ct);

                if (trip is null)
                    return CancelResult.NotFound;

                if (trip.Status == "Cancelled")
                    return CancelResult.AlreadyCancelled;

                trip.Status = "Cancelled";
                return CancelResult.Cancelled;
            }, ct);
    }

    public Task<RenameResult> RenameAsync(
        string routeId, string name, CancellationToken ct)
    {
        DatabaseSession.RequireText(routeId, nameof(routeId));
        DatabaseSession.RequireText(name, nameof(name));

        return DatabaseSession.WriteAsync(
            app.Connection, $"rename:{routeId}", async db =>
            {
                var route = await db.Routes
                    .SingleOrDefaultAsync(route => route.Id == routeId, ct);

                if (route is null)
                    return RenameResult.NotFound;

                route.Name = name.Trim();
                return RenameResult.Renamed;
            }, ct);
    }

    public Task<BookingResult> BookAsync(
        string tripId, string requestId, CancellationToken ct)
    {
        DatabaseSession.RequireText(tripId, nameof(tripId));
        DatabaseSession.RequireText(requestId, nameof(requestId));

        return DatabaseSession.WriteAsync(
            app.Connection, $"book:{requestId}", async db =>
            {
                var existing = await db.Bookings
                    .SingleOrDefaultAsync(b => b.RequestId == requestId, ct);

                if (existing is not null)
                {
                    if (existing.TripId != tripId)
                        return new BookingResult(BookingStatus.RequestConflict);

                    var original = new BookingReceipt(
                        existing.RequestId, existing.TripId, existing.BookedAtUtc);

                    return new BookingResult(BookingStatus.AlreadyBooked, original);
                }

                var trip = await DatabaseSession.LockTripAsync(db, tripId, ct);

                if (trip is null)
                    return new BookingResult(BookingStatus.NotFound);

                if (trip.Status != "Scheduled")
                    return new BookingResult(BookingStatus.Cancelled);

                var bookedAt = DatabaseTimestamp();
                db.Bookings.Add(new Booking
                {
                    RequestId = requestId,
                    TripId = tripId,
                    BookedAtUtc = bookedAt
                });

                return new BookingResult(
                    BookingStatus.Booked,
                    new BookingReceipt(requestId, tripId, bookedAt));
            }, ct);
    }

    public Task<PublishResult> PublishAsync(
        string id, TimeWindow window, CancellationToken ct)
    {
        DatabaseSession.RequireText(id, nameof(id));
        window.Validate();

        return DatabaseSession.WriteAsync(
            app.Connection, $"publish:{id}", async db =>
            {
                var existing = await db.DispatchPlans
                    .Where(plan => plan.Id == id)
                    .Select(plan => new { plan.FromUtc, plan.ToUtc })
                    .SingleOrDefaultAsync(ct);

                if (existing is not null)
                {
                    if (existing.FromUtc != window.FromUtc ||
                        existing.ToUtc != window.ToUtc)
                        throw new SnapshotConflictException(id);

                    return PublishResult.AlreadyPublished;
                }

                var rows = await DepartureQueries.ReadBoardAsync(db, window, ct);

                db.DispatchPlans.Add(new DispatchPlan
                {
                    Id = id,
                    FromUtc = window.FromUtc,
                    ToUtc = window.ToUtc,
                    PublishedAtUtc = DatabaseTimestamp(),
                    RowsJson = JsonSerializer.Serialize(rows)
                });

                return PublishResult.Published;
            }, ct, app.Hooks.BeforePublishCommit);
    }

    private DateTime DatabaseTimestamp()
    {
        var utc = app.Clock.GetUtcNow().UtcDateTime;
        return utc.AddTicks(-(utc.Ticks % TimeSpan.TicksPerMicrosecond));
    }
}