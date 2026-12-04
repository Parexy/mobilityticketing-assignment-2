CREATE OR REPLACE FUNCTION lab09.book(
    p_request_id text,
    p_passenger_id text,
    p_trip_id text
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
    WHERE id = p_trip_id
      AND status = 'Scheduled'
      AND reserved_seats < capacity;

    IF NOT FOUND THEN
        RAISE EXCEPTION 'Trip % is unavailable', p_trip_id;
    END IF;

    RETURN v_booking_id;
END;
$$;