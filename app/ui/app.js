import { format, strings } from "./strings.js";

const { invoke } = window.__TAURI__.core;
const { listen } = window.__TAURI__.event;
const LEVELS = ["A1", "A2", "B1", "B2", "C1", "C2"];
const PAGE = 60;

let t = strings.cs;
let czech = true;
/** id → name in the language of the window */
const names = { types: new Map(), topics: new Map(), exercises: new Map() };
let allNames;
const categories = new Map(); // topic id → "Grammar", "Vocabulary", "Occasion", "Exam"
let home; // overview(): counts, settings, basket, lessons
const state = { page: "search", query: "", filters: noFilters(), limit: PAGE, unfolded: new Set(), savedOpen: false, results: null, picked: null, detail: null, editing: false, skipped: [], choice: null, wholeFolder: false, naming: false, progress: null, away: false };

function noFilters() {
  return { levels: [], noLevel: false, types: [], topics: [], exercises: [], tags: [], languages: [], kinds: [], folder: null, favorite: false, duplicates: false, unreadable: false, missing: false, rating: 0 };
}
const active = () => Object.values(state.filters).reduce((n, v) => n + (Array.isArray(v) ? v.length : v ? 1 : 0), 0);

// ---- Small helpers ----

/** h("button.main", { onclick }, "text", child…) */
function h(tag, props, ...children) {
  const [name, ...classes] = tag.split(".");
  const e = document.createElement(name || "div");
  if (classes.length) e.className = classes.join(" ");
  for (const [key, value] of Object.entries(props ?? {})) {
    if (value === undefined || value === null || value === false) continue;
    if (key.startsWith("on")) e.addEventListener(key.slice(2), value);
    else if (key in e && key !== "list") e[key] = value;
    else e.setAttribute(key, value === true ? "" : value);
  }
  e.append(...children.flat(3).filter((c) => c !== null && c !== undefined && c !== false && c !== ""));
  return e;
}

const ICONS = { heart: "M12 20s-7.500-4.600-7.500-10.200A4.300 4.300 0 0 1 12 7.300a4.300 4.300 0 0 1 7.500 2.500C19.500 15.400 12 20 12 20z", star: "M12 3.5l2.6 5.4 5.9.8-4.3 4.1 1 5.9-5.2-2.8-5.2 2.8 1-5.9-4.3-4.1 5.9-.8z", cross: "M5 5l14 14M19 5L5 19" };
function icon(name) {
  const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
  for (const [k, v] of Object.entries({ viewBox: "0 0 24 24", fill: "none", stroke: "currentColor", "stroke-width": name === "cross" ? 3 : 1.8, "stroke-linecap": "round", "stroke-linejoin": "round", "aria-hidden": "true" })) svg.setAttribute(k, v);
  const path = document.createElementNS(svg.namespaceURI, "path");
  path.setAttribute("d", ICONS[name]);
  svg.append(path);
  return svg;
}

const button = (text, onclick, more = {}) => h("button.button" + (more.main ? ".main" : "") + (more.big ? ".big" : ""), { type: "button", onclick, disabled: more.disabled }, text);
const link = (text, onclick) => h("button.link", { type: "button", onclick }, text);
const badge = (level) => h(`span.level${level ? "." + level[0] : ""}${level?.[1] ? ".wide" : ""}`, null, format(level));

let toastTimer;
function toast(text) {
  const box = document.getElementById("toast");
  box.textContent = text;
  box.className = "on";
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => (box.className = ""), Math.max(3000, text.length * 60));
}

/** Calls the program; a failure is shown and gives undefined. */
async function call(command, args) {
  try {
    return await invoke(command, args);
  } catch (e) {
    toast(e === "missing" ? t.missingFile : t.failed(e));
  }
}

function useLanguage() {
  const chosen = home.settings.language || (navigator.language.startsWith("cs") || navigator.language.startsWith("sk") ? "cs" : "en");
  czech = chosen === "cs";
  t = strings[chosen];
  document.documentElement.lang = chosen;
  const system = matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
  document.documentElement.dataset.theme = home.settings.theme || system;
  for (const [id, , , category] of allNames.topics) categories.set(id, category);
  for (const kind of Object.keys(names)) names[kind] = new Map(allNames[kind].map(([id, english, cs]) => [id, czech ? cs : english]));
}

// ---- Data ----

async function refresh() {
  home = await call("overview");
  useLanguage();
  if (!home.root) return draw();
  if (state.page === "review") await nextReview(true);
  else await runSearch();
}

let searching = 0;
async function runSearch() {
  const mine = ++searching;
  const results = await call("search", { query: state.query, filters: state.filters, sort: home.settings.sort, limit: state.limit });
  if (!results || mine !== searching) return;
  state.results = results;
  if (!results.rows.some((r) => r.id === state.picked)) state.picked = results.rows[0]?.id ?? null;
  await loadDetail();
  draw();
}

async function loadDetail() {
  const id = state.picked;
  const detail = id && (await call("detail", { id }));
  if (id === state.picked) state.detail = detail || null;
}

