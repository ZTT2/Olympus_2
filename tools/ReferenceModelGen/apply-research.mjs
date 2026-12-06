// Applies researched specification values to the built-in reference models (architecture.md D118).
//
// Usage (repo root):
//   node tools/ReferenceModelGen/apply-research.mjs <research.json> [<research.json> ...] [--dry-run] [--version N]
//
// Input: one or more research files keyed by model-list source id (the "source" of a model in
// ReferenceModels/built-in-models.json, for example IM-00123 or OLY-8-04):
//   { "IM-00123": { "values":  { "<fieldKey>": { "v": "<value>", "src": "<source>", "q": "primary" | "secondary" } },
//                   "unknown": ["<fieldKey>", ...],
//                   "notes":   "<free text>" } }
// A top-level "models" object holding those entries is accepted too.
//
// Rules:
//   - A value fills a field only when the field is blank in the catalogue. A different value already there is
//     never overwritten: it goes to conflicts.csv. The same value again is counted as confirmed.
//   - Values are checked against the field lists in Models/ReferenceModelFields.cs, as the app's editor checks
//     them: Number must parse (a trailing field unit such as " kV" is dropped), Choice and YesNo must be one of the
//     options (a case-only difference is corrected to the option), List items are split on ";" and stored with
//     "; ", numeric list items must parse, list choices must match. A field the model's unit type does not have
//     (applies-to), an unknown key or a Link field is not applied: it goes to rejects.csv. Link-field names
//     (transducers, collimators, detectors, hybrid models) go to links.csv for the component step.
//   - Provenance: every applied value is listed in the model's Specification source ("Research 2026-12: key, key:
//     source; ..."), with "replaces" set to the previous text so the app updates databases that still hold it, and
//     kept per field under "valueSources" (read by this script only; the app ignores it).
//   - Components: an entry's "components" array ([{ kind: Transducer | Collimator | XrayDetector, make, model, src,
//     values: { key: { v, src, q } } }]) creates or fills entries of ReferenceModels/built-in-components.json (same
//     fill-blank and conflict rules, checked against the component field lists) and writes their Uids (SyncUid:
//     sha256 "olympus:ReferenceComponents:<kind|make|model>") into the model's transducers, collimators or
//     compatibleDetectors. A component's make spelled like the system's make (any case or punctuation) takes the
//     system's spelling. A link field that holds Uids this script wrote gains the new ones; any other filled link
//     field is a conflict.
//   - hybridModel: the plain text "Make Model" is matched to one CT or MRI model of the catalogue (model name or Other
//     name, make check) and its Uid written; no single match goes to links.csv.
//   - The catalogue version is raised to --version (default 9), so the app fills these blanks in existing databases.
//     It is never lowered. Model order, the other fields and the file format (indent 1, CRLF) are kept.
//
// Reports go to "Claude outputs/spec-research/apply/" (git-ignored): summary.txt, conflicts.csv, rejects.csv,
// links.csv, notes.csv, components.csv. --dry-run writes the reports but leaves the catalogue unchanged.

import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..", "..");
const CATALOGUE = path.join(ROOT, "ReferenceModels", "built-in-models.json");
const COMPONENTS = path.join(ROOT, "ReferenceModels", "built-in-components.json");
const FIELDS_CS = path.join(ROOT, "Models", "ReferenceModelFields.cs");
const MODALITIES_CS = path.join(ROOT, "Data", "Modalities.cs");
const REPORTS = path.join(ROOT, "Claude outputs", "spec-research", "apply");
const RESEARCH_LABEL = "Research 2026-12";
const LIST_SEPARATOR = "; ";

// ---------- arguments ----------
const args = process.argv.slice(2);
const dryRun = args.includes("--dry-run");
let targetVersion = null;
const inputs = [];
for (let i = 0; i < args.length; i++) {
    if (args[i] === "--dry-run") continue;
    if (args[i] === "--version") { targetVersion = Number(args[++i]); continue; }
    inputs.push(args[i]);
}
// --version is required for a real run: new entries get since = N, and databases already at the shipped version
// only take entries newer than it, so N must be the next catalogue version (or the current one while it is unshipped).
if (inputs.length === 0 || (targetVersion === null && !dryRun) || (targetVersion !== null && !Number.isInteger(targetVersion))) {
    console.error("Usage: node tools/ReferenceModelGen/apply-research.mjs <research.json> [...] (--version N | --dry-run)");
    process.exit(2);
}

