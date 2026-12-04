load("/scripts/lecture05/journey_queries.js");

const journeyCollection = db.getSiblingDB("mobility").journey_search;
const targetTrip = "LAB05-T-OK";

function resetFixture() {
  load("/scripts/lecture05/reset.js");
}

function updateTrip(fields, documentId) {
  const filter = {
    _id: documentId ?? /^LAB05:/,
    "departures.tripId": targetTrip
  };

  return journeyCollection.updateMany(
    filter,
    { $set: fields },
    { arrayFilters: [{ "trip.tripId": targetTrip }] }
  );
}

function showSearch(destination, start = "06:00", end = "07:00") {
  const rows = search(
    "CPH",
    "STOP-NORREPORT",
    destination,
    ISODate(`2026-10-02T${start}:00Z`),
    ISODate(`2026-10-02T${end}:00Z`)
  );

  print(`${destination}, ${start}-${end}`);
  printjson(rows.map(row => ({
    tripId: row.tripId,
    departureUtc: row.departureUtc,
    arrivalUtc: row.arrivalUtc
  })));
}

function showCopies() {
  printjson(journeyCollection.aggregate([
    { $match: { _id: /^LAB05:/ } },
    { $unwind: "$departures" },
    { $match: { "departures.tripId": targetTrip } },
    {
      $project: {
        toStopId: 1,
        tripId: "$departures.tripId",
        status: "$departures.status"
      }
    },
    { $sort: { _id: 1 } }
  ]).toArray());
}

const cancelled = { "departures.$[trip].status": "Cancelled" };

print("1. Cancel every copy, search, then repeat the same update");
resetFixture();
printjson(updateTrip(cancelled));
showSearch("STOP-AIRPORT");
printjson(updateTrip(cancelled));

print("2. Cancel only A, inspect both searches, then repair C");
resetFixture();
printjson(updateTrip(cancelled, "LAB05:A"));
showSearch("STOP-AIRPORT");
showSearch("STOP-CENTRAL");
showCopies();

printjson(updateTrip(cancelled, "LAB05:C"));
showSearch("STOP-AIRPORT");
showSearch("STOP-CENTRAL");
showCopies();

print("3. Move every copy to 07:05-07:25");
resetFixture();
printjson(updateTrip({
  "departures.$[trip].departureUtc": ISODate("2026-10-02T07:05:00Z"),
  "departures.$[trip].arrivalUtc": ISODate("2026-10-02T07:25:00Z")
}));

for (const destination of ["STOP-AIRPORT", "STOP-CENTRAL"]) {
  showSearch(destination, "06:00", "07:00");
  showSearch(destination, "07:00", "08:00");
}

print("4. Change the displayed price for CPH / LINE-M2");
resetFixture();
printjson(journeyCollection.updateMany(
  {
    _id: /^LAB05:/,
    cityId: "CPH",
    routeId: "LINE-M2",
    price: NumberDecimal("36.00"),
    currency: "DKK"
  },
  { $set: { price: NumberDecimal("40.00") } }
));

printjson(journeyCollection.find(
  { _id: /^LAB05:/ },
  { cityId: 1, routeId: 1, price: 1, currency: 1 }
).sort({ _id: 1 }).toArray());