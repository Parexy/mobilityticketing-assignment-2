# Lecture 10 evidence

## Experiments

### All three members online

The replica set started with `mongo1` as primary and `mongo2` and `mongo3` as secondaries. All three reported health `1`. The second startup check showed the same roles and the same last operation time on all three members. The saved status is in `01-initial-status.json`.

| Action | Request ID | Settings | Prediction | Actual result |
| --- | --- | --- | --- | --- |
| Write | `BASE-MAJ` | `w: "majority"` | Two of the three members need to acknowledge the write. | `Acknowledged` in 138 ms. `02-base-maj.json` |
| Write | `BASE-ONE` | `w: 1` | An acknowledgement from the primary is enough. | `Acknowledged` in 117 ms. `03-base-one.json` |
| Read | `BASE-MAJ` | `primary`, `local` | The primary should return the cancellation. | `Present` in 121 ms. `04-read-primary.json` |
| Read | `BASE-MAJ` | `secondary`, `local` | The secondary should return the cancellation if it has caught up. | `Present` in 123 ms. `05-read-secondary.json` |

Both reads returned the same document:

```json
{"_id":"BASE-MAJ","tripId":"T102","status":"Cancelled","sourceVersion":2}
```

The secondary had already copied this cancellation when the read ran. A passenger searching just after a later update could still get an older result if that update had not reached the secondary yet.

### Stopping the primary

**Prediction.** After stopping `mongo1`, a secondary should still be able to return `BASE-MAJ`. The two remaining members can elect a primary. The first majority write might time out if the election takes too long. Once the new primary is available, both running members can acknowledge a write.

| Action | Settings | Actual result | Saved output |
| --- | --- | --- | --- |
| Read `BASE-MAJ` | `secondary`, `local` | `Present` in 119 ms. Returned `T102`, `Cancelled`, version `2`. | `06-failover-read.json` |
| Write `FAILOVER-01` | `w: "majority"` | `Acknowledged` in 493 ms. One document inserted. | `07-failover-first-write.json` |
| Check roles through `mongo2` | Direct status check | `mongo2` was primary, `mongo3` was secondary and `mongo1` was unreachable. | `08-failover-status.json` |
| Write `FAILOVER-02` | `w: "majority"` | `Acknowledged` in 121 ms. One document inserted. | `09-failover-second-write.json` |

Stopping `mongo1` took 3.2 seconds. Both writes succeeded on their first attempt. The first took longer, but its duration alone does not show how much of that time was spent waiting for the election.

### Asking for three acknowledgements

**Prediction.** With `mongo1` still offline, `ACK-ALL` can get at most two acknowledgements. The write should time out waiting for the third. The next primary read should still find the notice if the primary inserted it.

| Action | Settings | Actual result | Saved output |
| --- | --- | --- | --- |
| Write `ACK-ALL` | `w: 3`, `wtimeout: 2000` | `UnknownWriteOutcome` after 2,124 ms. Code `64`, `WriteConcernFailed`, `waiting for replication timed out`. The response included `n: 1`. | `10-ack-all-write.json` |
| Read `ACK-ALL` | `primary`, `local` | `Present` in 109 ms. Returned `ACK-ALL`, `T102`, `Cancelled`, version `2`. | `11-ack-all-read.json` |

The primary returned the cancellation without a second insert. Treating the timeout as proof that nothing was stored would have been wrong for this request.

After restarting `mongo1`, the status showed it had rejoined as a secondary. `mongo2` was still primary and `mongo3` was secondary. All three were healthy before the next experiment (`12-restored-status.json`).

### Losing the majority

`mongo2` was the current primary, so `mongo1` and `mongo3` were stopped.

**Predictions before running the commands**

| Action | Prediction |
| --- | --- |
| Read `BASE-MAJ` from the primary | Once `mongo2` steps down, the client should return `UnknownReadFailure` because it cannot find a primary. |
| Read `BASE-MAJ` from a secondary | If `mongo2` is secondary, it should return the cancellation it already has. |
| Write with `w: 1` | The client still needs a primary to accept the insert. The expected result is `UnknownWriteOutcome`. |
| Write with `w: "majority"` | The client should also fail to find a writable primary for this attempt. |
| Verify `BASE-MAJ` | Verification requires a primary read with majority read concern, so the expected result is `UnknownReadFailure`. |

