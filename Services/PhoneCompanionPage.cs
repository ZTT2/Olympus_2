namespace Olympus_2.Services;

/// <summary>
/// The one page the phone companion serves: pair with the code, then the session's tests with a box per reading (a value
/// is sent when the box is left or Enter is pressed) and Take Photo per test and for the session. Self-contained: no
/// script, style or font from anywhere else. Photos are scaled to 2048 pixels and sent as JPEG.
/// </summary>
internal static class PhoneCompanionPage
{
    public const string Html = """
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
<title>Olympus testing</title>
<style>
  :root { color-scheme: light dark; --bg:#f6f7f8; --panel:#ffffff; --line:#d9dee2; --text:#111417; --dim:#5d6a73; --bad:#c62828; --ok:#2e7d32; --focus:#1565c0; }
  @media (prefers-color-scheme: dark) { :root { --bg:#0b0f12; --panel:#141b20; --line:#26323a; --text:#e6eef2; --dim:#93a3ad; --bad:#ff6b6b; --ok:#66bb6a; --focus:#90caf9; } }
  * { box-sizing:border-box; }
  body { margin:0; background:var(--bg); color:var(--text); font:16px/1.4 system-ui,-apple-system,"Segoe UI",Roboto,sans-serif; }
  main { max-width:760px; margin:0 auto; padding:16px 16px calc(16px + env(safe-area-inset-bottom)); }
  h1 { font-size:20px; font-weight:600; margin:0 0 4px; }
  h2 { font-size:16px; font-weight:600; margin:0; }
  p { color:var(--dim); margin:0 0 12px; }
  button, input, select { font:inherit; color:inherit; }
  button, label.photo { min-height:44px; padding:8px 14px; border-radius:10px; border:1px solid var(--line); background:var(--panel); display:inline-flex; align-items:center; justify-content:center; }
  :focus-visible { outline:3px solid var(--focus); outline-offset:2px; }
  input, select { width:100%; min-height:44px; padding:8px 12px; border-radius:10px; border:1px solid var(--line); background:var(--panel); }
  input.invalid { border-color:var(--bad); }
  #pair input { font-size:32px; letter-spacing:.3em; text-align:center; font-variant-numeric:tabular-nums; }
  .row { display:flex; gap:8px; margin-top:8px; align-items:center; }
  .test { background:var(--panel); border:1px solid var(--line); border-radius:12px; padding:12px; margin:12px 0; }
  .head { display:flex; justify-content:space-between; gap:8px; align-items:baseline; margin-bottom:8px; }
  .status { color:var(--dim); font-size:14px; white-space:nowrap; }
  .status.Fail { color:var(--bad); } .status.Pass { color:var(--ok); }
  .field { margin-top:8px; }
  .field span { display:block; font-size:14px; color:var(--dim); margin-bottom:4px; }
  .boxes { display:grid; grid-template-columns:repeat(auto-fill,minmax(110px,1fr)); gap:8px; }
  .boxes .field { margin-top:0; }
  .field.wide { grid-column:1 / -1; }
  h2.section { margin:20px 0 0; }
  h3 { font-size:15px; font-weight:600; margin:12px 0 4px; }
  .tablerow { border-top:1px solid var(--line); padding:8px 0; }
  .rowlabel { font-size:14px; font-weight:600; margin-bottom:4px; }
  .calc { min-height:44px; padding:8px 12px; color:var(--dim); }
  label.photo input { display:none; }
  a.map { color:inherit; min-height:44px; padding:8px 14px; border-radius:10px; border:1px solid var(--line); background:var(--panel); display:inline-flex; align-items:center; }
  #message { min-height:1.4em; color:var(--text); }
  [hidden] { display:none !important; }
</style>
</head>
<body>
<main>
  <section id="pair">
    <h1>Olympus testing</h1>
    <p>Type the code shown under Phone in the testing dialog.</p>
    <form id="pairForm">
      <input id="code" inputmode="numeric" autocomplete="one-time-code" maxlength="6" pattern="[0-9]{6}" aria-label="Pairing code" required>
      <div class="row"><button type="submit" style="flex:1">Pair</button></div>
    </form>
    <p id="pairError" role="alert"></p>
  </section>

  <section id="live" hidden>
    <h1 id="title"></h1>
    <p id="unit"></p>
    <div class="row">
      <label class="photo">Take photo<input type="file" accept="image/*" capture="environment" data-test=""></label>
      <button type="button" id="refresh">Refresh</button>
    </div>
    <p>Keep patient details out of photos: they are saved as taken.</p>
    <div id="directions" class="row" style="flex-wrap:wrap" hidden></div>
    <p id="message" role="status"></p>
    <h2 id="pagesHead" class="section" hidden>Data Entry</h2>
    <div id="pages"></div>
    <h2 id="testsHead" class="section" hidden>Tests</h2>
    <div id="tests"></div>
  </section>
</main>
<script>
"use strict";
let token = sessionStorage.getItem("olympusPhone");
let shown = "";
const $ = id => document.getElementById(id);

async function call(method, path, body, headers) {
  headers = headers || { "Content-Type": "application/json" };
  if (token) headers.Authorization = "Bearer " + token;
  const r = await fetch(path, { method, headers, body: body === undefined ? undefined : (body instanceof Blob ? body : JSON.stringify(body)) });
  return { status: r.status, data: await r.json().catch(() => ({})) };
}

async function pair(code) {
  const r = await call("POST", "/api/pair", { code });
  if (r.status === 200) { token = r.data.token; sessionStorage.setItem("olympusPhone", token); show(); }
  else { $("pairError").textContent = r.data.error || "Couldn't pair."; $("code").value = ""; }
}
$("pairForm").addEventListener("submit", e => { e.preventDefault(); pair($("code").value); });

function unpair(text) {
  token = null; sessionStorage.removeItem("olympusPhone");
  $("live").hidden = true; $("pair").hidden = false;
  if (text) $("pairError").textContent = text;
}
function show() { $("pair").hidden = true; $("live").hidden = false; load(); }
function say(text) { $("message").textContent = text || ""; }

function handle(r) {
  if (r.status === 401 || r.status === 410) { unpair(r.data.error); return false; }
  return true;
}

async function fill(test, input, reading, value, box) {
  const r = await call("POST", "/api/fill", { test, input, reading, value });
  if (!handle(r)) return;
  say(r.data.message || r.data.error);
  if (r.data.test) { replaceTest(r.data.test); }
  else if (box) box.classList.add("invalid");
}

function inputBox(test, input, index, value) {
  let box;
  if (input.choices.length) {
    box = document.createElement("select");
    for (const c of ["", ...input.choices]) { const o = document.createElement("option"); o.value = c; o.textContent = c || "—"; box.append(o); }
    box.value = value || "";
    box.addEventListener("change", () => fill(test.id, input.id, index, box.value, box));
  } else {
    box = document.createElement("input");
    box.inputMode = "decimal"; box.autocomplete = "off"; box.value = value || "";
    box.placeholder = input.values.length > 1 ? "Reading " + index : "Reading";
    box.dataset.sent = box.value;
    const send = () => { if (box.value !== box.dataset.sent) { box.dataset.sent = box.value; fill(test.id, input.id, index, box.value, box); } };
    box.addEventListener("change", send);
    box.addEventListener("keydown", e => { if (e.key === "Enter") { e.preventDefault(); send(); } });
    if (input.invalid && value) box.classList.add("invalid");
  }
  box.setAttribute("aria-label", input.label + (input.values.length > 1 ? ", reading " + index : ""));
  return box;
}

function testCard(t) {
  const card = document.createElement("div"); card.className = "test"; card.dataset.id = t.id;
  const head = document.createElement("div"); head.className = "head";
  const h = document.createElement("h2"); h.textContent = (t.number ? t.number + " " : "") + t.name;
  const s = document.createElement("span"); s.className = "status " + t.status.replace(/\W/g, ""); s.textContent = t.status;
  head.append(h, s); card.append(head);
  for (const input of t.inputs) {
    const f = document.createElement("div"); f.className = "field";
    const l = document.createElement("span"); l.textContent = input.label + (input.unit ? " (" + input.unit + ")" : "");
    const boxes = document.createElement("div"); boxes.className = "boxes";
    input.values.forEach((v, i) => boxes.append(inputBox(t, input, i + 1, v)));
    f.append(l, boxes); card.append(f);
  }
  const row = document.createElement("div"); row.className = "row";
  const photo = document.createElement("label"); photo.className = "photo"; photo.textContent = "Photo for this test";
  const file = document.createElement("input"); file.type = "file"; file.accept = "image/*"; file.setAttribute("capture", "environment"); file.dataset.test = t.id;
  file.addEventListener("change", () => upload(file));
  photo.append(file); row.append(photo); card.append(row);
  return card;
}

function replaceTest(t) {
  const old = document.querySelector('.test[data-id="' + CSS.escape(t.id) + '"]');
  if (old && !old.contains(document.activeElement)) old.replaceWith(testCard(t));
}

async function fillCell(key, value, box) {
  const r = await call("POST", "/api/cell", { key, value });
  if (!handle(r)) return;
  say(r.data.message || r.data.error);
  if (r.data.page) replacePage(r.data.page);
  if (r.status !== 200 && box) box.classList.add("invalid");
}

function cellBox(cell, label) {
  let box;
  if (!cell.editable || cell.kind === "calculated") {
    box = document.createElement("div"); box.className = "calc"; box.textContent = cell.value || "—";
    return box;
  }
  if (cell.choices.length) {
    box = document.createElement("select");
    for (const c of ["", ...cell.choices]) { const o = document.createElement("option"); o.value = c; o.textContent = c || "—"; box.append(o); }
    box.value = cell.value || "";
    box.addEventListener("change", () => fillCell(cell.key, box.value, box));
  } else {
    box = document.createElement("input");
    box.autocomplete = "off"; box.value = cell.value || "";
    if (cell.kind === "reading") box.inputMode = "decimal";
    box.dataset.sent = box.value;
    const send = () => { if (box.value !== box.dataset.sent) { box.dataset.sent = box.value; fillCell(cell.key, box.value, box); } };
    box.addEventListener("change", send);
    box.addEventListener("keydown", e => { if (e.key === "Enter") { e.preventDefault(); send(); } });
    if (cell.error) box.classList.add("invalid");
  }
  box.setAttribute("aria-label", label);
  return box;
}

function cellField(cell, label) {
  const f = document.createElement("div"); f.className = "field" + (cell.kind === "text" ? " wide" : "");
  const l = document.createElement("span"); l.textContent = label + (cell.unit && label.indexOf("(") < 0 ? " (" + cell.unit + ")" : "");
  f.append(l, cellBox(cell, label));
  return f;
}

function pageCard(p) {
  const card = document.createElement("div"); card.className = "test page"; card.dataset.page = p.id;
  const head = document.createElement("div"); head.className = "head";
  const h = document.createElement("h2"); h.textContent = p.name;
  const s = document.createElement("span"); s.className = "status"; s.textContent = p.locked ? "Locked" : "Data Entry";
  head.append(h, s); card.append(head);
  for (const t of p.tables) {
    const h3 = document.createElement("h3"); h3.textContent = t.label; card.append(h3);
    for (const row of t.rows) {
      const block = document.createElement("div"); block.className = "tablerow";
      if (row.label) { const rl = document.createElement("div"); rl.className = "rowlabel"; rl.textContent = (t.rowLabel ? t.rowLabel + " " : "") + row.label; block.append(rl); }
      const boxes = document.createElement("div"); boxes.className = "boxes";
      row.cells.forEach((c, i) => boxes.append(cellField(c, t.columns[i] || c.label)));
      block.append(boxes); card.append(block);
    }
  }
  if (p.cells.length) {
    const boxes = document.createElement("div"); boxes.className = "boxes";
    for (const c of p.cells) boxes.append(cellField(c, c.label));
    card.append(boxes);
  }
  return card;
}

function replacePage(p) {
  const old = document.querySelector('.page[data-page="' + CSS.escape(p.id) + '"]');
  if (old && !old.contains(document.activeElement)) old.replaceWith(pageCard(p));
}

function showDirections(links) {
  const box = $("directions");
  if (box.childElementCount || !links.length) return;
  const head = document.createElement("span"); head.textContent = "Directions to the site:"; box.append(head);
  for (const l of links) {
    const a = document.createElement("a");
    a.href = l.url; a.textContent = l.app; a.target = "_blank"; a.rel = "noopener noreferrer"; a.className = "map";
    box.append(a);
  }
  box.hidden = false;
}

function render(s) {
  $("title").textContent = s.title; $("unit").textContent = s.unit;
  showDirections(s.directions || []);
  const pages = s.pages || [];
  const key = JSON.stringify([pages, s.tests]);
  if (key === shown || document.querySelector("#tests :focus, #pages :focus")) return;
  shown = key;
  const pageList = $("pages"); pageList.textContent = "";
  for (const p of pages) pageList.append(pageCard(p));
  $("pagesHead").hidden = pages.length === 0;
  $("testsHead").hidden = pages.length === 0;
  const list = $("tests"); list.textContent = "";
  for (const t of s.tests) if (t.inputs.length || !pages.length) list.append(testCard(t));
}

async function load() {
  if (!token) return;
  try {
    const r = await call("GET", "/api/session");
    if (!handle(r)) return;
    if (r.status === 200) render(r.data);
  } catch { say("Can't reach Olympus. Is the testing dialog still open?"); }
}

async function jpeg(file) {
  try {
    const bitmap = await createImageBitmap(file, { imageOrientation: "from-image" });
    const scale = Math.min(1, 2048 / Math.max(bitmap.width, bitmap.height));
    const canvas = document.createElement("canvas");
    canvas.width = Math.round(bitmap.width * scale); canvas.height = Math.round(bitmap.height * scale);
    canvas.getContext("2d").drawImage(bitmap, 0, 0, canvas.width, canvas.height);
    return await new Promise(done => canvas.toBlob(done, "image/jpeg", 0.85)) || file;
  } catch { return file; }
}

async function upload(input) {
  const file = input.files && input.files[0];
  if (!file) return;
  say("Sending the photo…");
  const blob = await jpeg(file);
  const headers = { "Content-Type": blob.type || "image/jpeg" };
  if (input.dataset.test) headers["X-Test-Id"] = input.dataset.test;
  try {
    const r = await call("POST", "/api/photo", blob, headers);
    if (!handle(r)) return;
    say(r.status === 200 ? "Photo saved to the test's images." : (r.data.error || "The photo wasn't saved."));
  } catch { say("Can't reach Olympus. The photo wasn't saved."); }
  input.value = "";
}

document.querySelector("#live .photo input").addEventListener("change", e => upload(e.target));
$("refresh").addEventListener("click", () => { shown = ""; load(); });
setInterval(load, 5000);

const fromLink = (location.hash.match(/^#(\d{6})$/) || [])[1];
if (fromLink) { history.replaceState(null, "", "/"); if (!token) pair(fromLink); }
if (token) show();
</script>
</body>
</html>
""";
}