async function pick(id) {
  if (state.picked !== id) state.editing = false;
  state.picked = id;
  await loadDetail();
  draw();
}

async function edit(id, patch) {
  await call("edit", { id, patch });
  await refresh();
}

const inBasket = (id) => home.basket.some((r) => r.id === id);
async function toggleBasket(id) {
  const ids = home.basket.map((r) => r.id);
  await call("set_basket", { ids: ids.includes(id) ? ids.filter((x) => x !== id) : [...ids, id] });
  home = await call("overview");
  draw();
}

async function copyFiles(ids) {
  const result = await call("copy_files", { ids });
  if (result) toast(t.copied(result));
}

async function go(page) {
  state.page = page;
  state.naming = false;
  if (page === "review") {
    state.skipped = [];
    await nextReview();
  } else {
    draw();
    if (page === "search") document.getElementById("query")?.focus();
  }
}

// ---- Bar and footer ----

function drawBar() {
  const tab = (page, text) => h("button", { type: "button", onclick: () => go(page), "aria-current": state.page === page ? "page" : null }, text);
  const review = home.review ? `${t.review} (${home.review})` : t.review;
  document.getElementById("bar").replaceChildren(
    h("nav", null, home.root && [tab("search", t.search), tab("review", review), tab("lessons", t.lessons)], home.root && tab("settings", t.settings)),
    home.root ? h("button", { id: "folder", type: "button", onclick: () => go("settings"), title: home.root }, state.progress ?? `${home.root.split(/[\\/]/).filter(Boolean).pop() ?? home.root}, ${t.materials(home.total)}`) : "",
  );
}

function drawTray() {
  const tray = document.getElementById("tray");
  if (!home.root || state.page === "settings" || state.page === "review") return tray.replaceChildren();
  const ids = home.basket.map((r) => r.id);
  if (state.naming) {
    const name = h("input.field.grow", { placeholder: t.lessonName, "aria-label": t.lessonName, maxLength: 80 });
    const save = async (e) => {
      e.preventDefault();
      const text = name.value.trim();
      if (!text) return name.focus();
      state.naming = false;
      await call("save_lesson", { name: text });
      toast(t.lessonSaved(text));
      await refresh();
    };
    tray.replaceChildren(h("form.line.grow", { onsubmit: save }, name, h("button.button.main", { type: "submit" }, t.save), button(t.cancel, () => { state.naming = false; draw(); })));
    return name.focus();
  }
  tray.replaceChildren(
    h("strong", null, t.toLesson), h("span.soft.names.grow", null, home.basket.map((r) => r.name).join(", ") || t.emptyBasket),
    ...(ids.length ? [button(t.clear, async () => { await call("set_basket", { ids: [] }); await refresh(); }), button(t.openAll, async () => { for (const id of ids) await call("open", { id }); }), button(t.copyTo, () => copyFiles(ids)), button(t.saveLesson, () => { state.naming = true; draw(); }, { main: true })] : []),
  );
}

// ---- Search ----

const meaningText = (p) => {
  switch (p.kind) {
    case "Level": return format(p.value);
    case "Type": return names.types.get(p.value);
    case "Topic": return names.topics.get(p.value);
    case "Exercise": return names.exercises.get(p.value);
    default: return p.value ?? t.special[p.kind];
  }
};

function setQuery(query, focus = true) {
  if (state.query !== query) state.picked = null; // the best result of the new question
  state.query = query;
  state.limit = PAGE;
  const input = document.getElementById("query");
  if (input) input.value = query;
  if (focus) input?.focus();
  return runSearch();
}

function chips() {
  const parts = state.results?.parts ?? [];
  if (!parts.length) return h("div.line", null, h("span.quiet", null, t.hint));
  return h("div.line", null, h("span.quiet", null, t.understood), parts.map((p, i) => {
    const text = meaningText(p);
    const without = () => setQuery(parts.filter((_, j) => j !== i).map((x) => x.typed).join(" "));
    return h("button.chip" + (["Words", "Phrase", "Without"].includes(p.kind) ? ".plain" : ""), { type: "button", onclick: without, "aria-label": t.remove(text) }, t.kinds[p.kind], h("strong", null, text), icon("cross"));
  }));
}

function setFilters(patch) {
  Object.assign(state.filters, patch);
  state.limit = PAGE;
  state.picked = null;
  return runSearch();
}
const toggled = (list, value) => (list.includes(value) ? list.filter((x) => x !== value) : [...list, value]);

/** Which groups the user opened or closed, kept in this window's storage. */
const folds = {
  read() {
    try { return JSON.parse(localStorage.getItem("folds")) ?? {}; } catch { return {}; }
  },
  write(key, open) {
    try { localStorage.setItem("folds", JSON.stringify({ ...folds.read(), [key]: open })); } catch { /* only a convenience */ }
  },
};

