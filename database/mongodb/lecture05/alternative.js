const mobility = db.getSiblingDB("mobility");
const byTrip = mobility.journey_search_by_trip;

const fixtureIds = ["A", "B", "C", "D", "E", "F"].map(id => `LAB05:${id}`);
const journeys = mobility.journey_search.find({ _id: { $in: fixtureIds } });

for (const journey of journeys) {
  for (const departure of journey.departures) {
    const identity = [
      journey.cityId,
      journey.routeId,
      journey.serviceDate,
      journey.fromStopId,
      journey.toStopId,
      departure.tripId
    ];

    const row = {
      _id: "LAB05:" + JSON.stringify(identity),
      cityId: journey.cityId,
      routeId: journey.routeId,
      serviceDate: journey.serviceDate,
      fromStopId: journey.fromStopId,
      toStopId: journey.toStopId,
      price: journey.price,
      currency: journey.currency,
      schemaVersion: journey.schemaVersion,
      ...departure
    };

    byTrip.replaceOne({ _id: row._id }, row, { upsert: true });
  }
}

printjson({
  departureDocuments: byTrip.countDocuments({ _id: /^LAB05:/ }),
  copiesOfTargetTrip: byTrip.countDocuments({ tripId: "LAB05-T-OK" })
});