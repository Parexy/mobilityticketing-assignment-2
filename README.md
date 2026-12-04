# MobilityTicketing review guide

## Submitted version and setup

This repository contains seven labs from lectures 5–11. The five topics in this review guide come from lectures 5–9. Lecture 9 is at the repository root. The other six labs are under `labs/`, including [MongoDB replication](labs/lecture10) and [cloud storage](labs/lecture11). To open the submitted version, run the commands below and enter the commit hash from the hand-in.

```powershell
git clone https://github.com/Parexy/mobilityticketing-assignment-2.git MobilityTicketing-review
cd MobilityTicketing-review
$commit = Read-Host "Submitted commit hash"
git checkout --detach $commit
git rev-parse HEAD
```

Use Docker Desktop with Linux containers and Docker Compose. Lecture 6 also uses the .NET 8 SDK and runtime on the host. Start each demo from the repository root in a fresh terminal. Run `docker compose down` in the current lab folder before switching labs. Lectures 5 and 6 both use port 27017. The reset commands in the [demo instructions](REPRODUCE.md) replace the fixture data for that lab.

## Where to find each topic

| Topic | What to look for | Implementation and checks | Recorded evidence |
|---|---|---|---|
| MongoDB journey search | The embedded document groups departures by city, route, direction and service date. A trip can appear under two destinations. Updating just the Airport copy left Central offering a cancelled trip. Updating both removed it from both searches. | [Fixture](labs/lecture05/database/mongodb/lecture05/setup.js) · [Both queries](labs/lecture05/database/mongodb/lecture05/journey_queries.js) · [Update](labs/lecture05/database/mongodb/lecture05/updates.js) · [Model comparison test](labs/lecture05/database/mongodb/lecture05/compare_models.js) | [Update output](labs/lecture05/database/mongodb/lecture05/results/updates.txt) · [Comparison output](labs/lecture05/database/mongodb/lecture05/results/model-comparison.txt) |
| Redis search cache | An identical morning search went from one MongoDB call to zero. After cancellation the direct search returned an empty list, while the cache still showed the trip until the key was deleted. The normal TTL is 20 seconds. The cancellation demo uses five minutes so there is time to inspect the stale entry. | [Cache](labs/lecture06/database/redis/lecture06/CacheLab/CachedJourneySearch.cs) · [Key](labs/lecture06/database/redis/lecture06/CacheLab/SearchKey.cs) · [Test commands](labs/lecture06/database/redis/lecture06/CacheLab/Program.cs) | [Hits, expiry, cancellation and outage](labs/lecture06/database/redis/lecture06/README.md) |
| Route overview | The board needs one row per route with the count and next scheduled departure in the selected window. The live query calculates both in PostgreSQL. Publishing saves the displayed values so the morning plan can still be read after a cancellation or rename. | [Queries](labs/lecture07/src/MobilityTicketing.Lecture07/Queries) · [Implementation](labs/lecture07/src/MobilityTicketing.Lecture07/StudentApplication.cs) · [Tests](labs/lecture07/tests/MobilityTicketing.Lecture07.Tests) | [Read counts and plan changes](labs/lecture07/docs/evidence/lecture07/README.md) · [51 passing tests](labs/lecture07/docs/evidence/lecture07/test-results.txt) |
| Departure query | Find the first 20 scheduled trips on a route for one UTC day, ordered by departure and ID. Compare the baseline, UTC range rewrite, route-only index and chosen partial index on both R-7 and R-0. | [Queries and index](labs/lecture08/queries) · [Measurement and correctness checks](labs/lecture08/run.sh) | [Medians and trade-offs](labs/lecture08/docs/evidence.md) · [Raw plans](labs/lecture08/docs) · [Ordered result checks](labs/lecture08/docs/check-chosen.txt) |
| Last-seat booking | The booking row and conditional seat increment share a transaction. If a competing request takes the last seat, the waiting update finds no free seat and its booking rolls back. The unique request ID also lets a passenger retry a successful booking and get the same ID. | [Booking function](sql/book.sql) · [Single-session checks](sql/check.sql) · [Final-state inspection](sql/inspect.sql) | [Two-session results, commit, rollback and replay](docs/evidence.md) |

## Two decisions for discussion

**Calculate the live board when it is opened.** Loading trips for each route took 201 reads on the 200-route fixture and materialized 100,000 trips. Projecting straight to the board rows gave the same result in one read and materialized zero trip entities. A stored summary could save work on repeated reads of the same window, but cancelling its earliest trip would also require updating the summary. Only published plans need to keep the old values. After T102 was cancelled and R1 renamed, the live board showed City Ring, one departure, 06:20. The published morning plan still showed City Loop, two departures, 06:00. [Route measurements](labs/lecture07/docs/evidence/lecture07/README.md)

**Keep the partial index for scheduled departures.** The route-only index helped R-7, but PostgreSQL skipped it on the busier R-0. Indexing scheduled trips by route, departure time and ID lets PostgreSQL stop after the first 20 entries in order. On R-0 the median across five warm runs was 7.788 ms for the baseline, 3.618 ms for the rewrite alone, 3.109 ms with the route-only index and 0.050 ms with the chosen index. The trade-off is space and write cost. The chosen index used 4,408 kB against 832 kB for route alone, and rescheduling a trip changes an indexed value. [Plans and measurements](labs/lecture08/docs/evidence.md)

## One limitation to check next

When Redis was stopped, MongoDB still returned the morning trip, but the search took 11 seconds. The cache read and the attempt to write the result each timed out. If MongoDB also failed, the command returned an error so a passenger would not mistake an outage for an empty timetable. Next, repeat the Redis-only outage with a shorter cache timeout and skip the cache write after a failed read. Compare elapsed time, the trip IDs and MongoDB calls, then restart Redis and check that a second request hits the cache again. [Outage measurements](labs/lecture06/database/redis/lecture06/README.md)
