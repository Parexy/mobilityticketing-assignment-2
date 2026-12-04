# Lecture 9 – Concurrent bookings

A and B were two psql sessions. Both used Read Committed unless a different level is listed. The last two columns show what was in the database after each run.

## 1. Booking the last seat

| Run | What A and B did | Wait or error point | SQLSTATE / error | Bookings left | Reserved seats |
|---|---|---|---|---|---|
| Unsafe write | Both read 0. A wrote 1 and committed. B wrote 1 from its earlier read and committed. | No wait observed | Both bookings succeeded | 1: unsafe-A, 3: unsafe-B | T-LAST: 1 |
| Increment without capacity condition | Both read 0. A incremented and committed. B tried to increment to 2 and rolled back. | A had already committed | 23514, trips_check | 1: unsafe-A | T-LAST: 1 |

Both sessions read 0, so both wrote back 1. Each also inserted a booking. That explains the two booking rows and the counter of 1. BEGIN and COMMIT kept each passenger’s changes together, but B still used the number it read before A booked. The check passed because 1 was within the trip’s capacity.

Changing the update to reserved_seats + 1 made B try to store 2. PostgreSQL stopped it at the update, before the insert. If the insert had already committed separately, the extra booking would still be there.

The first paste joined BEGIN to the passenger IDs, so the test was repeated one command at a time. Running the write scripts again after commit gave 23505 for the duplicate IDs. The extra COMMIT gave warning 25P01 because the transaction had already ended.

## 2. Conditional update

**Prediction.** B should wait for A. If A takes the last seat, B should get an error. If A rolls back, B should get the seat.

| Run | What A and B did | Wait or error point | SQLSTATE / error | Bookings left | Reserved seats |
|---|---|---|---|---|---|
| Conditional update, A commits | A booked the seat and committed. B found the trip unavailable and rolled back. | B waited at the trip update until A committed. | P0001, trip unavailable | 1: request-A | T-LAST: 1 |
| Conditional update, A rolls back | A received ID 1 and rolled back. B received ID 2 and committed. | B waited at the trip update until A rolled back. | None | 2: request-B | T-LAST: 1 |

The update checks the status and the number of seats before adding 1. A separate read can be out of date by the time the update runs. If the update changes zero rows, the trip could be full, cancelled or missing.

## 3. Row, table and advisory locks

| Run | What A and B did | Wait or error point | SQLSTATE / error | Bookings left | Reserved seats |
|---|---|---|---|---|---|
| Row lock, A commits | A booked T-LAST. B requested it. A committed, then B failed and rolled back. | B (1381) waited for A (1366) at SELECT FOR UPDATE | P0001, trip unavailable | 1: row-A | T-LAST: 1 |
| Row lock, A rolls back | A received ID 1. B waited. A rolled back, then B booked and committed. | B (1381) waited for A (1366) at SELECT FOR UPDATE | None | 2: row-B | T-LAST: 1 |
| Row lock, different trips | A booked T-LAST. B booked T-OTHER and committed before A committed. | B finished while A held the lock on T-LAST. | None | 1: different-A on T-LAST, 2: different-B on T-OTHER | 1 each |
| Table lock, different trips | A booked T-LAST. B requested T-OTHER. A committed, then B finished and committed. | B (1381) waited for A (1366) at LOCK TABLE | None | 1: different-A on T-LAST, 2: different-B on T-OTHER | 1 each |
| Table lock, A commits | A booked T-LAST. B requested it. A committed, then B failed and rolled back. | B (1381) waited for A (1366) at LOCK TABLE | P0001, trip unavailable | 1: table-A | T-LAST: 1 |
| Table lock, A rolls back | A received ID 1. B waited. A rolled back, then B booked and committed. | B (1381) waited for A (1366) at LOCK TABLE | None | 2: table-B | T-LAST: 1 |
| Advisory lock, A commits | A booked T-LAST and committed. B found it full and rolled back. | B waited for the advisory lock until A committed. | P0001, trip unavailable | 1: adv-A | T-LAST: 1 |
| Advisory rollback attempt on a full fixture | The previous booking was still present. Both calls failed and both transactions rolled back. | Blocker query returned 0 rows | P0001 in both sessions | 1: adv-A from the previous run | T-LAST: 1 |
| Advisory lock, A rolls back after reset | A received ID 1. B waited. A rolled back, then B booked and committed. | B (1381) waited for A (1366), event advisory | None | 2: adv-B | T-LAST: 1 |
| Unsafe path bypasses advisory lock | A took key (9009, 1). B read 0. A booked the seat. B attempted its update. A committed, then B wrote 1 and committed. | B (1381) waited for A (1366) at the update, event transactionid | None | 1: adv-A, 2: bypass-B | T-LAST: 1 |
| Row locks in opposite order | A locked T-LAST. B locked T-OTHER. A requested T-OTHER, then B requested T-LAST. PostgreSQL aborted B and A acquired T-OTHER. | A (1366) waited on B (1381), while B waited on A. | B: 40P01, deadlock detected | 0 | 0 on all four trips |
| Row locks in the same order | Both sessions locked T-LAST first and T-OTHER second. Both committed. | B waited on T-LAST until A committed, then acquired both rows in order. | None | 0 | 0 on all four trips |