function filterPanel() {
  const r = state.results;
  const f = state.filters;
  if (!r) return "";
  const box = (key, text, n, on, change) => h("label.option", null, h("input", { type: "checkbox", checked: on, "data-key": key, onchange: change }), h("span.grow", null, text), h("span.quiet", null, String(n)));
  const group = (key, open, ...content) => {
    const inner = content.flat().filter(Boolean);
    const e = inner.length > 0 && h("details.group", { open: folds.read()[key] ?? open }, h("summary", null, t.groups[key]), inner);
    if (e) e.addEventListener("toggle", () => folds.write(key, e.open));
    return e;
  };
  // Ticked values first stay visible even when nothing is left of them; long lists are cut.
  const list = (key, field, values, name, max = 8) => {
    const all = [...values, ...f[field].filter((id) => key === "tags" || name(id)).filter((id) => !values.some((v) => v[0] === id)).map((id) => [id, 0])];
    const shown = state.unfolded.has(key) ? all : all.filter(([id], i) => i < max || f[field].includes(id));
    const more = all.length - shown.length;
    return [...shown.map(([id, n]) => box(`${key}:${id}`, name(id), n, f[field].includes(id), () => setFilters({ [field]: toggled(f[field], id) }))),
      more > 0 && link(t.moreValues(more), () => { state.unfolded.add(key); draw(); }),
      state.unfolded.has(key) && all.length > max && link(t.less, () => { state.unfolded.delete(key); draw(); })];
  };
  const topics = (...wanted) => r.topics.filter(([id]) => wanted.includes(categories.get(id)));
  // Each group shows only its own ticked topics.
  const topicList = (key, ...wanted) => {
    const own = f.topics.filter((id) => wanted.includes(categories.get(id)));
    const values = [...topics(...wanted), ...own.filter((id) => !r.topics.some((v) => v[0] === id)).map((id) => [id, 0])];
    const shown = state.unfolded.has(key) ? values : values.filter(([id], i) => i < 8 || own.includes(id));
    return [...shown.map(([id, n]) => box(`${key}:${id}`, names.topics.get(id), n, own.includes(id), () => setFilters({ topics: toggled(f.topics, id) }))),
      values.length > shown.length && link(t.moreValues(values.length - shown.length), () => { state.unfolded.add(key); draw(); }),
      state.unfolded.has(key) && values.length > 8 && link(t.less, () => { state.unfolded.delete(key); draw(); })];
  };
  const flag = (key, text, n) => (n > 0 || f[key]) && box(key, text, n, f[key], () => setFilters({ [key]: !f[key] }));
  const folder = f.folder ?? "";
  const last = (path) => path.split("/").pop();
  return h("div.filters", null,
    h("div.line", null, h("h3.grow", null, t.filters), active() > 0 && h("button.link", { type: "button", "data-key": "clear", onclick: () => setFilters(noFilters()) }, t.clearFilters)),
    group("level", true, h("div.levels", null, r.levels.map(([l, n]) => h(`button.level.${l}${f.levels.includes(l) ? ".on" : ""}`, { type: "button", "data-key": `level:${l}`, "aria-pressed": String(f.levels.includes(l)), onclick: () => setFilters({ levels: toggled(f.levels, l) }) }, l, h("span", null, String(n))))),
      flag("noLevel", t.noLevelShort, r.noLevel)),
    group("types", true, list("types", "types", r.types, (id) => names.types.get(id))),
    group("topics", true, topicList("topics", "Vocabulary", "Occasion")),
    group("grammar", false, topicList("grammar", "Grammar")),
    group("exercises", false, list("exercises", "exercises", r.exercises, (id) => names.exercises.get(id))),
    group("exams", false, topicList("exams", "Exam")),
    group("mine", true, flag("favorite", t.special.Favorite, r.favorites), (r.rated > 0 || f.rating > 0) && [5, 4, 3].map((n) => h("label.option", null, h("input", { type: "radio", name: "rating", checked: f.rating === n, "data-key": `rating:${n}`, onclick: () => setFilters({ rating: f.rating === n ? 0 : n }) }), h("span", null, t.stars(n))))),
    group("folder", false,
      folder && h("div.quiet", null, folder), folder && h("button.link", { type: "button", "data-key": "up", onclick: () => setFilters({ folder: folder.includes("/") ? folder.slice(0, folder.lastIndexOf("/")) : null }) }, t.up),
      r.folders.map(([path, n]) => h("button.folder", { type: "button", "data-key": `folder:${path}`, onclick: () => setFilters({ folder: path }) }, h("span.grow", null, last(path)), h("span.quiet", null, String(n))))),
    group("tags", true, list("tags", "tags", r.tags, (id) => id)),
    group("languages", false, r.languages.length + f.languages.length > 1 && list("languages", "languages", r.languages, (id) => t.languages[id] ?? id)),
    group("kinds", false, list("kinds", "kinds", r.kinds, (id) => t.formats[id])),
    group("tidy", false, flag("duplicates", t.special.Duplicates, r.duplicates), flag("unreadable", t.unreadableFiles, r.unreadable), flag("missing", t.special.Missing, r.missing)));
}

