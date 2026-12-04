function runSearchCases(searchFunction) {
  const origin = "STOP-NORREPORT";
  const airport = "STOP-AIRPORT";
  const at = (day, time) => ISODate(`2026-10-${day}T${time}:00Z`);

  const cases = [
    ["Normal search", origin, airport, "02", "06:00", "07:00", ["LAB05-T-OK"]],
    ["End at 06:20", origin, airport, "02", "06:00", "06:20", []],
    ["Start at 06:20", origin, airport, "02", "06:20", "07:00", ["LAB05-T-OK"]],
    ["Reverse direction", airport, origin, "02", "06:00", "07:00", ["LAB05-T-E"]],
    ["Next day", origin, airport, "03", "06:00", "07:00", ["LAB05-T-F"]],
    ["Unknown destination", origin, "STOP-NO-MATCH", "02", "06:00", "07:00", []]
  ];

  const results = [];

  for (const [label, from, to, day, start, end, expected] of cases) {
    const rows = searchFunction("CPH", from, to, at(day, start), at(day, end));
    const actual = rows.map(row => row.tripId);

    if (JSON.stringify(actual) !== JSON.stringify(expected)) {
      throw new Error(`${label}: expected ${JSON.stringify(expected)}, got ${JSON.stringify(actual)}`);
    }

    print(`PASS ${label}: ${JSON.stringify(actual)}`);
    results.push(rows);
  }

  const invalidCases = [
    ["Equal times", origin, airport, "06:00", "06:00"],
    ["End before start", origin, airport, "07:00", "06:00"],
    ["Empty origin", "", airport, "06:00", "07:00"],
    ["Blank destination", origin, "  ", "06:00", "07:00"]
  ];

  for (const [label, from, to, start, end] of invalidCases) {
    try {
      searchFunction("CPH", from, to, at("02", start), at("02", end));
    } catch (error) {
      print(`PASS ${label}: ${error.message}`);
      continue;
    }

    throw new Error(`${label}: invalid input was accepted`);
  }

  return results;
}