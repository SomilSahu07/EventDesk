const assert = require("assert");
const password = process.env.AdminPassword;
async function api(path, token, method = "GET", data) {
  const r = await fetch("http://127.0.0.1:5096/api/" + path, {
    method,
    headers: {
      "Content-Type": "application/json",
      ...(token ? { Authorization: "Bearer " + token } : {}),
    },
    body: JSON.stringify(data),
  });
  if (!r.ok) throw Error(path + " " + r.status);
  return r.json().catch(() => null);
}
async function login(email) {
  return (await api("account/login", null, "POST", { email, password })).token;
}
(async () => {
  const a = await login(process.env.AdminEmail);
  assert.equal((await api("admin", a)).people.length, 1);
  assert.deepEqual(await api("events"), []);
  await api("admin/hours/2", a, "PUT");
  assert.equal((await api("admin", a)).hours, 2);
  const email = "organiser@example.test";
  const registration = await api("account/register", null, "POST", {
    email,
    password,
    name: "Host",
  });
  const original = registration.token;
  assert.equal(registration.person.role, "Participant");
  assert.match(registration.code, /^[0-9A-F]{40}$/);
  assert.deepEqual(await api("profile", original), registration.person);
  await assert.rejects(api("admin", original), /403/);
  const profile = await api("profile", original, "PUT", {
    value: "Event Host",
  });
  assert.equal(profile.name, "Event Host");
  await api("admin/role/" + profile.id, a, "PUT", { value: "Event Organiser" });
  await assert.rejects(api("profile", original), /401/);
  const h = await login(email);
  const people = [];
  for (let i = 0; i < 2; i++) {
    const email = "u" + Date.now() + "@example.test";
    const { code } = await api("account/register", null, "POST", {
      email,
      password,
      name: "Tester",
    });
    await api("account/reset", null, "POST", { email, password, code });
    people.push(await login(email));
  }
  const details = {
    title: "Recital",
    venue: "Hall",
    category: "Music",
    start: new Date(Date.now() + 3600000),
    capacity: 1,
    numbered: true,
  };
  const draft = await api("staff", a, "POST", details);
  await assert.rejects(api("staff/" + draft, h), /403/);
  await api("staff/" + draft + "/Delete", a, "POST");
  const id = await api("staff", h, "POST", details);
  await api("staff/" + id, h, "PUT", { ...details, venue: "Studio" });
  assert.deepEqual(await api("events"), []);
  await api("staff/" + id + "/Publish", h, "POST");
  const path = "events/" + id;
  assert.equal((await api("events"))[0].venue, "Studio");
  await assert.rejects(api(path + "/reserve?seat=1", null, "POST"), /401/);
  const layout = { ...details, venue: "Studio", numbered: false };
  await api("staff/" + id, h, "PUT", layout);
  assert.equal((await api("events"))[0].numbered, false);
  await api("staff/" + id, a, "PUT", { ...layout, numbered: true });
  const race = await Promise.allSettled(
    people.map((t) => api(path + "/reserve?seat=1", t, "POST")),
  );
  assert.equal(race.filter((r) => r.status === "fulfilled").length, 1);
  const winner = race.findIndex((r) => r.status === "fulfilled"),
    next = people[1 - winner];
  assert.match(race[1 - winner].reason.message, /409/);
  await assert.rejects(api(path + "/reserve", people[winner], "POST"), /409/);
  assert.equal(
    (await api(path + "/reserve", next, "POST")).state,
    "Waitlisted",
  );
  assert.equal((await api("events"))[0].waiting, 1);
  await assert.rejects(api("staff/" + id, h, "PUT", layout), /409/);
  const [ticket] = await api("tickets", people[winner]);
  await api(path + "/ticket/" + ticket.id, people[winner], "DELETE");
  const [promoted] = await api("tickets", next);
  assert.equal(promoted.seat, 1);
  await api(
    "staff/" + id + "/attendance/" + promoted.id + "?present=true",
    h,
    "PUT",
  );
  assert.equal(
    (await api("staff/reports", a)).find((x) => x.id === id).attended,
    1,
  );
  assert((await api("inbox", next)).some((x) => x.includes("Upcoming")));
  await assert.rejects(api("admin", next), /403/);
  assert.equal((await api("staff/" + id, h)).length, 2);
  await api("staff/" + id + "/Cancel", h, "POST");
  assert.equal((await api("tickets", next))[0].state, "Cancelled");
  assert((await api("inbox", next)).some((x) => x.includes("Event cancelled")));
  const general = await api("staff", h, "POST", {
    ...details,
    numbered: false,
  });
  await api("staff/" + general + "/Publish", h, "POST");
  assert.equal(
    (await api("events/" + general + "/reserve", next, "POST")).state,
    "Confirmed",
  );
  const [active] = await api("tickets", next);
  await api("events/" + general + "/ticket/" + active.id, h, "DELETE");
  assert.equal((await api("tickets", next))[0].state, "Cancelled");
  const member = await api("profile", next);
  await api("admin/member/" + member.id, a, "DELETE");
  await assert.rejects(api("profile", next), /401/);
  const preview = async (value, token) =>
    (await api("preview", token, "POST", { value })).token;
  const guest = await preview("Participant", a);
  await assert.rejects(api("admin", guest), /403/);
  const show = (await api("events", guest))[0];
  await api("events/" + show.id + "/reserve?seat=1", guest, "POST");
  const organiser = await preview("Event Organiser", guest);
  assert.equal((await api("events", organiser))[0].booked.length, 1);
  const demoAdmin = await preview("Super Admin", organiser);
  for (const token of [guest, organiser, demoAdmin]) {
    assert.equal((await api("profile", token)).name, "Somil");
  }
  await api("admin/hours/7", demoAdmin, "PUT");
  assert.equal((await api("admin", demoAdmin)).hours, 7);
  assert.equal((await api("admin", a)).hours, 2);
  assert.equal((await api("admin", await preview("Super Admin"))).hours, 24);
  console.log(
    "Account, roles, competition, promotion, reminders and attendance passed",
  );
})();
