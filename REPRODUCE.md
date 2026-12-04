# Reproduce the five demos

Run each section in PowerShell from the repository root. Times and booking IDs can vary. Compare the returned trips, counts, query plans and final database state with the saved evidence.

## 1. MongoDB

```powershell
cd labs/lecture05
docker compose up -d --wait mongo
function MongoLab($file) { docker compose exec -T mongo mongosh --quiet --file "/scripts/lecture05/$file.js" }
MongoLab reset
MongoLab search_tests
MongoLab alternative
MongoLab compare_models
MongoLab reset
MongoLab updates
docker compose down
```

The two models return the same fields for all six valid search cases. The alternative creates one document per dated departure and stop pair. This matches the result a passenger selects and avoids growing arrays, at the cost of repeating route and price fields. Both models still have two copies to cancel for the test trip. The Redis lab uses the original embedded fixture.

## 2. Redis

```powershell
cd labs/lecture06
docker compose up -d --wait mongo redis
docker compose exec -T mongo mongosh --quiet --file /scripts/lecture05/reset.js
$p = 'database/redis/lecture06/CacheLab'
dotnet build $p
$key = (dotnet run --no-build --project $p -- key morning).Trim()
docker compose exec -T redis redis-cli DEL $key
dotnet run --no-build --project $p -- twice morning 300
'db.getSiblingDB("mobility").journey_search.updateMany({_id:/^LAB05:/,"departures.tripId":"LAB05-T-OK"},{$set:{"departures.$[t].status":"Cancelled"}},{arrayFilters:[{"t.tripId":"LAB05-T-OK"}]})' | docker compose exec -T mongo mongosh --quiet
dotnet run --no-build --project $p -- raw morning
dotnet run --no-build --project $p -- search morning
docker compose exec -T redis redis-cli DEL $key
dotnet run --no-build --project $p -- search morning
docker compose exec -T mongo mongosh --quiet --file /scripts/lecture05/reset.js
docker compose stop redis
dotnet run --no-build --project $p -- search morning
docker compose up -d --wait redis
dotnet run --no-build --project $p -- twice morning
docker compose down
```

Run the cancellation and the next two reads within five minutes. The direct read should be empty while the cached read still contains T-OK (full ID `LAB05-T-OK`). Deleting the key forces a fresh read. During the outage the restored fixture should return the morning trip from MongoDB.

## 3. Route overview

```powershell
cd labs/lecture07
docker compose up -d --wait postgres
docker compose build app tests
docker compose run --rm app reset
docker compose run --rm app baseline
docker compose run --rm app overview
docker compose run --rm app publish morning
docker compose run --rm app cancel T102
docker compose run --rm app rename R1 "City Ring"
docker compose run --rm app overview
docker compose run --rm app snapshot morning
docker compose run --rm app reset
docker compose run --rm app scale
docker compose run --rm app baseline
docker compose run --rm app overview
docker compose run --rm tests
docker compose down
```

Compare the displayed rows, executed reads and materialized entities. The app writes fresh SQL and JSON under `docs/evidence/lecture07/logs` inside this lab. The test container writes its TRX report under `docs/evidence/lecture07/tests`.

## 4. Departure query

```powershell
cd labs/lecture08
docker compose up -d --wait postgres
function QueryLab { docker compose exec -T postgres bash /lab/run.sh @args }
function MeasureRoutes($query) { QueryLab measure $query R-7; QueryLab measure $query R-0 }
QueryLab reset
MeasureRoutes baseline
MeasureRoutes candidate
docker compose exec -T postgres psql -X -v ON_ERROR_STOP=1 -U mobility -d mobility_l08 -c 'CREATE INDEX idx_trips_route ON lab08.trips (route_id);'
MeasureRoutes candidate
QueryLab indexes
MeasureRoutes candidate
QueryLab check
docker compose down
```

Each measurement runs one warm-up and prints five plans. The final index script drops the route-only index before creating the partial index. Check for an ordered index scan below the limit, then confirm all four comparisons pass, including the full-day results of 38 and 991 rows.

## 5. Last-seat transaction

From the repository root, reset the lab and load the final function.

```powershell
docker compose up -d --wait postgres
docker compose exec -T postgres bash /lab/run.sh reset
docker compose exec -T postgres bash /lab/run.sh load
docker compose exec -T postgres bash /lab/run.sh check
```

Open two PowerShell terminals in the repository root and start a database session in each.

```powershell
docker compose exec postgres psql -X -U mobility -d mobility_l09 -v VERBOSITY=verbose
```

| Order | Session | Enter in psql |
|---|---|---|
| 1 | A | `BEGIN ISOLATION LEVEL READ COMMITTED;` |
| 2 | A | `SELECT lab09.book('review-a','passenger-A','T-LAST');` |
| 3 | B | `BEGIN ISOLATION LEVEL READ COMMITTED;` |
| 4 | B | `SELECT lab09.book('review-b','passenger-B','T-LAST');` Leave this waiting. |
| 5 | A | `COMMIT;` |
| 6 | B | After the unavailable-trip error (P0001), enter `ROLLBACK;` |
| 7 | A | `\i /lab/sql/inspect.sql` |

Expect one booking on T-LAST, one reserved seat, and matching counts. Repeat from reset and load, using `ROLLBACK;` at step 5. B should then succeed. Commit B and inspect again. This time the single booking belongs to passenger B. Exit each psql session with `\q` and stop the lab with `docker compose down`. The [weekly guide](TRANSACTIONS.md) and [recorded schedules](docs/evidence.md) also cover replaying a request and booking different trips concurrently.
