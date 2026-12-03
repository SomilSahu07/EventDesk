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
  const a = await login("somil@eventdesk.com"),
    h = await login("org@eventdesk.com");
  await api("admin", a);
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
  const id = await api("staff", h, "POST", {
    title: "Recital",
    venue: "Hall",
    category: "Music",
    start: new Date(Date.now() + 3600000),
    capacity: 1,
    numbered: true,
  });
  await api("staff/" + id + "/Publish", h, "POST");
  const path = "events/" + id;
  const race = await Promise.allSettled(
    people.map((t) => api(path + "/reserve?seat=1", t, "POST")),
  );
  assert.equal(race.filter((r) => r.status === "fulfilled").length, 1);
  const winner = race.findIndex((r) => r.status === "fulfilled"),
    next = people[1 - winner];
  await api(path + "/reserve", next, "POST");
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
  console.log(
    "Account, roles, competition, promotion, reminders and attendance passed",
  );
})();
