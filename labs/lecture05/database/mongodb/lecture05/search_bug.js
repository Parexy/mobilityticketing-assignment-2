const journeys = db.getSiblingDB("mobility").journey_search;

const stops = {
  cityId: "CPH",
  fromStopId: "STOP-NORREPORT",
  toStopId: "STOP-AIRPORT"
};

const windowUtc = {
  $gte: ISODate("2026-10-02T06:00:00Z"),
  $lt: ISODate("2026-10-02T07:00:00Z")
};

const broken = {
  ...stops,
  "departures.status": "Scheduled",
  "departures.departureUtc": windowUtc
};

const fixed = {
  ...stops,
  departures: {
    $elemMatch: {
      status: "Scheduled",
      departureUtc: windowUtc
    }
  }
};

function matchingIds(query) {
  return journeys.find(query, { _id: 1 }).sort({ _id: 1 }).toArray();
}

print("Broken query:");
printjson(matchingIds(broken));

print("Departures in document B:");
printjson(journeys.findOne({ _id: "LAB05:B" }).departures);

print("Fixed query:");
printjson(matchingIds(fixed));