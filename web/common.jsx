import React, { useEffect, useRef, useState } from "react";
export const roles = ["Participant", "Event Organiser", "Super Admin"];
export const categories = [
  "Music",
  "Dance",
  "Cinema",
  "Workshop",
  "Conference",
  "Training",
  "Hackathon",
  "Webinar",
  "Culture",
  "Sports",
];
export const start = (e) => new Date(e.start + "Z");
export const date = (e) =>
  start(e).toLocaleString("en-IN", { dateStyle: "medium", timeStyle: "short" });
export const seat = (n) =>
  String.fromCharCode(65 + Math.floor((n - 1) / 8)) + (((n - 1) % 8) + 1);
export async function request(path, method = "GET", body, signal) {
  const key = sessionStorage.getItem("preview") ? "preview" : "ticket";
  const token = sessionStorage.getItem(path === "preview" ? "preview" : key);
  const response = await fetch("/api/" + path, {
    method,
    signal,
    headers: {
      "Content-Type": "application/json",
      ...(token ? { Authorization: "Bearer " + token } : {}),
    },
    body: JSON.stringify(body),
  });
  const data = await response.json().catch(() => null);
  if (response.status === 401 && token && token === (sessionStorage.getItem("preview") || sessionStorage.getItem("ticket"))) {
    sessionStorage.removeItem(key);
    if (key === "preview") alert("Your demo ended. Choose a role to start again.");
    location.reload();
  }
  if (!response.ok) {
    const error = Error(
      data?.error ||
        (response.status === 401
          ? "Check your email and password."
          : "Request failed (" + response.status + ")."),
    );
    error.status = response.status;
    throw error;
  }
  return data;
}
export function Brand() {
  return (
    <strong className="brand">
      Event<i>Desk</i>
    </strong>
  );
}
export const samples = [
  { title: "Campus Placement Seminar", category: "Training", venue: "University Auditorium, Indore" },
  { title: "Excel for Office Work", category: "Workshop", venue: "IT Training Centre, Pune" },
  { title: "IPL Auction", category: "Sports", venue: "Student Hall, Mumbai" },
  { title: "Music Concert", category: "Music", venue: "Open Air Theatre, Bengaluru" },
  { title: "College Hackathon", category: "Hackathon", venue: "Innovation Lab, Hyderabad" },
  { title: "Presentation Skills Workshop", category: "Training", venue: "Business Centre, Gurugram" },
  { title: "Career Guidance Session", category: "Training", venue: "College Seminar Hall, Lucknow" },
  { title: "Team Leadership Conference", category: "Conference", venue: "Convention Centre, Chennai" },
];

export function Photo({ event }) {
  const match = samples.findIndex(
    (sample) => sample.title.toLowerCase() === event.title.trim().toLowerCase(),
  );
  const fallback = {
    Training: 0,
    Sports: 2,
    Hackathon: 4,
    Conference: 7,
    Webinar: 5,
  };
  const extra = match >= 0 ? match : fallback[event.category];
  const tile = categories.indexOf(event.category);
  return (
    <div
      className="photo"
      style={
        extra === 2
          ? {
              backgroundImage: "url(/auction.jpg)",
              backgroundSize: "cover",
              backgroundPosition: "center",
            }
          : extra !== undefined
            ? {
                backgroundImage: "url(/programmes.jpg)",
                backgroundSize: "200% 400%",
                backgroundPosition:
                  (extra % 2 ? "right " : "left ") +
                  (Math.floor(extra / 2) * 100) / 3 +
                  "%",
              }
            : tile >= 0 && tile < 4
              ? {
                  backgroundImage: "url(/shows.jpg)",
                  backgroundPosition:
                    (tile % 2 ? "right" : "left") +
                    " " +
                    (tile < 2 ? "top" : "bottom"),
                }
              : undefined
      }
    >
      <span>{event.category}</span>
    </div>
  );
}
export function Dialog({ title, close, children }) {
  const ref = useRef();
  useEffect(() => {
    ref.current.showModal();
  }, []);
  return (
    <dialog ref={ref} aria-label={title} onCancel={close}>
      <button className="close" aria-label="Close" onClick={close}>
        ×
      </button>
      <Brand />
      <h2>{title}</h2>
      {children}
    </dialog>
  );
}
async function signIn(body) {
  const controller = new AbortController();
  const timeout = setTimeout(() => controller.abort(), 100000);
  try {
    const result = await request("account/login", "POST", body, controller.signal);
    if (!result?.token || !result.person) throw Error("Incomplete sign-in response. Please try again.");
    return result;
  } catch (error) {
    if (controller.signal.aborted || [502, 503, 504].includes(error.status))
      throw Error("Sign-in took too long. Try again, or close this window and choose a demo role.");
    throw error;
  } finally {
    clearTimeout(timeout);
  }
}

function SignInWait() {
  const [seconds, setSeconds] = useState(0);
  useEffect(() => {
    const start = Date.now();
    const timer = setInterval(() => setSeconds(Math.floor((Date.now() - start) / 1000)), 1000);
    return () => clearInterval(timer);
  }, []);
  return (
    <small className="sign-in-wait" role="status">
      {seconds < 5 ? "Checking your details…" : seconds < 60
        ? "Still connecting. The first sign-in after inactivity can take about a minute."
        : "Still waiting for the server. You can retry if the request times out."}
      {seconds >= 5 && <span aria-hidden="true"> ({seconds}s)</span>}
    </small>
  );
}

