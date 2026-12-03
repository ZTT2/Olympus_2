namespace Olympus_2.Services;

/// <summary>The one page the bedside remote serves (D157): pair with the code, then the patient and the buttons.</summary>
internal static class SimMedRemotePage
{
    public const string Html = """
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
<title>Sim Med bedside</title>
<style>
  :root { color-scheme: dark; --bg:#05080a; --panel:#0e1418; --line:#1f2a30; --text:#e6eef2; --dim:#8a9aa3;
          --hr:#3ddc84; --bp:#ff5a5f; --spo2:#36c5f0; --rr:#f2c94c; --focus:#ffffff; }
  * { box-sizing:border-box; }
  body { margin:0; background:var(--bg); color:var(--text); font:16px/1.4 system-ui,-apple-system,"Segoe UI",Roboto,sans-serif; }
  main { max-width:760px; margin:0 auto; padding:16px 16px calc(16px + env(safe-area-inset-bottom)); }
  h1 { font-size:20px; font-weight:600; margin:0 0 12px; }
  p { color:var(--dim); margin:0 0 12px; }
  button, input { font:inherit; color:inherit; }
  button { min-height:52px; padding:10px 14px; border-radius:10px; border:1px solid var(--line); background:var(--panel); text-align:left; }
  button:active { background:#18232a; }
  :focus-visible { outline:3px solid var(--focus); outline-offset:2px; }
  input { width:100%; min-height:52px; padding:10px 14px; border-radius:10px; border:1px solid var(--line); background:#000; }
  #pair input { font-size:32px; letter-spacing:.3em; text-align:center; font-variant-numeric:tabular-nums; }
  .row { display:flex; gap:8px; margin-top:8px; }
  .row > input { flex:1; }
  .monitor { display:grid; grid-template-columns:repeat(3,1fr); gap:1px; background:var(--line); border:1px solid var(--line); border-radius:12px; overflow:hidden; margin-bottom:12px; }
  .v { background:#000; padding:8px 10px; }
  .v b { display:block; font-size:34px; line-height:1.1; font-weight:600; font-variant-numeric:tabular-nums; }
  .v span { font-size:13px; color:var(--dim); }
  .hr b{color:var(--hr)} .bp b{color:var(--bp)} .spo2 b{color:var(--spo2)} .rr b,.co2 b{color:var(--rr)}
  .status { display:flex; justify-content:space-between; color:var(--dim); margin-bottom:8px; font-variant-numeric:tabular-nums; }
  #message { min-height:1.4em; color:var(--text); margin:8px 0 4px; }
  h2 { font-size:15px; font-weight:600; color:var(--dim); margin:18px 0 8px; }
  .grid { display:grid; grid-template-columns:repeat(auto-fill,minmax(150px,1fr)); gap:8px; }
  [hidden] { display:none !important; }
</style>
</head>
<body>
<main>
  <section id="pair">
    <h1>Sim Med bedside</h1>
    <p>Type the code shown on the instructor's console (Prepare › Devices).</p>
    <form id="pairForm">
      <input id="code" inputmode="numeric" autocomplete="one-time-code" maxlength="6" pattern="[0-9]{6}" aria-label="Pairing code" required>
      <div class="row"><button type="submit" style="flex:1;text-align:center">Pair</button></div>
    </form>
    <p id="pairError" role="alert"></p>
  </section>

  <section id="live" hidden>
    <div class="status"><span id="rhythm"></span><span id="clock"></span></div>
    <div class="monitor" aria-live="off">
      <div class="v hr"><span>HR</span><b id="hr">--</b></div>
      <div class="v bp"><span>BP</span><b id="bp">--</b></div>
      <div class="v spo2"><span>SpO₂</span><b id="spo2">--</b></div>
      <div class="v rr"><span>RR</span><b id="rr">--</b></div>
      <div class="v co2"><span>EtCO₂</span><b id="co2">--</b></div>
      <div class="v"><span>Temp</span><b id="temp">--</b></div>
    </div>
    <form id="orderForm" class="row">
      <input id="order" placeholder="Order: ketamine 1 mg/kg, intubate, hr 140" aria-label="Order" autocomplete="off">
      <button type="submit">Send</button>
    </form>
    <p id="message" role="status"></p>
    <div id="groups"></div>
  </section>
</main>
<script>
"use strict";
let token = sessionStorage.getItem("olympusRemote");
let shownActions = "";
const $ = id => document.getElementById(id);

async function call(method, path, body) {
  const headers = { "Content-Type": "application/json" };
  if (token) headers.Authorization = "Bearer " + token;
  const r = await fetch(path, { method, headers, body: body ? JSON.stringify(body) : undefined });
  return { status: r.status, data: await r.json().catch(() => ({})) };
}

$("pairForm").addEventListener("submit", async e => {
  e.preventDefault();
  const r = await call("POST", "/api/pair", { code: $("code").value });
  if (r.status === 200) { token = r.data.token; sessionStorage.setItem("olympusRemote", token); show(); }
  else { $("pairError").textContent = r.data.error || "Couldn't pair."; $("code").value = ""; }
});

$("orderForm").addEventListener("submit", async e => {
  e.preventDefault();
  const text = $("order").value.trim();
  if (!text) return;
  await send({ order: text });
  $("order").value = "";
});

async function send(body) {
  const r = await call("POST", "/api/action", body);
  if (r.status === 401) return unpair();
  if (r.status !== 202) $("message").textContent = r.data.error || "Not sent.";
}

function unpair() { token = null; sessionStorage.removeItem("olympusRemote"); $("live").hidden = true; $("pair").hidden = false; }
function show() { $("pair").hidden = true; $("live").hidden = false; poll(); }

function render(s) {
  $("clock").textContent = s.clock; $("rhythm").textContent = s.rhythm;
  $("hr").textContent = s.heartRate; $("bp").textContent = s.bloodPressure; $("spo2").textContent = s.spO2;
  $("rr").textContent = s.respiratoryRate; $("co2").textContent = s.etCo2; $("temp").textContent = s.temperature;
  $("message").textContent = s.lastMessage;
  const key = JSON.stringify(s.actions);
  if (key === shownActions) return;
  shownActions = key;
  const groups = $("groups"); groups.textContent = "";
  const byGroup = new Map();
  for (const a of s.actions) { if (!byGroup.has(a.group)) byGroup.set(a.group, []); byGroup.get(a.group).push(a); }
  for (const [name, actions] of byGroup) {
    const h = document.createElement("h2"); h.textContent = name; groups.append(h);
    const grid = document.createElement("div"); grid.className = "grid";
    for (const a of actions) {
      const b = document.createElement("button"); b.type = "button"; b.textContent = a.label;
      b.addEventListener("click", () => send({ id: a.id }));
      grid.append(b);
    }
    groups.append(grid);
  }
}

async function poll() {
  if (!token) return;
  try {
    const r = await call("GET", "/api/state");
    if (r.status === 401) return unpair();
    if (r.status === 200) render(r.data);
  } catch { $("message").textContent = "Can't reach the console. Retrying…"; }
  setTimeout(poll, 1000);
}

if (token) show();
</script>
</body>
</html>
""";
}
