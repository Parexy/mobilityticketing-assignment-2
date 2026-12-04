# Query optimization notes

The search only needs 20 departures, but the baseline checked all 120,008 trips on both routes. The idea was to put the trips for each route in departure order so PostgreSQL could stop after the first 20.

The table shows the median and range from five runs after a warm-up. Buffer hits and reads are from the top node of the median run.

| Route | Query / active index | Median ms | Range ms | Scan / filter / sort observation | Top-node shared hit / read buffers | Check passes? |
| --- | --- | ---: | --- | --- | ---: | --- |
| R-7 | Baseline / primary key only | 4.216 | 4.142–4.778 | Sequential scan discarded 119,970 rows. Quicksort on 38 matches. | 1,007 / 0 | Reference |
| R-7 | Rewrite / primary key only | 3.790 | 3.685–4.640 | Same scan, discarded rows and sort with the UTC range. | 1,007 / 0 | No saved check |
| R-7 | Rewrite / route-only index | 0.809 | 0.679–1.021 | Bitmap scan found 3,337 route matches. Filtering removed 3,299 before quicksort. | 1,011 / 0 | No saved check |
| R-7 | Rewrite / chosen index | 0.043 | 0.041–0.048 | Ordered index scan stopped at 20. No separate filter or sort. | 23 / 0 | Pass, 20 and 38 |
| R-0 | Baseline / primary key only | 7.788 | 7.725–7.855 | Sequential scan discarded 119,017 rows. Top-N heapsort on 991 matches. | 1,007 / 0 | Reference |
| R-0 | Rewrite / primary key only | 3.618 | 3.517–4.278 | Same scan, discarded rows and sort with the UTC range. | 1,007 / 0 | No saved check |
| R-0 | Rewrite / route-only index | 3.109 | 3.089–3.927 | PostgreSQL skipped the index and kept the sequential scan and top-N heapsort. | 1,007 / 0 | No saved check |
| R-0 | Rewrite / chosen index | 0.050 | 0.048–0.061 | Ordered index scan stopped at 20. No separate filter or sort. | 24 / 0 | Pass, 20 and 991 |

The date condition now goes from midnight on 23 October up to, but excluding, midnight on 24 October UTC. This made the query faster on both routes. It still scanned the whole table and sorted the results until an index could use that range.

## Keep or remove?

The route-only index (832 kB) helped on R-7. It found 3,337 trips for that route, but only 38 were scheduled for that day. PostgreSQL still had to sort those 38. On R-0 it skipped the index and scanned the table.

The index worth keeping is `idx_trips_scheduled_route_departure_id` (4,408 kB). It only contains scheduled trips. The columns are `route_id`, `scheduled_departure_utc` and `id`, so trips on the same route are already in the right order. If two trips leave at the same time, the lower ID comes first. On R-0 the median went from 7.788 ms to 0.050 ms, and buffer hits dropped from 1,007 to 24.

The larger index costs more space. Adding a scheduled trip adds an entry, and changing its departure time needs a new entry. If the trip is cancelled, the old entry can be cleaned up. With the route-only index, changing the time leaves the route key alone and a cancelled trip still belongs in the index.

**AI second opinion**

> Here’s the departure query, the trips table, the existing indexes and the baseline plan for R-0. What index would you try after the route-only one? Give me some suggestions to test on both routes so it’s clear whether it helped and whether the same trips still come back in the same order.

The suggestion was to try the partial index above. Both plans showed the index scan going straight to the limit without a sort. The four checks in `check-chosen.txt` passed. The first 20 matched on both routes, and the full-day checks matched all 38 trips on R-7 and all 991 on R-0, in order.

## Partitioning

| Read | Plain-table plan | Partitions actually accessed | Same result? |
| --- | --- | --- | --- |
| October count | Index-only scan, 198 buffer hits, 3.167 ms | Only `validations_oct`, 261 buffer hits, 2.957 ms | Yes, 40,889 events |
| Ticket 100 history | Sequential scan and sort, 2.311 ms | `validations_sep` (4), `validations_oct` (3), `validations_nov` (5), then a sort. 2.324 ms | Yes, 12 events and zero differences |

The plain table is enough for these two reads. The October report skipped September and November, but the plain table could already count October from its index. For ticket 100 there was no date in the query, so PostgreSQL had to check every month. Monthly partitions would make sense if old data had to be removed regularly. A whole month could then be dropped at once.
