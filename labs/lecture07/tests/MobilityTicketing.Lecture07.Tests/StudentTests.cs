using Microsoft.EntityFrameworkCore;
using MobilityTicketing.Lecture07.Contracts;
using Xunit;

namespace MobilityTicketing.Lecture07.Tests;

[Trait("Category", "Student")]
public class StudentTests : Fixture
{
    [Fact]
    public async Task Concurrent_plans_keep_their_own_windows_and_rows()
    {
        var morning = TimeWindow.Morning;
        var later = new TimeWindow(Utc(7, 0), Utc(8, 0));

        var results = await Task.WhenAll(
            App.PublishSnapshotAsync("dispatch-a", morning),
            App.PublishSnapshotAsync("dispatch-b", later));

        Assert.All(results, result => Assert.Equal(PublishResult.Published, result));

        var first = await App.ReadSnapshotAsync("dispatch-a");
        var second = await App.ReadSnapshotAsync("dispatch-b");

        Assert.Equal(morning, first.Window);
        AssertRows(Baseline, first.Routes);

        Assert.Equal(later, second.Window);
        AssertRows(new RouteOverviewDto[]
        {
            new("R1", "City Loop", 1, Utc(7, 0)),
            new("R2", "Campus Line", 0, null),
            new("R3", "Airport Express", 0, null),
            new("R4", "Harbour Shuttle", 0, null)
        }, second.Routes);
    }

    [Fact]
    public async Task Rejected_booking_leaves_request_id_available()
    {
        var rejected = await App.BookTripAsync("T104", "retry-other-trip");
        var accepted = await App.BookTripAsync("T201", "retry-other-trip");

        Assert.Equal(BookingStatus.Cancelled, rejected.Status);
        Assert.Null(rejected.Receipt);
        Assert.Equal(BookingStatus.Booked, accepted.Status);

        await using var db = Db();
        var onlyBooking = await db.Bookings.SingleAsync();
        Assert.Equal("T201", onlyBooking.TripId);
        Assert.Equal("retry-other-trip", onlyBooking.RequestId);
    }

    [Fact]
    public async Task Booking_two_passengers_preserves_the_departure_count()
    {
        var first = await App.BookTripAsync("T201", "passenger-a");
        var second = await App.BookTripAsync("T201", "passenger-b");

        Assert.Equal(BookingStatus.Booked, first.Status);
        Assert.Equal(BookingStatus.Booked, second.Status);
        AssertRows(Baseline, await App.ReadOverviewAsync(TimeWindow.Morning));

        await using var db = Db();
        Assert.Equal(2, await db.Bookings.CountAsync());
    }

    [Fact]
    public async Task A_new_plan_can_be_published_after_a_rollback_with_the_same_id()
    {
        var failing = new StudentApplication(Connection, Clock, new ApplicationHooks
        {
            BeforePublishCommit = () => throw new InvalidOperationException("fail once")
        });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => failing.PublishSnapshotAsync("recover", TimeWindow.Morning));

        await App.RenameRouteAsync("R1", "Recovered Route");

        Assert.Equal(PublishResult.Published,
            await App.PublishSnapshotAsync("recover", TimeWindow.Morning));

        var saved = await App.ReadSnapshotAsync("recover");
        Assert.Equal("Recovered Route", saved.Routes[0].RouteName);
        Assert.Equal(2, saved.Routes[0].ScheduledTripCount);
    }
}