// ---------- field lists (parsed from the C# source, the same lists the app uses) ----------
const modalityConst = Object.fromEntries(
    [...fs.readFileSync(MODALITIES_CS, "utf8").matchAll(/public const string (\w+) = "([^"]+)";/g)].map(m => [m[1], m[2]]));

function parseFieldArrays(source) {
    const text = source.replace(/\r/g, "");
    const arrays = {};
    for (const a of text.matchAll(/private static readonly ReferenceField\[\] (\w+)\s*=\s*\{([\s\S]*?)\n    \};/g)) {
        arrays[a[1]] = a[2].split("\n").map(l => l.trim()).filter(l => l.startsWith("new(")).map(parseField);
    }
    return arrays;
}

function parseField(line) {
    const m = line.match(/^new\("([^"]+)",\s*"([^"]+)",\s*"([^"]+)"(?:,\s*ReferenceFieldKind\.(\w+))?/);
    if (!m) throw new Error(`Cannot read the field line: ${line}`);
    const choices = line.match(/Choices: new\[\] \{([^}]*)\}/);
    const applies = line.match(/AppliesTo = new\[\] \{([^}]*)\}/);
    return {
        key: m[1], label: m[2], section: m[3], kind: m[4] ?? "Text",
        unit: line.match(/Unit:\s*"([^"]+)"/)?.[1] ?? null,
        choices: choices ? [...choices[1].matchAll(/"([^"]*)"/g)].map(c => c[1]) : null,
        appliesTo: applies ? applies[1].split(",").map(s => s.trim().replace(/^Modalities\./, "")).map(c => {
            if (!(c in modalityConst)) throw new Error(`Unknown modality constant ${c} in ${line}`);
            return modalityConst[c];
        }) : null,
        numericItems: line.includes("NumericItems = true"),
        tier: line.match(/Tier = ReferenceFieldTier\.(\w+)/)?.[1] ?? "Recommended",   // ReferenceField.Tier default
    };
}

const arrays = parseFieldArrays(fs.readFileSync(FIELDS_CS, "utf8"));
for (const name of ["CommonFields", "XRayFields", "FluoroscopyFields", "CtFields", "MriFields", "UltrasoundFields", "MammographyFields",
    "MammographyMonitorFields", "GammaCameraFields", "PetFields", "DentalFields", "BoneDensitometryFields",
    "TransducerFields", "CollimatorFields", "XrayDetectorFields"])
    if (!arrays[name]) throw new Error(`${name} was not found in Models/ReferenceModelFields.cs`);

// ReferenceModelSchema.Compose and ListFor (Models/ReferenceData.cs), mirrored.
function compose(modalityFields, dicomIdentity = true) {
    const common = arrays.CommonFields.filter(f => dicomIdentity || !["dicomManufacturer", "dicomModelNames"].includes(f.key));
    return [...common.filter(f => f.section !== "Documents"), ...modalityFields, ...common.filter(f => f.section === "Documents")];
}
function listFor(group, unitType) {
    switch (group) {
        case "X-Ray": return compose(arrays.XRayFields);
        case "Fluoroscopy": return compose(arrays.FluoroscopyFields);
        case "CT": return compose(arrays.CtFields);
        case "MRI": return compose(arrays.MriFields);
        case "Ultrasound": return compose(arrays.UltrasoundFields);
        case "Mammography": return unitType === modalityConst.MammoMonitor
            ? compose(arrays.MammographyMonitorFields, false) : compose(arrays.MammographyFields);
        case "Nuclear Medicine": return unitType === modalityConst.NMPET ? compose(arrays.PetFields) : compose(arrays.GammaCameraFields);
        case "Dental": return compose(arrays.DentalFields);
        case "Bone Densitometry": return compose(arrays.BoneDensitometryFields);
        default: return [];
    }
}
const fieldsFor = (group, unitType) => listFor(group, unitType)
    .filter(f => !f.appliesTo || f.appliesTo.some(a => a.toLowerCase() === (unitType ?? "").toLowerCase()));