/** Ticked filters as labels, for when the panel is hidden. */
function filterText() {
  const f = state.filters;
  return [...f.levels, ...f.types.map((x) => names.types.get(x)), ...f.topics.map((x) => names.topics.get(x)), ...f.exercises.map((x) => names.exercises.get(x)), ...f.tags, ...f.languages.map((x) => t.languages[x] ?? x), ...f.kinds.map((x) => t.formats[x]),
    f.folder, f.noLevel && t.noLevelShort, f.favorite && t.special.Favorite, f.rating && t.stars(f.rating), f.duplicates && t.special.Duplicates, f.unreadable && t.unreadableFiles, f.missing && t.special.Missing].filter(Boolean).join(", ");
}

const saveSettings = async (patch) => { await call("change_settings", { patch }); await refresh(); };

/** The row above the results: how many, the order, saved searches. */
function resultsBar() {
  const r = state.results;
  const sort = home.settings.sort;
  const n = active();
  return h("div.line.bar", null, h("strong.grow", null, r ? t.materials(r.total) : ""),
    h("button.facet", { type: "button", "data-key": "filters", "aria-expanded": String(home.settings.filters_open), onclick: () => saveSettings({ filtersOpen: !home.settings.filters_open }) }, home.settings.filters_open ? t.hideFilters : n ? `${t.filters} (${n})` : t.filters),
    h("button.facet", { type: "button", "data-key": "saved", "aria-expanded": String(state.savedOpen), onclick: () => { state.savedOpen = !state.savedOpen; draw(); } }, t.savedSearches),
    h("select.facet", { "aria-label": t.sortBy, title: t.sortBy, "data-key": "sort", onchange: (e) => saveSettings({ sort: e.target.value }) }, Object.entries(t.sorts).map(([id, text]) => h("option", { value: id, selected: id === sort }, text))));
}

function savedPanel() {
  const saved = home.settings.saved;
  const name = h("input.field.grow", { placeholder: t.searchName, "aria-label": t.searchName, maxLength: 60, "data-key": "search-name" });
  const save = async (e) => {
    e.preventDefault();
    const text = name.value.trim();
    if (!text) return name.focus();
    await saveSettings({ saved: [...saved.filter((x) => x.name !== text), { name: text, query: state.query, filters: state.filters }] });
    toast(t.searchSaved(text));
  };
  const use = (x) => { state.filters = { ...noFilters(), ...structuredClone(x.filters) }; state.savedOpen = false; setQuery(x.query, false); };
  return h("div.panel.saved", null, saved.length ? saved.map((x) => h("div.line", null, h("button.folder.grow", { type: "button", onclick: () => use(x) }, x.name), link(t.remove1, () => saveSettings({ saved: saved.filter((y) => y !== x) })))) : h("p.soft", null, t.noSaved),
    (state.query.trim() || active() > 0) && h("form.line", { onsubmit: save }, name, h("button.button", { type: "submit" }, t.saveSearch)));
}

function describe(r) {
  const parts = [r.types.map((x) => names.types.get(x)).join(", "), r.topics.map((x) => names.topics.get(x)?.toLowerCase()).join(", "), r.pages ? t.pages(r.pages) : "", r.extension];
  return parts.filter(Boolean).join(" · ");
}

function resultRow(r) {
  const has = inBasket(r.id);
  return h("div.row" + (r.id === state.picked ? ".on" : "") + (r.status === "Missing" ? ".gone" : ""), { "data-id": r.id },
    h("button.pick", { type: "button", onclick: () => pick(r.id), ondblclick: () => call("open", { id: r.id }) }, badge(r.level),
      h("span.grow", null, h("div.name", null, r.name, r.favorite && h("span.mark", { "aria-label": t.favorite }, " ♥"), r.rating > 0 && h("span.mark", { "aria-label": t.rate(r.rating) }, ` ${"★".repeat(r.rating)}`)), h("div.quiet.where", { title: r.folder }, [describe(r), r.hasKey && `+ ${t.key.toLowerCase()}`, r.folder].filter(Boolean).join(" · ")))),
    button(has ? t.added : t.add, () => toggleBasket(r.id), { main: has }));
}

function searchPage() {
  let timer;
  const input = h("input", { id: "query", type: "text", value: state.query, placeholder: t.placeholder, autocomplete: "off", spellcheck: false,
    oninput: (e) => { clearTimeout(timer); timer = setTimeout(() => setQuery(e.target.value, false), 120); },
    onkeydown: (e) => {
      if (e.key === "Enter" && state.picked) call("open", { id: state.picked });
      if (e.key === "Escape") setQuery("");
    } });
  return [h("section.head", null, h("label", { htmlFor: "query" }, h("h1", null, t.ask)), input, h("div", { id: "chips" })),
    h("div.columns", null, h("aside.scroll", { id: "filters", "aria-label": t.filters }), h("section.scroll", { id: "results", "aria-label": t.search }), h("aside.scroll", { id: "detail" }))];
}

