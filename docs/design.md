# Departure board and published plans

## Tables and operations

| Operation | Tables and path |
|---|---|
| Read live board | Start from `routes`. Aggregate scheduled rows in `trips` by route for the requested window. |
| Cancel trip | Begin transaction → lock the trip row → set its status to Cancelled → commit. |
| Rename route | Begin transaction → update the name in `routes` → commit. |
| Book trip | Begin transaction → lock the request ID → look up its receipt in `bookings`. For a new request, lock the trip row, check its status, insert the receipt and commit. |
| Publish plan | Validate the window → begin transaction → lock the plan ID → check for a retry or conflict → for a new plan, calculate the board and insert the plan → commit. |
| Read published plan | Look up one row in `published_plans` by ID. Its window, publication time and ordered JSON array reconstruct the displayed board. |

## Design decision

The live board calculates departures on request. Cancelling a trip changes one status, and the next read picks up the new count and earliest departure. A summary table could make repeated reads of a fixed window cheaper, but cancelling the earliest trip would require finding its replacement in every affected summary. A different window would need another summary or a fresh calculation.

Projecting directly to `RouteOverviewDto` returns the route ID, name, count and earliest departure in one call. Eager loading with `Include` can also use one call, but transfers trip columns and creates entities before aggregation. Publication stores all displayed values in one transaction. Repeating the same ID and window preserves the saved plan. A different window raises a conflict. Booking checks for an existing receipt first. A retry for the same trip returns that receipt even after cancellation. Reusing the request ID for another trip produces a conflict.