// ---------- value checks (ReferenceModelSchema.Validate, mirrored) ----------
const NUMBER = /^[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?$/;
const isNumber = s => NUMBER.test(s.trim());

function stripUnit(text, unit) {
    const t = text.trim();
    return unit && t.endsWith(" " + unit) ? t.slice(0, -unit.length - 1).trim() : t;
}

function matchOption(text, options) {
    const t = text.trim();
    if (options.includes(t)) return t;
    return options.find(o => o.toLowerCase() === t.toLowerCase()) ?? null;
}

/** Returns { value } or { error }. */
function check(field, raw) {
    const text = String(raw ?? "").trim();
    if (!text) return { error: "empty value" };
    switch (field.kind) {
        case "Number": {
            const n = stripUnit(text, field.unit);
            return isNumber(n) ? { value: n } : { error: `not a number${field.unit ? ` (unit ${field.unit})` : ""}` };
        }
        case "YesNo":
        case "Choice": {
            const options = field.kind === "YesNo" ? ["Yes", "No"] : field.choices ?? [];
            const option = matchOption(text, options);
            return option ? { value: option } : { error: `not one of: ${options.join(" | ")}` };
        }
        case "List": {
            const items = text.split(/[;\n\r]/).map(i => i.trim()).filter(Boolean)
                .map(i => field.numericItems ? stripUnit(i, field.unit) : i);
            if (items.length === 0) return { error: "empty list" };
            const out = [];
            for (const item of items) {
                if (field.numericItems && !isNumber(item)) return { error: `list item "${item}" is not a number` };
                if (field.choices) {
                    const option = matchOption(item, field.choices);
                    if (!option) return { error: `list item "${item}" is not one of: ${field.choices.join(" | ")}` };
                    out.push(option);
                } else out.push(item);
            }
            return { value: [...new Set(out)].join(LIST_SEPARATOR) };
        }
        case "Link":
            return { error: "link field: names go to links.csv for the component step", link: true };
        default:
            return { value: text };
    }
}

const sameValue = (field, a, b) => {
    if (a.trim() === b.trim()) return true;
    if (field.kind === "Number" && isNumber(a) && isNumber(b)) return Number(a) === Number(b);
    if (field.kind === "List") {
        const split = s => s.split(/[;\n\r]/).map(i => i.trim()).filter(Boolean);
        const x = split(a), y = split(b);
        return x.length === y.length && x.every((v, i) => field.numericItems && isNumber(v) && isNumber(y[i]) ? Number(v) === Number(y[i]) : v === y[i]);
    }
    return false;
};

// ---------- components (ReferenceComponentSeeder, mirrored) ----------
const COMPONENT_KINDS = {
    Transducer: { fields: arrays.TransducerFields, link: "transducers", group: "Ultrasound" },
    Collimator: { fields: arrays.CollimatorFields, link: "collimators", group: "Nuclear Medicine" },
    XrayDetector: { fields: arrays.XrayDetectorFields, link: "compatibleDetectors", group: "X-Ray" },
};
const deterministicUid = (table, key) => crypto.createHash("sha256").update(`olympus:${table}:${key}`, "utf8").digest("hex").slice(0, 32);
const keyOf = (...parts) => parts.map(p => String(p ?? "").trim().toLowerCase()).join("|");
const componentUid = c => deterministicUid("ReferenceComponents", keyOf(c.kind, c.make, c.model));
const modelUid = m => deterministicUid("ReferenceUnitModels", keyOf(m.modality, m.make, m.model));
const squash = s => String(s ?? "").toLowerCase().replace(/[^a-z0-9]/g, "");
const tidy = s => String(s ?? "").replace(/\s+/g, " ").trim();
const sortKeys = o => Object.fromEntries(Object.entries(o).sort(([a], [b]) => a < b ? -1 : a > b ? 1 : 0));

const rawComponents = fs.existsSync(COMPONENTS) ? fs.readFileSync(COMPONENTS, "utf8") : null;
const componentCatalogue = rawComponents ? JSON.parse(rawComponents.replace(/^\uFEFF/, "")) : { version: 0, components: [] };
const componentsByKey = new Map(componentCatalogue.components.map(c => [keyOf(c.kind, c.make, c.model), c]));
const componentRows = [];
let componentsAdded = 0, componentValues = 0;

/** The provenance note of a built-in component: its research sources, grouped. */
function componentNote(c) {
    const bySrc = new Map();
    for (const [key, { src, q }] of Object.entries(c.valueSources ?? {})) {
        const label = (src || "source not given") + (q === "secondary" ? " (secondary)" : "");
        bySrc.set(label, [...(bySrc.get(label) ?? []), key]);
    }
    const parts = [...bySrc].map(([label, keys]) => `${keys.join(", ")}: ${label}`);
    if (c.listedBy?.length) parts.push(`listed by: ${[...new Set(c.listedBy)].join("; ")}`);
    return parts.length ? `${RESEARCH_LABEL}: ${parts.join("; ")}` : null;
}

/** Finds the one CT or MRI catalogue model a hybrid's "Make Model" text names, or null. */
function resolveHybrid(text) {
    const t = squash(text);
    const hits = catalogue.models.filter(m => (m.modality === "CT" || m.modality === "MRI")).flatMap(m => {
        const makeWord = squash(String(m.make).split(/\s+/)[0]);
        if (!t.includes(makeWord)) return [];
        return [m.model, ...(m.aliases ?? [])].map(n => squash(n)).filter(n => n.length >= 3 && t.endsWith(n)).map(n => ({ m, len: n.length }));
    });
    if (hits.length === 0) return null;
    const best = Math.max(...hits.map(h => h.len));
    const top = [...new Set(hits.filter(h => h.len === best).map(h => h.m))];
    return top.length === 1 ? top[0] : null;
}

// ---------- apply ----------
const rawCatalogue = fs.readFileSync(CATALOGUE, "utf8");
const catalogue = JSON.parse(rawCatalogue.replace(/^﻿/, ""));
if (targetVersion === null) targetVersion = catalogue.version;   // a dry run without --version
if (targetVersion < catalogue.version) {
    console.error(`--version ${targetVersion} is below the catalogue version ${catalogue.version}: new entries would never be seeded.`);
    process.exit(2);
}
const bySource = new Map(catalogue.models.map(m => [m.source, m]));

/** Core fields filled, per modality and unit type: [models, core slots, filled]. */
function coverage() {
    const rows = new Map();
    for (const m of catalogue.models) {
        const core = fieldsFor(m.modality, m.unitType).filter(f => f.tier === "Core");
        const k = `${m.modality}|${m.unitType ?? ""}`;
        const r = rows.get(k) ?? [0, 0, 0];
        r[0]++; r[1] += core.length;
        r[2] += core.filter(f => String(m.values?.[f.key] ?? "").trim() !== "").length;
        rows.set(k, r);
    }
    return rows;
}
const coverageBefore = coverage();

const conflicts = [], rejects = [], links = [], notes = [];
let applied = 0, confirmed = 0, unknownCount = 0, modelsTouched = new Set(), entriesSeen = 0;

for (const input of inputs) {
    const doc = JSON.parse(fs.readFileSync(input, "utf8").replace(/^﻿/, ""));
    const entries = doc.models && typeof doc.models === "object" && !Array.isArray(doc.models) ? doc.models : doc;
    const file = path.basename(input);
    for (const [id, entry] of Object.entries(entries)) {
        if (id.startsWith("_")) continue;   // _fieldListGaps, _verification: reports for people, not models
        entriesSeen++;
        const model = bySource.get(id);
        if (!model) { rejects.push([file, id, "", "", "", "no model with this source id"]); continue; }
        const fields = new Map(fieldsFor(model.modality, model.unitType).map(f => [f.key, f]));
        const allKeys = new Set(listFor(model.modality, model.unitType).map(f => f.key));
        unknownCount += (entry.unknown ?? []).length;
        if (entry.notes) notes.push([file, id, `${model.make} ${model.model}`, entry.notes]);

        const appliedHere = [];   // [key, src, q]
        for (const [key, cell] of Object.entries(entry.values ?? {})) {
            const v = cell && typeof cell === "object" ? cell.v : cell;
            const src = (cell && typeof cell === "object" ? cell.src : null) ?? "";
            const q = (cell && typeof cell === "object" ? cell.q : null) ?? "";
            if (key === "specSource" || key === "aliases") { rejects.push([file, id, key, v, src, "kept by the model list, not research"]); continue; }
            const field = fields.get(key);
            if (!field) {
                rejects.push([file, id, key, v, src, allKeys.has(key) ? `field does not apply to ${model.unitType}` : `no field "${key}" in the ${model.modality} list`]);
                continue;
            }
            if (key === "hybridModel") {
                const target = resolveHybrid(v);
                if (!target) { links.push([file, id, model.unitType, `${model.make} ${model.model}`, key, v, src, q, "no single CT or MRI model matches"]); continue; }
                model.values ??= {};
                const uid = modelUid(target);
                const existing = model.values[key];
                if (existing && String(existing).trim() !== "") {
                    if (existing.trim() === uid) confirmed++;
                    else conflicts.push([file, id, `${model.make} ${model.model}`, key, existing, `${uid} (${target.make} ${target.model})`, src, q]);
                    continue;
                }
                model.values[key] = uid;
                model.valueSources ??= {};
                model.valueSources[key] = q ? { src, q } : { src };
                appliedHere.push([key, src, q]);
                links.push([file, id, model.unitType, `${model.make} ${model.model}`, key, v, src, q, `linked to ${target.make} ${target.model}`]);
                applied++;
                continue;
            }
            const result = check(field, v);
            if (result.link) { links.push([file, id, model.unitType, `${model.make} ${model.model}`, key, v, src, q]); continue; }
            if (result.error) { rejects.push([file, id, key, v, src, result.error]); continue; }

            model.values ??= {};
            const existing = model.values[key];
            if (existing != null && String(existing).trim() !== "") {
                if (sameValue(field, String(existing), result.value)) confirmed++;
                else conflicts.push([file, id, `${model.make} ${model.model}`, key, existing, result.value, src, q]);
                continue;
            }
            model.values[key] = result.value;
            model.valueSources ??= {};
            model.valueSources[key] = q ? { src, q } : { src };
            appliedHere.push([key, src, q]);
            applied++;
        }

        // Components: catalogue entries plus their Uids in the model's link field.
        const linkUids = new Map();   // link key -> [uid]
        for (const comp of entry.components ?? []) {
            const kind = COMPONENT_KINDS[comp?.kind];
            const name = tidy(comp?.model);
            if (!kind || !name) { rejects.push([file, id, "components", `${comp?.kind} ${comp?.make} ${comp?.model}`, comp?.src, kind ? "no model name" : "unknown component kind"]); continue; }
            if (kind.group !== model.modality || !fields.has(kind.link)) {
                rejects.push([file, id, "components", `${comp.kind} ${name}`, comp.src, `a ${model.unitType} model has no ${kind.link} field`]);
                continue;
            }
            const make = !tidy(comp.make) || squash(comp.make) === squash(model.make) ? model.make : tidy(comp.make);
            const ckey = keyOf(comp.kind, make, name);
            let c = componentsByKey.get(ckey);
            if (!c) {
                c = { kind: comp.kind, make, model: name, notes: null, since: targetVersion, values: {}, valueSources: {}, listedBy: [] };
                componentsByKey.set(ckey, c);
                componentCatalogue.components.push(c);
                componentsAdded++;
            }
            c.listedBy ??= [];
            if (comp.src) c.listedBy.push(comp.src);
            const cfields = new Map(kind.fields.map(f => [f.key, f]));
            for (const [key, cell] of Object.entries(comp.values ?? {})) {
                const v = cell && typeof cell === "object" ? cell.v : cell;
                const src = (cell && typeof cell === "object" ? cell.src : null) ?? comp.src ?? "";
                const q = (cell && typeof cell === "object" ? cell.q : null) ?? "";
                const field = cfields.get(key);
                if (!field) { rejects.push([file, id, `${name}.${key}`, v, src, `no field "${key}" for a ${comp.kind}`]); continue; }
                const result = check(field, v);
                if (result.error) { rejects.push([file, id, `${name}.${key}`, v, src, result.error]); continue; }
                const existing = c.values[key];
                if (existing != null && String(existing).trim() !== "") {
                    if (sameValue(field, String(existing), result.value)) confirmed++;
                    else conflicts.push([file, id, `${comp.kind} ${make} ${name}`, key, existing, result.value, src, q]);
                    continue;
                }
                c.values[key] = result.value;
                c.valueSources ??= {};
                c.valueSources[key] = q ? { src, q } : { src };
                componentValues++;
            }
            const uid = componentUid(c);
            linkUids.set(kind.link, [...(linkUids.get(kind.link) ?? []), uid]);
            componentRows.push([file, id, `${model.make} ${model.model}`, comp.kind, make, name, uid, Object.keys(comp.values ?? {}).length]);
        }
        for (const [key, uids] of linkUids) {
            model.values ??= {};
            const existing = String(model.values[key] ?? "").trim();
            const ours = model.valueSources?.[key]?.src === "built-in components";
            if (existing && !ours) { conflicts.push([file, id, `${model.make} ${model.model}`, key, existing, uids.join(LIST_SEPARATOR), "components", ""]); continue; }
            const merged = [...new Set([...(existing ? existing.split(/;\s*/) : []), ...uids])].join(LIST_SEPARATOR);
            if (merged === existing) { confirmed++; continue; }
            model.values[key] = merged;
            model.valueSources ??= {};
            model.valueSources[key] = { src: "built-in components" };
            if (!existing) { appliedHere.push([key, "built-in components", ""]); applied++; }
            else modelsTouched.add(id);
        }

        if (appliedHere.length > 0) {
            modelsTouched.add(id);
            model.values = Object.fromEntries(Object.entries(model.values).sort(([a], [b]) => a < b ? -1 : a > b ? 1 : 0));
            model.valueSources = Object.fromEntries(Object.entries(model.valueSources).sort(([a], [b]) => a < b ? -1 : a > b ? 1 : 0));
            // One readable provenance line for every research value of the model (all batches): keys grouped by source.
            const bySrc = new Map();
            for (const [key, { src, q }] of Object.entries(model.valueSources)) {
                if (src === "built-in components") continue;   // the components carry their own sources
                const label = (src || "source not given") + (q === "secondary" ? " (secondary)" : "");
                bySrc.set(label, [...(bySrc.get(label) ?? []), key]);
            }
            if (bySrc.size === 0) bySrc.set("built-in component catalogue", Object.keys(model.valueSources));
            const line = `${RESEARCH_LABEL}: ` + [...bySrc].map(([label, keys]) => `${keys.join(", ")}: ${label}`).join("; ");
            // The text before research: what databases hold now. A later batch in the same release finds the research
            // line already there and starts again from the saved "replaces" text.
            const current = model.specSource ?? null;
            const base = current?.includes(`${RESEARCH_LABEL}:`) && model.replaces && "specSource" in model.replaces
                ? model.replaces.specSource : current;
            if (base) model.replaces = { ...(model.replaces ?? {}), specSource: base };
            // The v8 placeholder ("Make and model name only; ...") is replaced, not continued.
            model.specSource = !base || base.startsWith("Make and model name only") ? line
                : `${base}${/[.!?]$/.test(base.trim()) ? " " : ". "}${line}`;
        }
    }
}

// Keep the catalogue's key order for every model: modality, unitType, make, model, notes, aliases, specSource,
// source, since, values, replaces, then valueSources.
const ORDER = ["modality", "unitType", "make", "model", "notes", "aliases", "specSource", "source", "since", "values", "replaces", "valueSources"];
catalogue.models = catalogue.models.map(m => {
    const out = {};
    for (const k of ORDER) if (k in m) out[k] = m[k];
    for (const k of Object.keys(m)) if (!(k in out)) out[k] = m[k];
    return out;
});
const oldVersion = catalogue.version;
if (targetVersion > catalogue.version) catalogue.version = targetVersion;

// ---------- write ----------
fs.mkdirSync(REPORTS, { recursive: true });
const csv = rows => rows.map(r => r.map(c => {
    const s = c == null ? "" : String(c);
    return /[",\r\n]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s;
}).join(",")).join("\r\n") + "\r\n";
fs.writeFileSync(path.join(REPORTS, "conflicts.csv"), csv([["file", "id", "model", "key", "catalogue value", "research value", "src", "q"], ...conflicts]));
fs.writeFileSync(path.join(REPORTS, "rejects.csv"), csv([["file", "id", "key", "value", "src", "reason"], ...rejects]));
fs.writeFileSync(path.join(REPORTS, "links.csv"), csv([["file", "id", "unit type", "model", "key", "names", "src", "q", "result"], ...links]));
fs.writeFileSync(path.join(REPORTS, "notes.csv"), csv([["file", "id", "model", "notes"], ...notes]));
const coverageAfter = coverage();
const pct = (a, b) => b ? (100 * a / b).toFixed(1) : "";
const coverageRows = [...coverageAfter].sort(([a], [b]) => a < b ? -1 : 1).map(([k, [n, slots, after]]) => {
    const before = coverageBefore.get(k)?.[2] ?? 0;
    const [modality, unitType] = k.split("|");
    return [modality, unitType, n, slots, before, pct(before, slots), after, pct(after, slots)];
});
const total = coverageRows.reduce((t, r) => [t[0] + r[2], t[1] + r[3], t[2] + r[4], t[3] + r[6]], [0, 0, 0, 0]);
coverageRows.push(["All", "", total[0], total[1], total[2], pct(total[2], total[1]), total[3], pct(total[3], total[1])]);
fs.writeFileSync(path.join(REPORTS, "coverage.csv"), csv([["modality", "unit type", "models", "core fields", "filled before", "% before", "filled after", "% after"], ...coverageRows]));

// Components: sorted by kind, make and model; the provenance note rebuilt; listedBy kept for later batches.
const CORDER = ["kind", "make", "model", "notes", "source", "since", "values", "replaces", "valueSources", "listedBy"];
componentCatalogue.components = componentCatalogue.components.map(c => {
    c.values = sortKeys(c.values ?? {});
    c.valueSources = sortKeys(c.valueSources ?? {});
    c.listedBy = [...new Set(c.listedBy ?? [])];
    c.notes = componentNote(c);
    const out = {};
    for (const k of CORDER) if (k in c) out[k] = c[k];
    for (const k of Object.keys(c)) if (!(k in out)) out[k] = c[k];
    return out;
}).sort((a, b) => keyOf(a.kind, a.make, a.model) < keyOf(b.kind, b.make, b.model) ? -1 : 1);
const oldComponentVersion = componentCatalogue.version;
if (targetVersion > componentCatalogue.version) componentCatalogue.version = targetVersion;
fs.writeFileSync(path.join(REPORTS, "components.csv"), csv([["file", "id", "model", "kind", "make", "component", "uid", "values given"], ...componentRows]));
if (!dryRun && (componentsAdded > 0 || componentValues > 0 || componentCatalogue.version !== oldComponentVersion)) {
    fs.writeFileSync(COMPONENTS, JSON.stringify(componentCatalogue, null, 1).replace(/\n/g, "\r\n") + "\r\n");
}

if (!dryRun && (applied > 0 || modelsTouched.size > 0 || catalogue.version !== oldVersion)) {
    const text = JSON.stringify(catalogue, null, 1).replace(/\n/g, "\r\n") + "\r\n";
    fs.writeFileSync(CATALOGUE, text);
}

const summary = [
    `${dryRun ? "DRY RUN: catalogue not changed" : "Catalogue updated"}: ${path.relative(ROOT, CATALOGUE)}`,
    `Input files: ${inputs.map(i => path.basename(i)).join(", ")}`,
    `Research entries: ${entriesSeen}; models filled: ${modelsTouched.size}`,
    `Values applied: ${applied}; already present and equal: ${confirmed}`,
    `Conflicts (not applied): ${conflicts.length}; rejects: ${rejects.length}; link names: ${links.length}; keys marked unknown: ${unknownCount}`,
    `Components: ${componentsAdded} added (${componentCatalogue.components.length} in all), ${componentValues} values filled; links written: ${componentRows.length}`,
    `Catalogue version: ${oldVersion} -> ${catalogue.version}; component catalogue: ${oldComponentVersion} -> ${componentCatalogue.version}`,
    `Reports: ${path.relative(ROOT, REPORTS)}`,
].join("\r\n") + "\r\n";
fs.writeFileSync(path.join(REPORTS, "summary.txt"), summary);
process.stdout.write(summary);
