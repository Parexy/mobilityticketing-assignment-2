const journeys = db.getSiblingDB("mobility").journey_search;
const original = journeys.findOne({ _id: "LAB05:A" });

if (!original || !original.departures.length) {
  throw new Error("LAB05:A is missing or has no departures.");
}

function measure(count) {
  const document = {
    ...original,
    _id: "LAB05:GROWTH",
    departures: Array.from({ length: count }, (_, i) => ({
      ...original.departures[0],
      tripId: `LAB05-GROWTH-${i}`
    }))
  };

  journeys.replaceOne({ _id: document._id }, document, { upsert: true });

  return journeys.aggregate([
    { $match: { _id: document._id } },
    {
      $project: {
        _id: 0,
        departures: { $size: "$departures" },
        bytes: { $bsonSize: "$$ROOT" }
      }
    }
  ]).toArray()[0];
}

const small = measure(100);
const large = measure(1000);

printjson(small);
printjson(large);
print(`Size ratio: ${(large.bytes / small.bytes).toFixed(2)}x`);