**First run.** At `20:24:20 UTC`, the status check through `mongo2` still showed it as primary and the two stopped members as healthy secondaries. The first read began about ten seconds later. This snapshot did not confirm the roles at the time of those commands (`13-no-majority-status.json`).

| Action | Outcome | Returned document or error | Saved output |
| --- | --- | --- | --- |
| Primary read of `BASE-MAJ` | `UnknownReadFailure`, 3,100 ms | `getaddrinfo EAI_AGAIN mongo1` | `14-no-maj-read-primary.json` |
| Secondary read of `BASE-MAJ` | `Present`, 120 ms | `BASE-MAJ`, `T102`, `Cancelled`, version `2` | `15-no-maj-read-secondary.json` |
| Write `NO-MAJ-ONE`, `w: 1` | `UnknownWriteOutcome`, 3,102 ms | `getaddrinfo EAI_AGAIN mongo1` | `16-no-maj-write-one.json` |
| Write `NO-MAJ-MAJ`, `w: "majority"` | `UnknownWriteOutcome`, 3,103 ms | `getaddrinfo EAI_AGAIN mongo1` | `17-no-maj-write-majority.json` |
| Verify `BASE-MAJ` | `UnknownReadFailure`, 3,096 ms | `getaddrinfo EAI_AGAIN mongo1` | `18-no-maj-verify.json` |

**Repeat after confirming step-down.** At `20:25:47 UTC`, `mongo2` reported itself as `SECONDARY` with health `1`. Both other members were unreachable with health `0` (`13b-after-stepdown.json`). The reads used the same ID again. The writes used fresh IDs so both rounds could be checked after recovery.

| Action | Outcome | Returned document or error | Saved output |
| --- | --- | --- | --- |
| Primary read of `BASE-MAJ`, `local` | `UnknownReadFailure`, 3,107 ms | `getaddrinfo EAI_AGAIN mongo1` | `14b-confirmed-primary.json` |
| Secondary read of `BASE-MAJ`, `local` | `Present`, 110 ms | `BASE-MAJ`, `T102`, `Cancelled`, version `2` | `15b-confirmed-secondary.json` |
| Write `NO-MAJ-ONE-02`, `w: 1` | `UnknownWriteOutcome`, 3,107 ms | `getaddrinfo EAI_AGAIN mongo1` | `16b-confirmed-write-one.json` |
| Write `NO-MAJ-MAJ-02`, `w: "majority"` | `UnknownWriteOutcome`, 3,110 ms | `getaddrinfo EAI_AGAIN mongo1` | `17b-confirmed-write-majority.json` |
| Verify `BASE-MAJ`, primary with majority read concern | `UnknownReadFailure`, 3,105 ms | `getaddrinfo EAI_AGAIN mongo1` | `18b-confirmed-verify.json` |

Changing only the read preference was enough to retrieve `BASE-MAJ` from the surviving secondary. Changing the write concern to `1` did not help because the client still needed a primary to accept the insert. The failed verification also shows why a read error must stay unknown: the secondary had just returned that same document.

### Recovery

At `20:26:59 UTC`, `rs0` reported `Ready`. `mongo2` was primary again, with `mongo1` and `mongo3` as secondaries. All three had health `1` (`19-recovery-status.json`).

## Read-only verification

The first version of `compareChange` handled `null` and compared `_id`. Three checks passed and four failed. A wrong trip, a wrong status, a different version and a missing version all returned `PresentMatches` because the ID still matched (`20-check-id-only.txt`).

After adding strict comparisons for `tripId`, `status` and `sourceVersion`, all seven checks passed (`21-check-complete.txt`). A successful lookup that returns `null` gives `AbsentAtVerification`. If the read itself fails, the supplied wrapper returns `UnknownReadFailure` before calling the comparison function.

The new majority write `RECOVERED-01` was acknowledged in 122 ms (`22-recovered-write.json`). Each ID was then read from the primary using majority read concern. Full output is in `23-verification.txt`.

