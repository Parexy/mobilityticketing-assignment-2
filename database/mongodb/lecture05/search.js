load("/scripts/lecture05/journey_queries.js");

printjson(search(
  "CPH",
  "STOP-NORREPORT",
  "STOP-AIRPORT",
  ISODate("2026-10-02T06:00:00Z"),
  ISODate("2026-10-02T07:00:00Z")
));