/** Draws only what a search changes, so that typing is not interrupted. */
function drawSearch() {
  const page = document.getElementById("page");
  if (!document.getElementById("results") || page.dataset.language !== document.documentElement.lang) {
    page.replaceChildren(...searchPage());
    page.dataset.language = document.documentElement.lang;
    document.getElementById("query").focus();
  }
  const put = (id, ...nodes) => document.getElementById(id).replaceChildren(...nodes);
  put("chips", chips());
  const shown = home.settings.filters_open;
  const panel = document.getElementById("filters");
  panel.parentElement.classList.toggle("wide", !shown);
  panel.hidden = !shown;
  const filtersTop = panel.scrollTop;
  put("filters", shown ? filterPanel() : "");
  panel.scrollTop = filtersTop;
  const r = state.results;
  const list = document.getElementById("results");
  const question = JSON.stringify([state.query, state.filters, home.settings.sort]);
  const top = list.dataset.query === question ? list.scrollTop : 0;
  list.dataset.query = question;
  put("results", h("div.list", null,
    state.away && h("p.warn", null, t.unavailable),
    resultsBar(), state.savedOpen && savedPanel(), !shown && active() > 0 && h("div.line", null, h("span.quiet.grow", null, `${t.filters}: ${filterText()}`), link(t.clearFilters, () => setFilters(noFilters()))),
    r?.rows.map(resultRow), r && !r.total && h("div.panel.soft", null, state.query.trim() || active() ? t.nothing : (state.progress ?? t.emptyFolder)),
    r && r.total > r.rows.length && button(t.more, () => { state.limit += PAGE * 2; runSearch(); })));
  list.scrollTop = top;
  const detail = document.getElementById("detail");
  const same = detail.dataset.id === state.picked;
  const at = detail.scrollTop;
  put("detail", state.detail ? detailPanel(state.detail) : h("div.panel.soft", null, t.pickOne));
  detail.scrollTop = same ? at : 0;
  detail.dataset.id = state.picked ?? "";
}

function moveSelection(step) {
  const rows = state.results?.rows ?? [];
  const next = rows[rows.findIndex((r) => r.id === state.picked) + step];
  if (next) pick(next.id).then(() => document.querySelector(".row.on")?.scrollIntoView({ block: "nearest" }));
}

// ---- Detail ----

function scale(current, choose) {
  const on = (l) => current && l >= current[0] && l <= (current[1] ?? current[0]);
  return h("div.scale", { role: "group", "aria-label": t.level }, LEVELS.map((l) => h(`button.level.${l}${on(l) ? ".on" : ""}`, { type: "button", "aria-pressed": String(!!on(l)), onclick: () => choose(l) }, l)));
}

function reason(d) {
  // Names are compared in lower case; a level is shown as people write it.
  d = { ...d, marker: d.marker?.replace(/\b[abc][12]\b/g, (l) => l.toUpperCase()) };
  if (d.doubt === "Conflict") return t.conflict(d, format(d.estimate));
  const why = t.why[d.origin](d);
  if (["Estimate", "Unknown"].includes(d.origin) || !d.estimate || d.knownWords < 80) return why;
  const inside = d.level[0] <= (d.estimate[1] ?? d.estimate[0]) && (d.level[1] ?? d.level[0]) >= d.estimate[0];
  return `${why} ${inside ? t.agrees : t.looks(format(d.estimate))}`;
}

function kindEditor(d) {
  const toggle = (list, id) => (list.includes(id) ? list.filter((x) => x !== id) : [...list, id]);
  const tag = (kind, id, on) => h("button.toggle" + (on ? ".on" : ""), { type: "button", "aria-pressed": String(on), onclick: () => edit(d.id, { [kind]: toggle(d[kind], id) }) }, names[kind].get(id));
  const rest = [...names.topics].filter(([id]) => !d.topics.includes(id)).sort((a, b) => a[1].localeCompare(b[1], document.documentElement.lang));
  return h("div.stack", null, h("div.line", null, [...names.types.keys()].map((id) => tag("types", id, d.types.includes(id)))), h("div.line", null, d.topics.map((id) => tag("topics", id, true))),
    h("select.field", { "aria-label": t.addTopic, onchange: (e) => edit(d.id, { topics: [...d.topics, e.target.value] }) }, h("option", { value: "" }, t.addTopic), rest.map(([id, name]) => h("option", { value: id }, name))));
}

const size = (bytes) => (bytes < 1e6 ? `${Math.max(1, Math.round(bytes / 1000))} kB` : `${(bytes / 1e6).toLocaleString(document.documentElement.lang, { maximumFractionDigits: 1 })} MB`);
function bar(share, level) {
  const e = h("div" + (level ? `.${level}` : ".other"));
  e.style.width = `${share * 100}%`;
  return e;
}
const mini = (r, note) => h("button.mini", { type: "button", onclick: () => pick(r.id), ondblclick: () => call("open", { id: r.id }) }, badge(r.level), h("span.grow", null, r.name, h("div.quiet", null, note)));

