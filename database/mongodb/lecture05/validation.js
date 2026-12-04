const journeys = db.getSiblingDB("mobility").journey_search;

function expectValidationError(id, changeDocument) {
  const document = journeys.findOne({ _id: "LAB05:A" });
  document._id = id;
  changeDocument(document);

  try {
    journeys.insertOne(document);
  } catch (error) {
    if (error.code !== 121) throw error;
    print(`${id}: rejected as expected, error ${error.code}`);
    return;
  }

  throw new Error(`${id}: MongoDB accepted an invalid document`);
}

expectValidationError("LAB05:INVALID-DATE", document => {
  document.departures[0].departureUtc = "2026-10-02T06:20:00Z";
});

expectValidationError("LAB05:INVALID-SEATS", document => {
  document.departures[0].availableSeats = NumberInt(-1);
});