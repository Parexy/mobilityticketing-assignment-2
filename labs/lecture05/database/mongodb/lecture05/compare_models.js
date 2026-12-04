load("/scripts/lecture05/journey_queries.js");
load("/scripts/lecture05/search_cases.js");

print("Embedded model");
const embedded = runSearchCases(search);

print("One departure per document");
const flat = runSearchCases(searchByTrip);

// Sort field names so MongoDB's field ordering doesn't affect the comparison.
// Canonical Extended JSON preserves BSON types such as Decimal128 and Date.
function canonicalRows(rows) {
  return rows.map(row => {
    const sorted = Object.fromEntries(
      Object.keys(row).sort().map(key => [key, row[key]])
    );
    return EJSON.stringify(sorted, { relaxed: false });
  });
}

for (let i = 0; i < embedded.length; i++) {
  const original = JSON.stringify(canonicalRows(embedded[i]));
  const alternative = JSON.stringify(canonicalRows(flat[i]));

  if (original !== alternative) {
    throw new Error(`Different result fields in search case ${i + 1}`);
  }
}

print("PASS: both models returned the same fields and values for all six searches.");

const trips = db.getSiblingDB("mobility").journey_search_by_trip;
const cancelled = trips.updateMany(
  { _id: /^LAB05:/, tripId: "LAB05-T-OK" },
  { $set: { status: "Cancelled" } }
);

printjson(cancelled);

printjson(trips.find(
  { tripId: "LAB05-T-OK" },
  { _id: 0, tripId: 1, toStopId: 1, status: 1 }
).sort({ toStopId: 1 }).toArray());

for (const destination of ["STOP-AIRPORT", "STOP-CENTRAL"]) {
  const rows = searchByTrip(
    "CPH", "STOP-NORREPORT", destination,
    ISODate("2026-10-02T06:00:00Z"),
    ISODate("2026-10-02T07:00:00Z")
  );

  if (rows.length !== 0) {
    throw new Error(`Cancelled trip still appears for ${destination}`);
  }
  print(`PASS after cancellation: ${destination} returned []`);
}