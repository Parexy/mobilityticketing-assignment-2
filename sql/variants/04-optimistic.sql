CREATE OR REPLACE FUNCTION lab09.book_if_observed(
    p_request_id text,
    p_passenger_id text,
    p_trip_id text,
    p_observed integer
)
RETURNS bigint
LANGUAGE plpgsql
AS $$
DECLARE
    v_booking_id bigint;
BEGIN
    UPDATE lab09.trips
    SET reserved_seats = reserved_seats + 1
    WHERE id = p_trip_id
      AND status = 'Scheduled'
      AND reserved_seats < capacity
      AND reserved_seats = p_observed;

    IF NOT FOUND THEN
        RAISE EXCEPTION 'Trip % changed or is unavailable', p_trip_id;
    END IF;

    INSERT INTO lab09.bookings (request_id, passenger_id, trip_id)
    VALUES (p_request_id, p_passenger_id, p_trip_id)
    RETURNING id INTO v_booking_id;

    RETURN v_booking_id;
END;
$$;

CREATE OR REPLACE FUNCTION lab09.book(
    p_request_id text,
    p_passenger_id text,
    p_trip_id text
)
RETURNS bigint
LANGUAGE plpgsql
AS $$
DECLARE
    v_observed integer;
BEGIN
    SELECT reserved_seats INTO v_observed
    FROM lab09.trips
    WHERE id = p_trip_id;

    RETURN lab09.book_if_observed(
        p_request_id, p_passenger_id, p_trip_id, v_observed
    );
END;
$$;