function validateJourneyInputs(cityId, fromStopId, toStopId, start, end) {
  for (const [name, value] of Object.entries({ cityId, fromStopId, toStopId })) {
    if (typeof value !== "string" || value.trim() === "") {
      throw new Error(`${name} must be a non-empty string`);
    }
  }

  for (const value of [start, end]) {
    if (!(value instanceof Date) || !Number.isFinite(value.getTime())) {
      throw new Error("start and end must be valid dates");
    }
  }

  if (end <= start) {
    throw new Error("end must be later than start");
  }
}

function search(cityId, fromStopId, toStopId, start, end) {
  validateJourneyInputs(cityId, fromStopId, toStopId, start, end);

  return db.getSiblingDB("mobility").journey_search.aggregate([
    { $match: { cityId, fromStopId, toStopId } },

    { $unwind: "$departures" },

    {
      $match: {
        "departures.status": "Scheduled",
        "departures.departureUtc": { $gte: start, $lt: end }
      }
    },

    {
      $project: {
        _id: 0,
        cityId: 1,
        routeId: 1,
        fromStopId: 1,
        toStopId: 1,
        tripId: "$departures.tripId",
        departureUtc: "$departures.departureUtc",
        arrivalUtc: "$departures.arrivalUtc",
        availableSeats: "$departures.availableSeats",
        price: 1,
        currency: 1
      }
    },

    { $sort: { departureUtc: 1, tripId: 1, routeId: 1 } }
  ]).toArray();
}

function searchByTrip(cityId, fromStopId, toStopId, start, end) {
  validateJourneyInputs(cityId, fromStopId, toStopId, start, end);

  return db.getSiblingDB("mobility").journey_search_by_trip.find(
    {
      cityId,
      fromStopId,
      toStopId,
      status: "Scheduled",
      departureUtc: { $gte: start, $lt: end }
    },
    {
      _id: 0,
      cityId: 1,
      routeId: 1,
      fromStopId: 1,
      toStopId: 1,
      tripId: 1,
      departureUtc: 1,
      arrivalUtc: 1,
      availableSeats: 1,
      price: 1,
      currency: 1
    }
  ).sort({ departureUtc: 1, tripId: 1, routeId: 1 }).toArray();
}