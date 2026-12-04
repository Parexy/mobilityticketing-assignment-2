# Lecture 6 — Redis caching for journey search

## 1. Redis setup and uncached search

Redis replied `PONG` to `PING`. The stop name `Norreport` was stored under `stop:LAB06:STOP-NORREPORT` with a 20-second expiry. The first `GET` returned the name and `TTL` showed 16 seconds remaining. After expiry, `GET` returned `(nil)` and `TTL` returned `-2`.

Resetting MongoDB loaded six fixture documents. Both searches used city `CPH`, origin `STOP-NORREPORT` and destination `STOP-AIRPORT` on 2 October 2026.

| Search window (UTC) | Trip IDs returned | MongoDB calls |
|---|---|---:|
| 06:00–07:00 | `LAB05-T-OK` | 1 |
| 18:00–19:00 | `[]` | 1 |

The morning trip on `LINE-M2` departed at 06:20 UTC and arrived at 06:40 UTC. It had 10 available seats at 36.00 DKK.

## 2. Cache key design

The morning result was stored for five minutes under `search:LAB06:CPH:STOP-NORREPORT:STOP-AIRPORT`. The direct evening search returned `[]`, but reading the key still returned `LAB05-T-OK`. The key omitted the date and time window, so the two searches shared a key.

The revised key includes a format version, city, origin, destination and both UTC timestamps. All four comparisons passed.

| Comparison | Observed result |
|---|---|
| Morning and evening windows | Different keys |
| Origin and destination reversed | Different keys |
| Same instant expressed as 06:00Z and 08:00+02:00 | Same key after conversion to UTC |
| Stop pairs A:B / C and A / B:C | Different keys. The encoded portions were `A%3AB:C` and `A:B%3AC`. |

**M — morning key**

```text
search:LAB06:v2:CPH:STOP-NORREPORT:STOP-AIRPORT:2026-10-02T06%3A00%3A00.0000000Z:2026-10-02T07%3A00%3A00.0000000Z
```

**E — evening key**

```text
search:LAB06:v2:CPH:STOP-NORREPORT:STOP-AIRPORT:2026-10-02T18%3A00%3A00.0000000Z:2026-10-02T19%3A00%3A00.0000000Z
```

## 3. Cache-aside search

The first morning request logged `miss`, queried MongoDB and stored the journey in Redis. The second logged `hit` and returned the same trip without another MongoDB call. A direct read of the key showed `schemaVersion` set to 2, `cachedAtUtc` set to `2026-12-04T01:38:25.7550806+00:00` and an `items` array containing the morning trip. Redis reported a TTL of 20 seconds. The evening test confirmed that an empty array was also a usable cached result.

## 4. Cached search results

M and E refer to the full keys in Section 2. Elapsed time is the per-request measurement, excluding setup.

| Test | Key | Cache log | Source | Trip IDs | MongoDB calls this request | Elapsed |
|---|---|---|---|---|---:|---:|
| 4A — First morning search | M | miss | MongoDB | `LAB05-T-OK` | 1 | 44 ms |
| 4A — Repeat morning search | M | hit | Redis | `LAB05-T-OK` | 0 | 5 ms |
| 4B — First evening search | E | miss | MongoDB | `[]` | 1 | 40 ms |
| 4B — Repeat evening search | E | hit | Redis | `[]` | 0 | 4 ms |
| 4C — Populate morning key before expiry test | M | miss | MongoDB | `LAB05-T-OK` | 1 | 46 ms |
| 4C — Search after forced expiry | M | miss | MongoDB | `LAB05-T-OK` | 1 | 53 ms |
| 4D — Unreadable JSON | M | invalid, miss | MongoDB | `LAB05-T-OK` | 1 | 50 ms |
| 4D — Wrong schema version | M | invalid, miss | MongoDB | `LAB05-T-OK` | 1 | 51 ms |
| 4D — Missing items array | M | invalid, miss | MongoDB | `LAB05-T-OK` | 1 | 48 ms |

After shortening the morning key’s lifetime to one second and waiting two seconds, `TTL` returned `-2`. The next search stored a fresh copy with a TTL of 20 seconds.

The invalid inputs were `not-json`, a readable entry with schema version 1, and a version 2 entry missing `items`. After the final test, a direct `GET` confirmed that the repaired entry contained schema version 2, the timestamp `2026-12-04T01:39:26.9677555+00:00` and the morning trip in `items`.

## 5. Cancelling a cached departure

The morning trip was cached for five minutes. Redis showed 299 seconds remaining. A MongoDB `updateMany` with an array filter for `LAB05-T-OK` matched and modified two documents. The follow-up check found zero documents that still had the trip marked as scheduled.

| Morning search | Source | Trip IDs | MongoDB calls | Search time | Total including setup |
|---|---|---|---:|---:|---:|
| Populate cache before cancellation | MongoDB | `LAB05-T-OK` | 1 | 50 ms | 112 ms |
| Direct search after cancellation | MongoDB | `[]` | 1 | — | 63 ms |
| Cached search after cancellation | Redis | `LAB05-T-OK` | 0 | 21 ms | 84 ms |
| Search after deleting the key | MongoDB | `[]` | 1 | 42 ms | 98 ms |