export function Account({ panel, open, run, login, loading }) {
  const [email, setEmail] = useState(""),
    [visible, show] = useState(false),
    [role, choose] = useState(roles[1]);
  const mode = panel.mode || "login";
  const [signingIn, setSigningIn] = useState(false);
  function change(next) {
    show(false);
    open({ ...panel, mode: next, code: null });
  }
  if (panel.code)
    return (
      <>
        <p>Save your single-use recovery code privately.</p>
        <code>{panel.code}</code>
        <button onClick={() => change("login")}>Continue to sign in</button>
      </>
    );
  return (
    <>
      {panel.event && <p>{panel.event.title}</p>}
      {mode !== "reset" && (
        <div className="switch">
          {(panel.staff ? roles.slice(1) : ["login", "register"]).map((k) => (
            <button
              key={k}
              aria-pressed={panel.staff ? role === k : mode === k}
              onClick={() => {
                if (panel.staff) choose(k);
                change(panel.staff ? "login" : k);
              }}
            >
              {k === "login"
                ? "Sign in"
                : k === "register"
                  ? "Create account"
                  : k}
            </button>
          ))}
        </div>
      )}
      <form
        key={mode}
        onSubmit={(ev) => {
          ev.preventDefault();
          const body = Object.fromEntries(new FormData(ev.currentTarget));
          run(async () => {
            if (mode !== "login") {
              const result = await request("account/" + mode, "POST", body);
              return open({ ...panel, code: result.code });
            }
            setSigningIn(true);
            const result = await signIn(body).finally(() => setSigningIn(false));
            if (panel.staff && result.person.role !== role)
              throw Error(
                "This account is assigned to " + result.person.role + ".",
              );
            await login(result);
          });
        }}
      >
        {mode === "register" && (
          <label>
            Full name
            <input name="name" autoComplete="name" required maxLength={80} />
          </label>
        )}
        <label>
          Email
          <input
            name="email"
            type="email"
            autoComplete="username"
            required
            value={email}
            onChange={(e) => setEmail(e.target.value)}
          />
        </label>
        {mode === "reset" && (
          <label>
            Recovery code
            <input name="code" required />
          </label>
        )}
        <div>
          <label htmlFor="password">
            {mode === "login" ? "Password" : "New password"}
          </label>
          <div className="password">
            <input
              id="password"
              name="password"
              type={visible ? "text" : "password"}
              required
              autoComplete={
                mode === "login" ? "current-password" : "new-password"
              }
            />
            <button
              type="button"
              aria-label={visible ? "Hide password" : "Show password"}
              onClick={() => show(!visible)}
            >
              {visible ? "Hide" : "◉ Show"}
            </button>
          </div>
        </div>
        {mode !== "login" && (
          <small>
            10+ characters including uppercase, lowercase, a number and a
            symbol.
          </small>
        )}
        {signingIn && <SignInWait />}
        {loading && !signingIn && <small role="status">Connecting…</small>}
        <button className="primary" disabled={loading} aria-busy={signingIn}>
          {signingIn ? <><span className="waiting-ring" aria-hidden="true" />Signing in…</> : mode === "register"
            ? "Create account"
            : mode === "reset"
              ? "Reset password"
              : panel.staff
                ? "Sign in as " + role
                : "Sign in"}
        </button>
        {mode !== "register" && (
          <button
            type="button"
            onClick={() => change(mode === "login" ? "reset" : "login")}
          >
            {mode === "login" ? "Forgot password?" : "Back to sign in"}
          </button>
        )}
      </form>
    </>
  );
}
export function Editor({ event, save }) {
  const fixed = event?.booked.length > 0 || event?.waiting > 0;
  const local =
    event &&
    new Date(start(event) - start(event).getTimezoneOffset() * 60000)
      .toISOString()
      .slice(0, 16);
  return (
    <form
      onSubmit={(ev) => {
        ev.preventDefault();
        const d = Object.fromEntries(new FormData(ev.currentTarget));
        save({
          ...d,
          start: new Date(d.start).toISOString(),
          numbered: fixed ? event.numbered : d.numbered === "yes",
          capacity: Number(d.capacity),
        });
      }}
    >
      {["Title", "Venue"].map((k) => (
        <label key={k}>
          {k}
          <input
            required
            name={k.toLowerCase()}
            maxLength={120}
            defaultValue={event?.[k.toLowerCase()]}
          />
        </label>
      ))}
      <label>
        Category
        <select name="category" defaultValue={event?.category}>
          {categories.map((c) => (
            <option key={c}>{c}</option>
          ))}
        </select>
      </label>
      <label>
        Local start
        <input
          type="datetime-local"
          name="start"
          defaultValue={local}
          required
        />
      </label>
      {fixed && (
        <small>
          Seating and capacity are locked while anyone is booked or waitlisted.
        </small>
      )}
      <label>
        Seating
        <select
          name="numbered"
          disabled={fixed}
          defaultValue={event?.numbered ? "yes" : "no"}
        >
          <option value="no">General admission</option>
          <option value="yes">Numbered seats</option>
        </select>
      </label>
      <label>
        Capacity
        <input
          type="number"
          name="capacity"
          min="1"
          required
          readOnly={fixed}
          defaultValue={event?.capacity || 32}
        />
      </label>
      <button className="primary">
        {event ? "Save changes" : "Save draft"}
      </button>
    </form>
  );
}