function detailPanel(d) {
  const has = inBasket(d.id);
  const level = d.origin === "Manual" && !d.level[1] ? d.level[0] : null;
  const related = [d.key && mini(d.key, t.key), d.material && mini(d.material, t.materialOf), d.versionsList.map((r) => mini(r, `${t.version} · ${r.extension}`)), d.copies.map((r) => mini(r, `${t.copy} · ${r.folder}`))].flat().filter(Boolean);
  const facts = [d.exercises.length && `${t.exercises}: ${d.exercises.map((x) => names.exercises.get(x)?.toLowerCase()).join(", ")}`, d.examPart && `${t.exam}: ${d.examPart}`].filter(Boolean);
  const saveNotes = (patch) => call("edit", { id: d.id, patch }).then(() => { Object.assign(d, patch); toast(t.saved); });
  return h("div.panel", null,
    h("div.line", null, h("h2.grow.text", null, d.name), h("button.icon.star" + (d.favorite ? ".on" : ""), { type: "button", "aria-label": t.favorite, "aria-pressed": String(d.favorite), title: t.favorite, onclick: () => edit(d.id, { favorite: !d.favorite }) }, icon("heart"))),
    h("div", null, h("div.quiet.text", null, d.path), d.status === "Missing" && h("div.warn", null, t.gone), d.status === "Error" && h("div.warn", { title: d.error }, t.unreadable)),
    h("div.two", null, button(t.open, () => call("open", { id: d.id }), { main: true }), button(has ? t.fromLesson : t.toLesson, () => toggleBasket(d.id))),
    h("div.line", { role: "group", "aria-label": t.rating }, h("span.soft.grow", null, t.rating), [1, 2, 3, 4, 5].map((n) => h("button.icon.star.small" + (n <= d.rating ? ".on" : ""), { type: "button", "aria-label": t.rate(n), "aria-pressed": String(n <= d.rating), title: t.rate(n), onclick: () => edit(d.id, { rating: n === d.rating ? 0 : n }) }, icon("star")))),
    h("div.stack", null, h("h3", null, d.level ? `${t.level} ${format(d.level)}` : t.noLevel), h("p.soft", null, reason(d)), scale(d.level, (l) => edit(d.id, { level: { level: l, max: null } })),
      d.origin === "Manual" ? link(t.reset, () => edit(d.id, { level: { level: null, max: null } })) : h("span.quiet", null, t.wrong),
      level && level !== "C2" && link(t.range(level, LEVELS[LEVELS.indexOf(level) + 1]), () => edit(d.id, { level: { level, max: LEVELS[LEVELS.indexOf(level) + 1] } })),
      level && d.inFolder > 1 && link(t.folderLevel(level, d.folder, d.inFolder), async () => { await call("set_folder_level", { folder: d.folder, level }); toast(t.folderDone(level, d.folder)); await refresh(); }),
      d.origin === "FolderRule" && link(t.folderOff, async () => { await call("set_folder_level", { folder: d.ruleFolder, level: null }); await refresh(); })),
    h("div.stack", null, h("div.line", null, h("h3.grow", null, t.what), link(state.editing ? t.done : t.change, () => { state.editing = !state.editing; draw(); })),
      state.editing ? kindEditor(d) : h("p.soft", null, [...d.types.map((x) => names.types.get(x)), ...d.topics.map((x) => names.topics.get(x))].join(", ") || "–"), facts.map((f) => h("p.soft", null, f))),
    related.length > 0 && h("div.stack", null, h("h3", null, t.related), related),
    d.similar.length > 0 && h("div.stack", null, h("h3", null, t.similar), d.similar.map((r) => mini(r, describe(r)))),
    h("div.stack", null, h("h3", null, t.notes),
      h("input.field", { value: d.tags.join(", "), placeholder: t.tags, "aria-label": t.tags, onchange: (e) => saveNotes({ tags: e.target.value.split(",").map((x) => x.trim()).filter(Boolean) }) }),
      h("textarea.field", { value: d.note, placeholder: t.note, "aria-label": t.note, onchange: (e) => saveNotes({ note: e.target.value }) })),
    d.excerpt && h("div.stack", null, h("h3", null, t.preview), h("div.paper.quiet", null, d.excerpt.slice(0, 500) + (d.excerpt.length > 500 ? "…" : ""))),
    d.profile && h("details.group", null, h("summary", null, t.byLevel), h("div.profile", null, d.profile.map((share, i) => [h("span", null, LEVELS[i] ?? t.unlisted), h("div.track", null, bar(share, LEVELS[i])), h("span.quiet", null, `${Math.round(share * 100)} %`)]))),
    h("div.stack", null, h("h3", null, t.file), h("p.soft", null, [d.extension, d.pages && t.pages(d.pages), d.words && t.words(d.words), size(d.size), d.language && t.languages[d.language], t.changed(new Date(d.modified).toLocaleDateString(document.documentElement.lang))].filter(Boolean).join(" · "))),
    h("div", null, link(t.reveal, () => call("reveal", { id: d.id }))));
}

