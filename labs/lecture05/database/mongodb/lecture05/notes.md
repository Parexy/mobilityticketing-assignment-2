# MobilityTicketing – MongoDB journey search

PostgreSQL is the source of truth for routes, trips, products, and tickets. MongoDB holds a separate model for searching direct departures between two stops. All times below are UTC.

## Validation and search

The schema validator rejected both invalid inserts with error `121`. One used a string for `departureUtc`; the other set `availableSeats` to −1. [Validation output](results/validation.txt)

On 2 October 2026, the 06:00–07:00 search from Nørreport to Airport returned one scheduled departure. Trip `LAB05-T-OK` on `LINE-M2` left at 06:20, arrived at 06:40, and had 10 seats available at 36.00 DKK. [First search](results/first-search.txt)

| Test | Result |
|---|---|
| End the search at 06:20 | No departures. The end is exclusive. |
| Start the search at 06:20 | `LAB05-T-OK`. The start is inclusive. |
| Reverse the stop pair | `LAB05-T-E` |
| Search on 3 October | `LAB05-T-F` |
| Search for an unknown destination | Empty result |
| Supply equal times, an end before the start, an empty origin, or a blank destination | All four inputs were rejected. |

[Search test output](results/search-tests.txt)

## Why document B matched

The first query returned A and B. In B, `LAB05-T-B1` was scheduled but departed at 05:55. A different departure, `LAB05-T-B2`, fell inside the window at 06:15 but was cancelled. Separate conditions on the array allowed each departure to satisfy a different part of the query. Using `$elemMatch` required the same departure to satisfy both conditions. Only A matched. [Array query output](results/array-bug.txt)

## Updating duplicated data

Trip `LAB05-T-OK` appears in A for Airport and C for Central. Cancelling only A made the two searches disagree. Airport returned an empty result while Central still offered the 06:20 departure. After cancelling C, both searches returned an empty result.

Cancelling all copies in one update matched and modified two documents. Repeating it matched two and modified zero. The filter still found the trip ID in both documents, and both copies already had the requested status.

Moving both copies to 07:05–07:25 removed the trip from the 06:00–07:00 window for both destinations. Both later searches found it at 07:05. The Airport search also returned `LAB05-T-EDGE` at 07:00, exactly at the start of the later window.

The price update changed A, C, E, and F from 36.00 to 40.00 DKK. B belonged to a different route. D had the same route ID, `LINE-M2`, but belonged to `LAB-OTHER-CITY`. Filtering by both city and route kept their prices at 36.00 DKK. This update affected the MongoDB display price only. Tickets already issued in PostgreSQL retained their prices. [Update output](results/updates.txt)

## Document growth

| Departures in one document | Measured BSON size |
|---:|---:|
| 100 | 12,307 bytes |
| 1,000 | 123,007 bytes |

Increasing the departure count from 100 to 1,000 made the document 9.99 times as large. A limit on departures per document would keep the array from growing indefinitely. Once a document reaches that limit, further departures for the same stop pair and service date can go into a new document. [Growth measurements](results/growth.txt)

## Comparing the models

The alternative model produced 10 documents from six journey documents. Both models returned the same fields and values for all six valid search cases and rejected all four invalid inputs. [Build output](results/alternative-build.txt) · [Model comparison](results/model-comparison.txt)

| | Several departures per journey | One dated departure per stop pair |
|---|---|---|
| Search | Unwind the departures array, then filter each departure by status and time. | Filter the stop pair, status, and time directly with `find()`. |
| Duplication | Departures share route and price fields within a document. The same trip can appear in multiple stop pairs. | Every departure repeats the route and price. The Airport and Central copies still have distinct documents. |
| Cancellation | Update the matching array element in A and C. | Update the top-level status in two documents. Both destination searches then return an empty result. |
| Growth | Adding a departure enlarges the existing array. | Adding a departure creates another small document. |

For next week, the preferred model is **one dated departure per stop pair**. Each document corresponds to one result a passenger can select, and the query can filter and sort departures directly. The trade-off is repeated route and price data. A cancellation still has to reach every destination where that trip is searchable.