The difference was easiest to see on T-OTHER. With the row lock, B booked it and committed while A still had T-LAST open. With the table lock, B had to wait for A even though T-OTHER had two free seats. The longer A stayed open, the longer B waited.

The advisory lock used 9009 with a key for each trip: T-LAST = 1, T-TWO = 2, T-CANCELLED = 3 and T-OTHER = 4. In the first rollback attempt, T-LAST was already full from the previous run. After a reset, the blocker query showed B waiting on the advisory lock as expected.

The unsafe script could read 0 while A held the advisory lock because it never asked for that lock. B only got stuck when it reached the row A had updated. Once A committed, B still had 0 saved, so it wrote 1 and added a second booking.

In the deadlock run, process 1381 was waiting on transaction 889 and process 1366 was waiting on transaction 893. Each session needed the row the other one held. Taking T-LAST first in both sessions let A finish before B took either row. After a deadlock, the whole transaction needs to start again so the reads and locks are repeated.

## 4. Checking the count before writing

| Run | What A and B did | Wait or error point | SQLSTATE / error | Bookings left | Reserved seats |
|---|---|---|---|---|---|
| Optimistic check on T-TWO | A and B both read 0. A booked and committed. B used its saved 0, failed and rolled back. | A had committed before B tried the update. | B: P0001, Trip T-TWO changed or is unavailable | 1: opt-A | T-TWO: 1 of 2 |
| Optimistic retry on T-TWO | B started a new transaction, called book with the same request ID and committed. | No competing transaction | None | 1: opt-A, 2: opt-B | T-TWO: 2 of 2 |
| Optimistic check on T-LAST, A commits | Both sessions read 0. A booked the last seat and committed. B used its saved 0, failed and rolled back. | B waited at the trip update until A committed. | B: P0001, Trip T-LAST changed or is unavailable | 1: opt-A, passenger-A | T-LAST: 1 of 1 |
| Optimistic check on T-LAST, A rolls back | Both sessions read 0. A received ID 1 and rolled back. B used its saved 0, received ID 2 and committed. | B waited at the trip update until A rolled back. | None | 2: opt-B, passenger-B | T-LAST: 1 of 1 |

B got the same error on T-TWO and T-LAST. The inspection showed the difference: T-TWO still had a free seat. B’s saved count was 0 and the database count was 1. Reading again was enough to book the second seat. On T-LAST, A’s commit filled the trip. When A rolled back instead, B’s saved 0 still matched and the booking went through.

Both the conditional and optimistic updates can wait for another writer. The extra count check means the optimistic version can also need a retry when there is room left. It would miss a count going from 0 to 1 and back to 0. A version number increased on every relevant change would catch that.

## 5. Repeatable Read and Serializable

| Run | What A and B did | Wait or error point | SQLSTATE / error | Bookings left | Reserved seats |
|---|---|---|---|---|---|
| Unsafe write at Repeatable Read | Both read 0. A booked and committed. B failed at the update, rolled back and retried the whole transaction. B read 1, skipped the write and committed. | No wait. A had committed before B attempted the update. | B: 40001, could not serialize access due to concurrent update | 1: iso-A, passenger-A | T-LAST: 1 of 1 |
| Unsafe write at Serializable | Both read 0. A booked and committed. B failed at the update, rolled back and retried the whole transaction. B read 1, skipped the write and committed. | No wait. A had committed before B attempted the update. | B: 40001, could not serialize access due to concurrent update | 1: iso-A, passenger-A | T-LAST: 1 of 1 |

Both runs stopped at line 6 of unsafe-write.sql. B had read can_book=t. Retrying just the write would keep that old decision. Once B started over, the read returned can_book=f and the script skipped the booking.

