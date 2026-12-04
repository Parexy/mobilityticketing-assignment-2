# Lecture 7 results

## Live board measurements

The board was measured for 23 October 2026 from 06:00 UTC inclusive to 07:00 UTC exclusive.

| Fixture | Read | Database reads | Route entities | Trip entities | Evidence |
|---|---|---:|---:|---:|---|
| 4 routes / 9 trips | Lazy baseline | 5 | 4 | 9 | [SQL](logs/20261204T0222300370256Z-baseline-cafc6063.sql) · [Results](logs/20261204T0222300370256Z-baseline-cafc6063.json) |
| 4 routes / 9 trips | Live projection | 1 | 0 | 0 | [SQL](logs/20261204T0222341912501Z-live-a8eb317f.sql) · [Results](logs/20261204T0222341912501Z-live-a8eb317f.json) |
| 200 routes / 100,000 trips | Lazy baseline | 201 | 200 | 100,000 | [SQL](logs/20261204T0223542507698Z-baseline-96f3607d.sql) · [Results](logs/20261204T0223542507698Z-baseline-96f3607d.json) |
| 200 routes / 100,000 trips | Live projection | 1 | 0 | 0 | [SQL](logs/20261204T0223571521352Z-live-c8c9605b.sql) · [Results](logs/20261204T0223571521352Z-live-c8c9605b.json) |

Both implementations returned identical rows at both fixture sizes. The lazy baseline read the routes once and then loaded trips separately for each route. The live projection returned all 200 board rows in one read. PostgreSQL calculated the count and minimum departure, so EF Core only constructed the display rows. Routes with no matching trips remained visible with a count of zero and an empty next departure.

## Published plans and changes to R1

The morning plan was published before cancelling T102 and renaming R1 to City Ring. The revised plan was published after both changes.

| Read | Route name | Scheduled trips | Next departure UTC | Evidence |
|---|---|---:|---|---|
| Initial live board | City Loop | 2 | 06:00 | [Rows](logs/20261204T0222341912501Z-live-a8eb317f.json) |
| Updated live board | City Ring | 1 | 06:20 | [Rows](logs/20261204T0223254492891Z-live-7de3f51d.json) |
| Saved morning plan | City Loop | 2 | 06:00 | [Rows](logs/20261204T0223273752609Z-snapshot-69f80df0.json) |
| Saved revised plan | City Ring | 1 | 06:20 | [Rows](logs/20261204T0223313500596Z-snapshot-f9f4428f.json) |

Each snapshot read used one database call and loaded zero route or trip entities. The original plan kept the earlier route name and the 06:00 departure. Reusing the morning plan ID for 07:00–08:00 UTC returned exit code 1. [Command transcript](demo.txt)

## Booking and retries

After cancellation, a fresh booking request for T102 returned exit code 2. For the scheduled trip T201, the first call with request ID `campus-evidence-1` returned `Booked`. The retry returned `AlreadyBooked` with the same receipt timestamp, `2026-12-04T02:27:47.397319Z`. The database query found exactly one booking for that request ID. [Booking output and database row](booking-retry.txt)

## Tests

All 51 tests passed in the combined run, with zero failures and zero skipped tests. The suite included 9 starter checks, 38 acceptance checks and 4 student tests.

| Student test scenario | Behavior verified |
|---|---|
| Two plans published concurrently | Each plan retained its own window and route rows. |
| Booking rejected for a cancelled trip | The request ID remained available for a successful booking on another trip. |
| Two passengers booked the same trip | Both bookings succeeded and the departure count stayed the same. |
| Publication failed before commit | The same plan ID could be retried and captured the updated route name. |

[Console summary](test-results.txt) · [Combined test report](tests/_b1e2ae13b039_2026-12-04_02_27_31.trx) · [Student tests](../../../tests/MobilityTicketing.Lecture07.Tests/StudentTests.cs) · [Design decision](../../design.md)
