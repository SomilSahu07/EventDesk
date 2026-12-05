import React, { useEffect, useState } from "react";
import { createRoot } from "react-dom/client";
import {
  request,
  roles,
  samples,
  categories,
  date,
  start,
  seat,
  Brand,
  Photo,
  Dialog,
  Account,
  Editor,
} from "./common";
import styles from "./desk.css?inline";

// Keep the opening screen independent of a second, render-blocking download.
const sheet = document.createElement("style");
sheet.textContent = styles;
document.head.appendChild(sheet);

function App({ initial, selected }) {
  const [catalogue, setCatalogue] = useState(initial ? "ready" : "loading");
  const [switching, setSwitching] = useState(false);
  const demo = Boolean(sessionStorage.getItem("preview"));
  const [person, setPerson] = useState(initial?.person || null),
    [page, navigate] = useState("Discover"),
    [panel, setPanel] = useState(selected ? { type: "event", title: selected.title, event: selected } : null),
    [events, setEvents] = useState(initial?.events || []),
    [rows, setRows] = useState([]),
    [error, fail] = useState(""),
    [busy, wait] = useState(false);
  const [search, find] = useState(""),
    [category, filter] = useState(""),
    [past, setPast] = useState(false),
    [choice, pick] = useState(null);
  const staff = person && person.role !== roles[0],
    admin = person?.role === roles[2];
  const pages = [
    "Discover",
    ...(person ? ["My tickets", "Inbox"] : []),
    ...(staff ? ["Manage", "Reports"] : []),
    ...(admin ? ["Members"] : []),
  ];
  async function run(action) {
    if (busy || switching) return;
    wait(true);
    fail("");
    try {
      await action();
    } catch (e) {
      fail(e.message);
    } finally {
      wait(false);
    }
  }
  function open(value) {
    pick(null);
    fail("");
    setPanel(value);
  }
  async function load(target = page) {
    const path = {
      "My tickets": "tickets",
      Inbox: "inbox",
      Reports: "staff/reports",
      Members: "admin",
    }[target];
    const list = await request("events");
    const data = path ? await request(path) : [];
    setEvents(list);
    setCatalogue("ready");
    setRows(data);
    navigate(target);
  }
  async function startCatalogue() {
    const session = () => sessionStorage.getItem("preview") || sessionStorage.getItem("ticket");
    const token = session();
    setCatalogue("loading");
    const deadline = Date.now() + 120000;
    // Initial reads run independently of sign-in. Ignore results from the old session.
    for (let attempt = 0; session() === token; attempt++) {
      try {
        const [profile, list] = await Promise.all([
          token ? request("profile") : null,
          request("events"),
        ]);
        if (session() !== token) return;
        setPerson(profile);
        setEvents(list);
        setCatalogue("ready");
        return;
      } catch (e) {
        if (session() !== token) return;
        if (![502, 503, 504].includes(e.status) || Date.now() >= deadline) {
          setCatalogue("failed");
          return;
        }
        await new Promise(resolve => setTimeout(resolve, attempt < 2 ? 3000 : 10000));
      }
    }
  }
  useEffect(() => { if (!initial) startCatalogue(); }, []);

  async function chooseDemo(role, title) {
    if (busy || switching) return;
    setSwitching(true);
    try {
      const next = await request("preview", "POST", { value: role });
      sessionStorage.setItem("preview", next.token);
      // Reset private screens and filters without downloading the page again.
      if (!next.events) return location.reload();
      const selected = next.events.find(e => e.title === title);
      root.render(<App key={Date.now()} initial={next} selected={selected} />);
    } catch (e) {
      fail(e.message);
      setSwitching(false);
    }
  }
  const event = events.find((e) => e.id === panel?.event?.id) || panel?.event;
  const full = event && event.booked.length >= event.capacity;
  const upcoming = (e) => start(e) > new Date();
  const directory = events.filter(
    (e) =>
      (page === "Manage"
        ? e.manage
        : e.status === "Published" && upcoming(e) !== past) &&
      (!category || e.category === category) &&
      (e.title + " " + e.venue).toLowerCase().includes(search.toLowerCase()),
  );
  const auth = (options = {}) => open({ type: "account", ...options });
  const detail = (e) => open({ type: "event", title: e.title, event: e });
  const change = (path, method, body) =>
    run(async () => {
      await request(path, method, body);
      open(null);
      await load();
    });
  const cancel = (id, t) => {
    if (confirm("Cancel this registration?"))
      change("events/" + id + "/ticket/" + t.id, "DELETE");
  };
  const accountTitle = panel?.code
    ? "Save your recovery code"
    : panel?.mode === "reset"
      ? "Reset password"
      : panel?.mode === "register"
        ? "Create account"
        : panel?.staff
          ? "Staff sign-in"
          : event
            ? "Sign in to book"
            : "Welcome back";
  const booking = () =>
    run(async () => {
      try {
        const t = await request(
          "events/" + event.id + "/reserve" + (choice ? "?seat=" + choice : ""),
          "POST",
        );
        open({
          type: "success",
          title:
            t.state === "Confirmed"
              ? "Booking confirmed"
              : "You’re on the waitlist",
          text: event.title + (t.seat ? " · Seat " + seat(t.seat) : ""),
        });
      } finally {
        pick(null);
        await load();
      }
    });
  return (
    <div className="layout">
      <aside>
        <Brand />
        <small>XYZ Events Pvt Ltd</small>
        <nav>
          {pages.map((name) => (
            <button
              key={name}
              aria-current={page === name}
              onClick={() =>
                run(async () => {
                  find("");
                  filter("");
                  await load(name);
                })
              }
            >
              {name}
            </button>
          ))}
        </nav>
        <footer>
          {person ? (
            <>
              <button
                onClick={() => open({ type: "profile", title: "Your profile" })}
              >
                {person.name}
                <small>{person.role}</small>
              </button>
              <button
                onClick={() => {
                  sessionStorage.removeItem(demo ? "preview" : "ticket");
                  location.reload();
                }}
              >
                {demo ? "Exit demo" : "Sign out"}
              </button>
            </>
          ) : (
            <>
              <button onClick={() => auth()}>Sign in</button>
              <button onClick={() => auth({ staff: true })}>
                Staff sign-in
              </button>
            </>
          )}
        </footer>
      </aside>
      <main>
        <header>
          <span>Event workspace</span>
          {person ? (
            <b>{person.role}</b>
          ) : (
            <div>
              <button onClick={() => auth()}>Sign in</button>{" "}
              <button
                className="primary"
                onClick={() => auth({ mode: "register" })}
              >
                Create account
              </button>
            </div>
          )}
        </header>
        <div className="preview-bar">
          <div>
            <strong>{switching ? "Opening demo…" : demo ? "Evaluator demo active" : "Try the evaluator demo"}</strong>
            <small>{demo ? "Sample data only · resets within 30 minutes" : "Explore all three roles with sample data. No sign-in needed."}</small>
          </div>
          <select aria-label="Evaluator demo role" disabled={switching || busy}
            value={demo ? person?.role || "" : ""}
            onChange={e => chooseDemo(e.target.value)}>
            <option value="" disabled>Choose demo role</option>
            {roles.map(role => <option key={role}>{role}</option>)}
          </select>
          {demo && <button onClick={() => {
            sessionStorage.removeItem("preview");
            location.reload();
          }}>Exit demo</button>}
        </div>
        <section>
          <h1>
            {page === "Discover"
              ? "Explore events"
              : page === "Manage"
                ? "Manage events"
                : page}
          </h1>
          {!panel && error && <p role="alert">{error}</p>}
          {["Discover", "Manage"].includes(page) && (
            <>
              <div className="filters">
                <input
                  aria-label="Search"
                  placeholder="Search by event, city or venue"
                  value={search}
                  onChange={(e) => find(e.target.value)}
                />
                <select
                  aria-label="Category"
                  value={category}
                  onChange={(e) => filter(e.target.value)}
                >
                  <option value="">All categories</option>
                  {categories.map((c) => (
                    <option key={c}>{c}</option>
                  ))}
                </select>
                {page === "Manage" ? (
                  <button
                    className="primary"
                    onClick={() => open({ type: "edit", title: "New event" })}
                  >
                    Create event
                  </button>
                ) : (
                  <select
                    aria-label="Date"
                    value={past ? "Past" : "Upcoming"}
                    onChange={(e) => setPast(e.target.value === "Past")}
                  >
                    <option>Upcoming</option>
                    <option>Past</option>
                  </select>
                )}
              </div>
              {catalogue === "loading" && <p role="status">
                {demo ? "Restoring demo…" : "Checking live events. You can try a sample booking now."}
              </p>}
              {catalogue === "failed" && <p role="alert">Couldn’t load events. <button disabled={busy} onClick={startCatalogue}>Try again</button></p>}
              <div className="gallery">
                {!demo && !past && catalogue !== "ready" && !events.length && samples
                  .filter(e => (!category || e.category === category) &&
                    (e.title + " " + e.venue).toLowerCase().includes(search.toLowerCase()))
                  .map(e => (
                    <button className="card" key={e.title} disabled={busy || switching}
                      onClick={() => chooseDemo("Participant", e.title)}>
                      <Photo event={e} />
                      <div>
                        <small>Sample event</small>
                        <h2>{e.title}</h2>
                        <p>{e.venue}</p>
                        <summary>Try a demo booking ↗</summary>
                      </div>
                    </button>
                  ))}
                {directory.map((e) => (
                  <button className="card" key={e.id} onClick={() => detail(e)}>
                    <Photo event={e} />
                    <div>
                      <small>{date(e)}</small>
                      <h2>{e.title}</h2>
                      <p>{e.venue}</p>
                      <summary>
                        {e.mine ||
                          (e.status !== "Published"
                            ? e.status
                            : !upcoming(e)
                              ? "Ended"
                              : e.booked.length === e.capacity
                                ? e.waiting
                                  ? "Full · " + e.waiting + " waiting"
                                  : "Full · Join waitlist"
                                : e.capacity -
                                  e.booked.length +
                                  " seats available")}{" "}
                        <b>↗</b>
                      </summary>
                    </div>
                  </button>
                ))}
              </div>
              {catalogue === "ready" && !directory.length && !busy && <p>No matching events.</p>}
            </>
          )}
          {page === "My tickets" &&
            rows.map((t) => (
              <article key={t.id}>
                <div>
                  <b>{t.title}</b>
                  <p>
                    {date(t)} · {t.state}
                    {t.seat ? " · " + seat(t.seat) : ""}
                    {t.present ? " · Attended" : ""}
                  </p>
                </div>
                {upcoming(t) && t.state !== "Cancelled" && (
                  <button onClick={() => cancel(t.programmeId, t)}>
                    Cancel booking
                  </button>
                )}
              </article>
            ))}
          {page === "Inbox" &&
            rows.map((message, i) => <article key={i}>{message}</article>)}
          {["My tickets", "Inbox", "Reports"].includes(page) &&
            !rows.length && <p>No entries yet.</p>}
          {page === "Reports" && (
            <div className="scroll">
              <table>
                <thead>
                  <tr>
                    {[
                      "Event",
                      "Capacity",
                      "Confirmed",
                      "Waiting",
                      "Cancelled",
                      "Attended",
                    ].map((x) => (
                      <th key={x}>{x}</th>
                    ))}
                  </tr>
                </thead>
                <tbody>
                  {[
                    ...rows,
                    {
                      title: "Total",
                      ...Object.fromEntries(
                        [
                          "capacity",
                          "confirmed",
                          "waiting",
                          "cancelled",
                          "attended",
                        ].map((k) => [
                          k,
                          rows.reduce((sum, r) => sum + r[k], 0),
                        ]),
                      ),
                    },
                  ].map((r) => (
                    <tr key={r.id || "total"}>
                      {[
                        "title",
                        "capacity",
                        "confirmed",
                        "waiting",
                        "cancelled",
                        "attended",
                      ].map((k) => (
                        <td key={k}>{r[k]}</td>
                      ))}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
          {page === "Members" && (
            <>
              <form
                className="filters"
                onSubmit={(e) => {
                  e.preventDefault();
                  change("admin/hours/" + e.target.hours.value, "PUT");
                }}
              >
                <label>
                  Reminder window in hours
                  <input
                    name="hours"
                    type="number"
                    min="1"
                    max="168"
                    defaultValue={rows.hours}
                    required
                  />
                </label>
                <button>Save settings</button>
              </form>
              {rows.people.map((u) => (
                <article key={u.id}>
                  <div>
                    {u.name}
                    <small>{u.email}</small>
                  </div>
                  <select
                    aria-label={"Role for " + u.name}
                    disabled={person.id === u.id}
                    value={u.role}
                    onChange={(e) => {
                      if (confirm("Change role for " + u.email + "?"))
                        change("admin/role/" + u.id, "PUT", {
                          value: e.target.value,
                        });
                    }}
                  >
                    {roles.map((r) => (
                      <option key={r}>{r}</option>
                    ))}
                  </select>
                  {person.id !== u.id && (
                    <button
                      onClick={() => {
                        if (
                          confirm(
                            "Delete " +
                              u.email +
                              "? Past tickets will be anonymised and their events will transfer to you.",
                          )
                        )
                          change("admin/member/" + u.id, "DELETE");
                      }}
                    >
                      Delete member
                    </button>
                  )}
                </article>
              ))}
            </>
          )}
        </section>
      </main>
      {panel && (
        <Dialog
          key={panel.type}
          title={panel.title || accountTitle}
          close={() => open(null)}
        >
          {error && <p role="alert">{error}</p>}
          <fieldset disabled={busy || switching}>
            {panel.type === "account" && (
              <Account
                loading={busy}
                panel={panel}
                open={open}
                run={run}
                login={async (result) => {
                  sessionStorage.setItem("ticket", result.token);
                  setPerson(result.person);
                  open({
                    type: "success",
                    title: "Successfully signed in",
                    text: result.person.name + " · " + result.person.role,
                    event,
                  });
                  await load().catch(() => setCatalogue("failed"));
                }}
              />
            )}
            {panel.type === "success" && (
              <div className="receipt">
                <p>{panel.text}</p>
                <button
                  className="primary"
                  onClick={() => (event ? detail(event) : open(null))}
                >
                  {event ? "Return to event" : "Continue"}
                </button>
              </div>
            )}
            {panel.type === "profile" && (
              <form
                onSubmit={(e) => {
                  e.preventDefault();
                  const value = e.target.display.value;
                  run(async () => {
                    setPerson(await request("profile", "PUT", { value }));
                    open(null);
                    await load();
                  });
                }}
              >
                <label>
                  Display name
                  <input name="display" defaultValue={person.name} required />
                </label>
                <button>Save profile</button>
                <button
                  type="button"
                  onClick={() =>
                    run(async () =>
                      open({
                        ...panel,
                        ...(await request("profile/code", "POST")),
                      }),
                    )
                  }
                >
                  Replace recovery code
                </button>
                {panel.code && <code>{panel.code}</code>}
              </form>
            )}
            {panel.type === "edit" && (
              <Editor
                event={event}
                save={(d) =>
                  change(
                    event ? "staff/" + event.id : "staff",
                    event ? "PUT" : "POST",
                    d,
                  )
                }
              />
            )}
            {panel.type === "event" && (
              <>
                <Photo event={event} />
                <p>
                  {event.venue}
                  <br />
                  {date(event)}
                </p>
                <p>
                  {event.booked.length} of {event.capacity} booked ·{" "}
                  {event.status}
                  {event.waiting > 0 && " · " + event.waiting + " waiting"}
                </p>
                {event.status === "Published" && upcoming(event) && (
                  <>
                    {event.numbered && (
                      <>
                        <div className="stage">Stage</div>
                        <div className="seats">
                          {Array.from(
                            { length: event.capacity },
                            (_, i) => i + 1,
                          ).map((n) => (
                            <button
                              key={n}
                              disabled={
                                event.booked.includes(n) ||
                                !!staff ||
                                !!event.mine
                              }
                              className={
                                event.booked.includes(n) ? "taken" : ""
                              }
                              aria-pressed={choice === n}
                              onClick={() =>
                                person ? pick(n) : auth({ event })
                              }
                            >
                              {seat(n)}
                            </button>
                          ))}
                        </div>
                        <small>
                          Grey seats are booked. Confirm to reserve your
                          selection.
                        </small>
                      </>
                    )}
                    {!staff &&
                      (event.mine ? (
                        <p>{event.mine}</p>
                      ) : (
                        <button
                          className="primary"
                          disabled={
                            !!person && !full && event.numbered && !choice
                          }
                          onClick={() => (person ? booking() : auth({ event }))}
                        >
                          {!person
                            ? "Sign in to book"
                            : full
                              ? "Join waitlist"
                              : choice
                                ? "Confirm " + seat(choice)
                                : event.numbered
                                  ? "Choose a seat"
                                  : "Book now"}
                        </button>
                      ))}
                  </>
                )}
                {event.manage && (
                  <div className="filters">
                    {upcoming(event) && event.status !== "Cancelled" && (
                      <button
                        onClick={() =>
                          open({ type: "edit", title: "Edit event", event })
                        }
                      >
                        Edit
                      </button>
                    )}
                    {(event.status === "Draft"
                      ? upcoming(event)
                        ? ["Publish", "Delete"]
                        : ["Delete"]
                      : event.status === "Published" && upcoming(event)
                        ? ["Cancel"]
                        : []
                    ).map((action) => (
                      <button
                        key={action}
                        onClick={() => {
                          if (confirm(action + " " + event.title + "?"))
                            change("staff/" + event.id + "/" + action, "POST");
                        }}
                      >
                        {action} event
                      </button>
                    ))}
                    <button
                      onClick={() =>
                        run(async () =>
                          open({
                            type: "list",
                            event,
                            title: "Participant list",
                            list: await request("staff/" + event.id),
                          }),
                        )
                      }
                    >
                      Roster
                    </button>
                  </div>
                )}
              </>
            )}
            {panel.type === "list" &&
              (!panel.list.length ? (
                <p>No registrations.</p>
              ) : (
                panel.list.map((t) => (
                  <article key={t.id}>
                    <div>
                      {t.name}
                      <small>
                        {t.email} · {t.state} {t.seat && seat(t.seat)}
                      </small>
                    </div>
                    {t.state === "Confirmed" && (
                      <button
                        onClick={() =>
                          change(
                            "staff/" +
                              event.id +
                              "/attendance/" +
                              t.id +
                              "?present=" +
                              !t.present,
                            "PUT",
                          )
                        }
                      >
                        {t.present ? "Undo check-in" : "Check in"}
                      </button>
                    )}
                    {upcoming(event) && t.state !== "Cancelled" && (
                      <button onClick={() => cancel(event.id, t)}>
                        Cancel booking
                      </button>
                    )}
                  </article>
                ))
              ))}
          </fieldset>
        </Dialog>
      )}
    </div>
  );
}
const root = createRoot(document.getElementById("root"));
root.render(<App />);