| Operation ID | Earlier write outcome | Verification result | What the read showed |
| --- | --- | --- | --- |
| `BASE-MAJ` | `Acknowledged` | `PresentMatches` | The original majority write survived. |
| `BASE-ONE` | `Acknowledged` | `PresentMatches` | This particular write survived with only one acknowledgement requested. |
| `FAILOVER-01` | `Acknowledged` | `PresentMatches` | The first write after stopping `mongo1` matched. |
| `FAILOVER-02` | `Acknowledged` | `PresentMatches` | The write after confirming the election also matched. |
| `ACK-ALL` | `UnknownWriteOutcome` | `PresentMatches` | All four fields matched after the acknowledgement timeout. |
| `NO-MAJ-ONE` | `UnknownWriteOutcome` | `AbsentAtVerification` | No document was found for this ID. |
| `NO-MAJ-MAJ` | `UnknownWriteOutcome` | `AbsentAtVerification` | No document was found for this ID. |
| `NO-MAJ-ONE-02` | `UnknownWriteOutcome` | `AbsentAtVerification` | The repeat with `w: 1` was also absent when checked. |
| `NO-MAJ-MAJ-02` | `UnknownWriteOutcome` | `AbsentAtVerification` | The repeat with majority acknowledgement was also absent when checked. |
| `RECOVERED-01` | `Acknowledged` | `PresentMatches` | A new cancellation could be written and verified after recovery. |
| `NEVER-SENT` | No write attempted | `AbsentAtVerification` | The unwritten control returned no document. |

The same verification found `ACK-ALL` and returned no document for `NEVER-SENT`. The original `ACK-ALL` error still makes sense: the write asked for three acknowledgements while only two members were online. The later majority read showed that the expected cancellation had survived.

## Application policy

PostgreSQL owns the timetable and booking decisions. Journey search uses a copy of the timetable.

| Operation | Freshness or consistency needed | During an outage | What the user sees | After recovery | Reason |
| --- | --- | --- | --- | --- | --- |
| Journey search | The latest available timetable and the time it was updated. | Show the last available timetable with an update warning. | “Last updated at [time]. Recent cancellations may be missing.” | Apply missed timetable changes from PostgreSQL and refresh the results. | The surviving secondary returned `BASE-MAJ` in 110 ms. It could only serve changes it had already copied. |
| Ticket purchase | Current trip status and availability from PostgreSQL. | Pause new purchases. Keep the request ID for a purchase already submitted. | “Booking temporarily unavailable” for a new purchase, or “Checking booking status” for an interrupted one. | Look up the original request before confirming or retrying the purchase. | `ACK-ALL` timed out but was found after recovery. Starting over with a new purchase ID could process the same purchase twice. |
| Reporting | Complete figures up to a known cutoff. | Keep the last completed report available and pause updates. | The report shows the date and time its figures cover. | Process the changes since the cutoff, then publish the updated report. | A failed read during an outage could otherwise make a report count missing data as zero. |

## AI second opinion

**Prompt to ChatGPT**

> Review the comparison function and the `ACK-ALL` results below. What does the write timeout establish, and what does the primary read establish? Suggest one small check missing from the seven supplied tests.
>
> ```javascript
> function compareChange(actual, expected) {
>   if (actual === null) {
>     return 'AbsentAtVerification';
>   }
>
>   const matches =
>     actual._id === expected._id &&
>     actual.tripId === expected.tripId &&
>     actual.status === expected.status &&
>     actual.sourceVersion === expected.sourceVersion;
>
>   return matches ? 'PresentMatches' : 'PresentConflicts';
> }
> ```
>
> The write requested `w: 3` with `wtimeout: 2000`. It returned `UnknownWriteOutcome`, code `64`, `WriteConcernFailed`, `waiting for replication timed out`, and `n: 1`. The following primary read used local read concern and returned `Present` with `{"_id":"ACK-ALL","tripId":"T102","status":"Cancelled","sourceVersion":2}`. The full outputs are in `10-ack-all-write.json` and `11-ack-all-read.json`.

**Reviewer's suggestion**

The timeout shows that the requested acknowledgements did not arrive in time. The primary read shows that the notice was present there at the time of the read. The supplied tests cover a different numeric version and a missing version. Try the string `"2"` against the expected number `2` to check whether the comparison also catches a change in type.

**Prediction before the extra check**

The ID, trip and status should match. The version has a different type, so the expected result is `PresentConflicts`.

**Actual output** (`24-ai-type-check.txt`)

```json
{"expectedVersion":2,"actualVersion":"2","outcome":"PresentConflicts"}
```

**Decision**

Kept strict equality for `sourceVersion`. The comparison caught the wrong type even though the other three fields matched. This check used in-memory documents. The majority read after recovery is what confirmed that the stored `ACK-ALL` notice matched.