// ---- Review ----

async function nextReview(keep = false) {
  const queue = (await call("review_queue")) ?? [];
  const waiting = queue.filter((id) => !state.skipped.includes(id));
  const stay = keep && waiting.includes(state.picked);
  if (!stay) {
    state.picked = waiting[0] ?? queue[0] ?? null;
    if (!waiting.length) state.skipped = [];
    state.choice = undefined;
    state.wholeFolder = false;
  }
  await loadDetail();
  // The app's guess is offered first; in a conflict, what the name says.
  if (state.choice === undefined) state.choice = state.detail?.level?.[0] ?? null;
  draw();
}

async function confirmReview() {
  const d = state.detail;
  if (!d || !state.choice) return;
  // Agreeing with a range keeps the range.
  const max = state.choice === d.level?.[0] ? (d.level[1] ?? null) : null;
  if (state.wholeFolder) await call("set_folder_level", { folder: d.folder, level: state.choice });
  else await call("edit", { id: d.id, patch: { level: { level: state.choice, max } } });
  home = await call("overview");
  await nextReview();
}

function skipReview() {
  state.skipped.push(state.picked);
  nextReview();
}

function reviewPage() {
  const d = state.detail;
  if (!d) return [h("div.first", null, h("h1", null, t.reviewDone), h("p.soft", null, t.reviewDoneText), button(t.search, () => go("search"), { main: true }))];
  const guess = d.level?.[0];
  const label = !state.choice ? t.choose : state.choice === guess ? t.agree(format(d.level)) : t.correct(state.choice);
  return [
    h("section.head", null, h("div.line", null, h("h1.grow", null, t.reviewTitle), h("span.quiet", null, t.remaining(home.review))), h("p.soft", null, t.reviewText)),
    h("div.review", null,
      h("section.panel.scroll", { "aria-label": t.preview }, h("div", null, h("h2", null, d.name), h("div.quiet.text", null, d.path)), h("div.paper", null, d.excerpt || t.noText), h("div", null, button(t.open, () => call("open", { id: d.id })))),
      h("section.panel.scroll", null,
        h("div.stack", null, h("h3", null, d.level ? `${t.level} ${format(d.level)}` : t.noLevel), h("p.soft", null, reason(d)), scale(state.choice && [state.choice, state.choice === guess ? d.level[1] : null], (l) => { state.choice = l; draw(); })),
        h("div.stack", null, h("h3", null, t.what), h("p.soft", null, [...d.types.map((x) => names.types.get(x)), ...d.topics.map((x) => names.topics.get(x))].join(", ") || "–")),
        d.inFolder > 1 && state.choice && h("label.check", null, h("input", { type: "checkbox", checked: state.wholeFolder, onchange: (e) => (state.wholeFolder = e.target.checked) }), h("span", null, t.folderLevel(state.choice, d.folder, d.inFolder))),
        h("div.two", null, button(label, confirmReview, { main: true, big: true, disabled: !state.choice }), button(t.skip, skipReview, { big: true })),
        h("p.quiet", null, t.keys))),
  ];
}

// ---- Lessons and settings ----

async function lessonsPage() {
  const cards = await Promise.all(home.lessons.map(async (lesson) => {
    const rows = (await call("rows", { ids: lesson.entries })) ?? [];
    let asked = false;
    const remove = async (e) => {
      if (!asked) { asked = true; e.target.textContent = t.sure; return; }
      await call("delete_lesson", { name: lesson.name });
      await refresh();
    };
    const show = async (r) => { state.page = "search"; state.filters = noFilters(); await setQuery("", false); await pick(r.id); };
    return h("section.panel", null, h("div.line", null, h("h2.grow", null, lesson.name), h("span.quiet", null, new Date(lesson.created).toLocaleDateString(document.documentElement.lang))),
      h("div", null, rows.map((r) => h("button.mini", { type: "button", onclick: () => show(r) }, badge(r.level), h("span.grow", null, r.name)))),
      h("div.line", null, button(t.useAgain, async () => { await call("set_basket", { ids: rows.map((r) => r.id) }); await refresh(); }, { main: true }), button(t.copyTo, () => copyFiles(rows.map((r) => r.id))), button(t.remove1, remove)));
  }));
  return [h("div.scroll", null, h("div.page", null, h("h1", null, t.lessons), cards.length ? cards : h("p.soft", null, t.noLessons)))];
}

async function chooseFolder() {
  if (await call("choose_folder")) {
    Object.assign(state, { page: "search", query: "", filters: noFilters(), away: false, picked: null });
    await refresh();
  }
}