A passenger could still see the cancelled departure while the old Redis entry existed. Deleting the morning key returned `1`. The next search read the updated MongoDB data and returned an empty list.

If the key is deleted before MongoDB receives the cancellation, a search can cache the old trip again. An in-progress search can also bring it back. First it reads the departure from MongoDB. The cancellation then updates MongoDB and deletes the key. Finally the earlier search writes its old result into Redis.

After resetting the fixtures and deleting the cached empty result, a direct search returned `LAB05-T-OK` again. The remaining tests used the default 20-second search expiry.

## 6. Redis outage and recovery

| Service state | Morning search result | MongoDB calls | Measured time |
|---|---|---:|---|
| Redis stopped | MongoDB returned `LAB05-T-OK` | 1 | 11,011 ms for the search, 11,548 ms including setup, 12,263 ms on the PowerShell stopwatch |
| Redis and MongoDB stopped | Search error, exit code 1 | 1 attempted | 7,567 ms including setup |
| Both restarted, first request | Cache miss, MongoDB returned `LAB05-T-OK` | 1 | 49 ms for the search |
| Both restarted, second request | Cache hit, Redis returned `LAB05-T-OK` | 0 | 5 ms for the search |

With Redis stopped, the program logged `cache unavailable` for both the read and the write. The Redis client reported a 5,000 ms backlog timeout for each operation. The passenger still received the MongoDB result, but both waits contributed to the 11-second search time.

With both services stopped, MongoDB reported a server-selection timeout after 2,004 ms. The command exited with a visible error, preserving the distinction between an unsuccessful search and a successful search with zero departures. After restart, Redis replied `PONG` and the MongoDB ping returned `1`.

## 7. Ten concurrent searches

The morning key was deleted before sending two consecutive batches of ten requests. Every request returned `LAB05-T-OK`.

| Batch | Requests | Cache result | MongoDB calls | Time per request |
|---|---:|---|---:|---:|
| First, with an empty cache | 10 | 10 misses | 10 | 266–269 ms |
| Second, with the result cached | 10 | 10 hits | 0 | 5–6 ms |

The 200 ms delay before the query gave all ten requests time to check Redis before the first result was stored. Each request saw a miss and started its own query. By the time the second batch started, Redis held the result. Both batches together took 345 ms including setup.

## 8. Atomic seat counter

The two trips had separate availability keys. `availability:LAB06:TRIP-ONE` returned `0` and `availability:LAB06:TRIP-TWO` returned `10`. A single route/day key cannot represent both counts because each departure has its own capacity. After deleting the first key, `GET` produced a blank result and `EXISTS` returned `0`. A stored zero means sold out. A missing key means the current availability is unknown to Redis.

| Operation with one seat initially available | Observed result |
|---|---|
| First script execution | Returned `0`. The last unit was taken from the counter. |
| Second script execution | Returned `-1`. The trip was already sold out. |
| Read the stored count | Returned `0`. |
| Delete the key and execute again | Returned `availability unknown`. |

Redis executes the check and decrement atomically, so two requests cannot both take the last unit from the counter. The experiment only updated Redis. Completing a purchase also requires a durable reservation, ticket creation and payment handling.

## 9. What belongs in Redis

Both the route and stop values were stored with a TTL of 86,400 seconds. Each `SET` returned `OK`.

| Key | GET result | DEL result |
|---|---|---:|
| `route:LAB06:CPH:R1` | Airport route | 1 |
| `stop:LAB06:CPH:STOP-NORREPORT` | Norreport | 1 |

The following expiry times are proposed for use outside the lab.

| Data | Example key and value | Source on a cache miss | Proposed expiry | Who updates it and when to invalidate |
|---|---|---|---|---|
| Journey search | Morning key M → version 2 result containing `LAB05-T-OK` | MongoDB journey search projection | 30 seconds | Search service fills the cache. Delete affected searches after a cancellation, reschedule or price change. |
| Trip availability | `availability:LAB06:TRIP-TWO` → `10` | PostgreSQL booking and inventory records | 10 seconds for displayed availability | Booking service refreshes or deletes the trip key after a reservation, cancellation or capacity change. |
| Route information | `route:LAB06:CPH:R1` → Airport route | PostgreSQL route record | 24 hours | Route administration deletes the key after a route edit or withdrawal. |
| Stop information | `stop:LAB06:CPH:STOP-NORREPORT` → Norreport | PostgreSQL stop record | 24 hours | Stop administration deletes the key when the name, location or active status changes. |

The cancellation test showed how a 30-minute search expiry could leave a cancelled departure visible for too long. A 30-second expiry lets identical searches share a result while limiting how long that copy stays available. A delayed MongoDB update or an in-progress search can still produce stale data. Eight hours is also too long for seat availability because one booking can change the count immediately. Route and stop details change less often, so a day is reasonable when edits also invalidate the affected key.

**Will two passengers searching a minute apart share an entry?** With a 30-second expiry, the first passenger’s original entry will have expired. Two passengers who select the same fixed window still generate the same key, so the second passenger could get a hit if another request repopulated it in between. If both choose “depart now,” their timestamps differ by a minute and they generate different keys.
