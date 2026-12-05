// Run from the published app directory, with no reachable SQL Server.
const assert = require("node:assert/strict");
const { spawn } = require("node:child_process");
const { setTimeout: delay } = require("node:timers/promises");

module.exports = async function testStartup() {
  const url = "http://127.0.0.1:5097";
  const app = spawn("dotnet", ["EventDesk.dll", "--urls", url], {
    env: {
      ...process.env,
      ASPNETCORE_ENVIRONMENT: "Production",
      ConnectionStrings__Desk: "Server=127.0.0.1,1;Database=Offline;Connect Timeout=1",
    },
    stdio: "ignore",
  });
  try {
    let home;
    for (let i = 0; i < 40 && !home; i++) {
      await delay(250);
      home = await fetch(url).catch(() => null);
    }
    assert(home?.ok, "Home page must open without SQL");
    const html = await home.text();
    assert.match(html, /Opening EventDesk/);
    assert.doesNotMatch(html, /rel="stylesheet"/, "Opening screen must paint without a CSS request");
    const live = await fetch(url + "/api/events");
    assert(live.status >= 500, "Do not substitute demo events for live data");
    const demo = await fetch(url + "/api/preview", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ value: "Participant" }),
    });
    const { token, events: initial, person } = await demo.json();
    assert.equal(person.role, "Participant");
    assert(initial.length === 8 && initial.every(event => !event.manage));
    const events = await fetch(url + "/api/events", {
      headers: { Authorization: "Bearer " + token },
    });
    assert(events.ok);
    assert.deepEqual(await events.json(), initial);
    console.log("Page and evaluator demo available with SQL offline");
  } finally {
    app.kill();
  }
};