function settingsPage() {
  const s = home.settings;
  const save = saveSettings;
  const check = (text, checked, change) => h("label.check", null, h("input", { type: "checkbox", checked, onchange: (e) => change(e.target.checked) }), text);
  const a = home.agreement;
  const others = s.recent.filter((r) => r !== home.root);
  return [h("div.scroll", null, h("div.page", null, h("h1", null, t.settings),
    h("section.panel", null, h("h3", null, t.folder), h("p.text", null, home.root), state.away && h("p.warn", null, t.unavailable),
      h("div.line", null, button(t.otherFolder, chooseFolder), button(t.checkNow, () => { state.asked = true; call("check"); }, { disabled: !!state.progress })),
      others.length > 0 && h("div.stack", null, h("span.quiet", null, t.recent), others.map((root) => link(root, async () => { await call("switch_folder", { root }); state.away = false; state.filters = noFilters(); await refresh(); }))),
      check(t.auto, s.auto_check, (v) => save({ autoCheck: v })), check(t.media, s.media, (v) => save({ media: v })),
      home.missing > 0 && h("div.stack", null, h("p.soft", null, t.missingFiles(home.missing)), h("div", null, button(t.forget, () => call("forget_missing").then(refresh))))),
    h("section.panel", null, h("h3", null, t.accuracy), h("p.soft", null, a.files >= 20 ? `${t.accuracyText(a)} ${t.accuracyShift}` : t.accuracyFew(a.files))),
    h("section.panel", null, h("label.stack", null, h("h3", null, t.theme), h("select.field", { onchange: (e) => save({ theme: e.target.value }) }, Object.entries(t.themes).map(([v, name]) => h("option", { value: v, selected: v === s.theme }, name)))),
      h("label.stack", null, h("h3", null, t.language), h("select.field", { value: s.language, onchange: (e) => save({ language: e.target.value }) },
      [["", t.system], ["cs", "Čeština"], ["en", "English"]].map(([v, name]) => h("option", { value: v, selected: v === s.language }, name)))), h("span.quiet", null, `${t.version1} ${home.version}`))))];
}

const welcomePage = () => [h("div.first", null, h("h1", null, t.welcome), h("p.soft", null, t.welcomeText), button(t.chooseFolder, chooseFolder, { main: true, big: true }))];

// ---- Drawing and events ----

/** Draws again; the keyboard stays on the filter it was on. */
async function draw() {
  const key = document.activeElement?.dataset.key;
  await drawAll();
  if (key) document.querySelector(`[data-key="${CSS.escape(key)}"]`)?.focus();
}

async function drawAll() {
  drawBar();
  drawTray();
  const page = document.getElementById("page");
  if (!home.root) return page.replaceChildren(...welcomePage());
  if (state.page === "search") return drawSearch();
  const top = page.dataset.shown === state.page ? page.querySelector(".scroll")?.scrollTop : 0;
  const nodes = state.page === "review" ? reviewPage() : state.page === "lessons" ? await lessonsPage() : settingsPage();
  page.replaceChildren(...nodes);
  page.dataset.shown = state.page;
  if (state.page !== "review" && top) page.querySelector(".scroll").scrollTop = top;
}

const typing = (e) => e.target.matches("input:not([type=checkbox], [type=radio]), textarea, select");
document.addEventListener("keydown", (e) => {
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "f") {
    e.preventDefault();
    return go("search").then(() => document.getElementById("query").select());
  }
  if (e.key === "F5") {
    e.preventDefault();
    state.asked = true;
    return call("check");
  }
  if (state.page === "search" && (e.key === "ArrowDown" || e.key === "ArrowUp") && (!typing(e) || e.target.id === "query")) {
    e.preventDefault();
    return moveSelection(e.key === "ArrowDown" ? 1 : -1);
  }
  if (state.page === "review" && !typing(e) && !e.ctrlKey && !e.altKey) {
    const n = Number(e.key);
    if (n >= 1 && n <= 6) { state.choice = LEVELS[n - 1]; return draw(); }
    // On a button or a check box these keys do what the user sees.
    if (e.target.matches("button, input")) return;
    if (e.key === "Enter") return confirmReview();
    if (e.key === " ") { e.preventDefault(); return skipReview(); }
  }
});

let refreshTimer;
listen("changed", () => {
  // Several batches a second may arrive during the first check.
  refreshTimer ??= setTimeout(() => { refreshTimer = undefined; if (!state.naming && !typing({ target: document.activeElement ?? document.body }) || state.page === "search" && document.activeElement?.id === "query") refresh(); }, 400);
});
listen("progress", async ({ payload: p }) => {
  state.progress = p.state === "listing" ? t.listing : p.state === "reading" ? t.reading(p.done, p.total) : null;
  if (p.state === "unavailable") state.away = true;
  if (p.state === "done") {
    state.away = false;
    const changes = t.changes(p.summary);
    if (changes) toast(t.updated(changes));
    else if (state.asked) toast(t.upToDate);
    state.asked = false;
    home = await call("overview");
  }
  if (p.state === "reading") return drawBar();
  if (!state.naming) draw();
});
listen("problem", ({ payload }) => toast(t.failed(payload)));

matchMedia("(prefers-color-scheme: dark)").addEventListener("change", useLanguage);

allNames = await invoke("names");
await refresh();
