-- Design persistent storage for published dispatch plans in lab07.
-- Include the plan identity, time window, publication time and displayed values.
-- The contract defines behavior; the table layout is your choice.
create table lab07.published_plans (
    id text primary key,
    from_utc timestamptz not null,
    to_utc timestamptz not null,
    published_at_utc timestamptz not null,
    rows_json jsonb not null,

    check (btrim(id) <> ''),
    check (to_utc > from_utc),
    check (to_utc - from_utc <= interval '24 hours'),
    check (jsonb_typeof(rows_json) = 'array')
);