These runs looked the same because both passengers updated the same trip row. Repeatable Read can still allow write skew: two transactions can read the same rows, change different rows, and together break a rule that depends on both. Serializable prevents that outcome. This test only covered the shared seat counter. [PostgreSQL 17, Table 13.1](https://www.postgresql.org/docs/17/transaction-iso.html)

The retry limit would be three attempts in total. After 40001, start over with the same request ID, read availability again and repeat the writes if a seat is free. If the trip has filled up, tell the passenger it is sold out. If all three attempts hit 40001, ask them to try again later. Payment belongs outside this loop because a database rollback would not undo a charge.

## 6. Repeated requests

| Run | What A and B did | Wait or error point | SQLSTATE / error | Bookings left | Reserved seats |
|---|---|---|---|---|---|
| Replay after the last seat was booked | A booked T-LAST with replay-1 and committed ID 1. In a new transaction A sent the same request, received ID 1 again and committed. | No competing transaction | None | 1: replay-1, passenger-A | T-LAST: 1 of 1 |
| Request ID reused for a different passenger | After A committed replay-1, B sent it for passenger-B on T-LAST. B rolled back after the error. | No competing transaction | P0001: Request replay-1 already has different booking details | 1: replay-1, passenger-A, T-LAST | T-LAST: 1, all others: 0 |
| Request ID reused for a different trip | B sent replay-1 for passenger-A on T-OTHER. B rolled back after the error. | No competing transaction | P0001: Request replay-1 already has different booking details | 1: replay-1, passenger-A, T-LAST | T-LAST: 1, T-OTHER: 0, all others: 0 |
| Concurrent replay, A commits | A received ID 1. B sent the same request before A committed. After A committed, B returned ID 1 and committed. | B waited on the unique request ID | None | 1: repeat-A, passenger-A | T-TWO: 1 of 2 |
| Concurrent replay, A rolls back | A received ID 1. B sent the same request. A rolled back, then B returned ID 2 and committed. | B waited on the unique request ID | None | 2: repeat-A, passenger-A | T-TWO: 1 of 2 |

The second call on T-LAST returned ID 1 even though the trip was full. Changing the passenger or trip gave a details error and left the original booking alone. On T-TWO, both sessions got ID 1 when A committed. When A rolled back, its ID 1 disappeared and only B’s ID 2 remained.

A lookup alone would let two sessions see the same request ID as available. The unique constraint handles that race. Two different request IDs can still try to take the last seat, so the function also needs the capacity check.

The supplied checks covered full, cancelled and missing trips, a replay after cancellation, changed request details and rollback after the function returned an ID.

```text
Checking the booking function in one session. Concurrent cases are in README.md.
BEGIN
SET
TRUNCATE TABLE
UPDATE 4
CREATE FUNCTION
DO
ROLLBACK
Single-session checks passed. Existing experiment data was restored.
```

## 7. AI second opinion

Reviewer: ChatGPT (Codex, GPT-6).

### Review prompt

Review the PostgreSQL 17 schema, booking function and two-session trace below. Find one concurrency case the trace misses. Give an exact A/B schedule that can run against the fixture, explain what assumption it tests, and predict the wait, errors, final bookings and counters.

```sql
CREATE TABLE lab09.trips (
    id text PRIMARY KEY,
    status text NOT NULL CHECK (status IN ('Scheduled', 'Cancelled')),
    capacity integer NOT NULL CHECK (capacity > 0),
    reserved_seats integer NOT NULL DEFAULT 0,
    CHECK (reserved_seats >= 0 AND reserved_seats <= capacity)
);

CREATE TABLE lab09.bookings (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    request_id text NOT NULL UNIQUE CHECK (length(request_id) > 0),
    passenger_id text NOT NULL CHECK (length(passenger_id) > 0),
    trip_id text NOT NULL REFERENCES lab09.trips(id),
    booked_at timestamptz NOT NULL DEFAULT now()
);

INSERT INTO lab09.trips (id, status, capacity) VALUES
    ('T-LAST', 'Scheduled', 1),
    ('T-TWO', 'Scheduled', 2),
    ('T-CANCELLED', 'Cancelled', 1),
    ('T-OTHER', 'Scheduled', 2);
```

```sql
CREATE OR REPLACE FUNCTION lab09.book(
    p_request_id text, p_passenger_id text, p_trip_id text
)
RETURNS bigint
LANGUAGE plpgsql
AS $$
DECLARE
    v_booking_id bigint;
    v_existing lab09.bookings%ROWTYPE;
BEGIN
    INSERT INTO lab09.bookings (request_id, passenger_id, trip_id)
    VALUES (p_request_id, p_passenger_id, p_trip_id)
    ON CONFLICT (request_id) DO NOTHING
    RETURNING id INTO v_booking_id;

    IF NOT FOUND THEN
        SELECT * INTO STRICT v_existing
        FROM lab09.bookings
        WHERE request_id = p_request_id;

        IF v_existing.passenger_id IS DISTINCT FROM p_passenger_id
           OR v_existing.trip_id IS DISTINCT FROM p_trip_id THEN
            RAISE EXCEPTION 'Request % already has different booking details',
                p_request_id;
        END IF;
        RETURN v_existing.id;
    END IF;

    UPDATE lab09.trips
    SET reserved_seats = reserved_seats + 1
    WHERE id = p_trip_id AND status = 'Scheduled'
      AND reserved_seats < capacity;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'Trip % is unavailable', p_trip_id;
    END IF;
    RETURN v_booking_id;
END;
$$;
```

Observed schedule and output:

```text
A: BEGIN ISOLATION LEVEL READ COMMITTED; -> BEGIN
A: SELECT lab09.book('repeat-A','passenger-A','T-TWO'); -> 1
B: BEGIN ISOLATION LEVEL READ COMMITTED; -> BEGIN
B: SELECT lab09.book('repeat-A','passenger-A','T-TWO'); -> waited
A: COMMIT; -> COMMIT
B: pending call returned 1
B: COMMIT; -> COMMIT
B: \i /lab/sql/inspect.sql
T-TWO: capacity 2, reserved_seats 1, booking_count 1, counts_agree t
Other three trips: reserved_seats 0, booking_count 0, counts_agree t
Booking: 1 | repeat-A | passenger-A | T-TWO
```

### AI suggestion and prediction

Test whether a concurrent caller can reuse an uncommitted request ID for a different trip. Reset. At Read Committed, A calls book('review-1','passenger-A','T-LAST') and leaves the transaction open. B calls book('review-1','passenger-A','T-OTHER') in its own transaction. Commit A while B waits. The unique request ID should make B wait even though the trip rows differ. After A commits, B should see the stored trip and raise P0001 for different booking details. Roll back B and inspect. Only A’s booking should remain, with one seat reserved on T-LAST and zero on T-OTHER.

### Expected result (reconstructed after the run)

B should wait like it did when both sessions booked T-TWO. This time the trips are different. Once A commits, review-1 belongs to T-LAST, so B should get the same details error as in the earlier test. T-OTHER should still have both seats free.

### Actual result

| Run | What A and B did | Wait or error point | SQLSTATE / error | Bookings left | Reserved seats |
|---|---|---|---|---|---|
| AI review: same request, different trips | A received ID 1 for T-LAST. B requested T-OTHER with the same request ID. A committed, then B failed and rolled back. | B waited for A to finish at the request-ID insert | B: P0001, Request review-1 already has different booking details | 1: review-1, passenger-A, T-LAST | T-LAST: 1, T-OTHER: 0 |


A received booking ID 1. B called the function while A's transaction was open. After A committed, B returned:

```text
ERROR:  P0001: Request review-1 already has different booking details
CONTEXT:  PL/pgSQL function lab09.book(text,text,text) line 18 at RAISE
LOCATION:  exec_stmt_raise, pl_exec.c:3897
```

B rolled back. Final inspection:

```text
     id      |  status   | capacity | reserved_seats | booking_count | counts_agree
-------------+-----------+----------+----------------+---------------+--------------
 T-CANCELLED | Cancelled |        1 |              0 |             0 | t
 T-LAST      | Scheduled |        1 |              1 |             1 | t
 T-OTHER     | Scheduled |        2 |              0 |             0 | t
 T-TWO       | Scheduled |        2 |              0 |             0 | t
(4 rows)

 id | request_id | passenger_id | trip_id
----+------------+--------------+---------
  1 | review-1   | passenger-A  | T-LAST
(1 row)
```

### Conclusion

The AI suggested trying the same request ID on two trips while the first booking was still open. That covered a case the earlier test missed. B waited for A to commit, then got the same details error as before. The inspection showed one booking on T-LAST and both seats still free on T-OTHER. That matched the prediction, so the suggestion was accepted and the function could stay as it was. One case still to try is losing the connection just after commit, before the passenger gets the booking ID.
