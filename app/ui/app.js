import { format, strings } from "./strings.js";

const { invoke } = window.__TAURI__.core;
const { listen } = window.__TAURI__.event;
const $ = (id) => document.getElementById(id);
const LEVELS = ["A1", "A2", "B1", "B2", "C1", "C2"];
const PAGE = 60;
const PANEL = { min: 320, normal: 392 };

let t = strings.cs;
let czech = true;
/** id → name in the language of the window */
const names = { types: new Map(), topics: new Map(), exercises: new Map() };
let allNames;
const categories = new Map(); // topic id → "Grammar", "Vocabulary", "Occasion", "Exam"
let home; // overview(): counts, settings, basket, lessons

const state = {
  page: "search", query: "", filters: noFilters(), limit: PAGE, unfolded: new Set(), savedOpen: false,
  results: null, picked: null, detail: null, editing: false,
  skipped: [], choice: null, wholeFolder: false, naming: false, progress: null, percent: null, away: false,
};

function noFilters() {
  return { levels: [], noLevel: false, types: [], topics: [], exercises: [], tags: [], languages: [], kinds: [], folder: null, favorite: false, duplicates: false, unreadable: false, missing: false, rating: 0 };
}
const active = () => Object.values(state.filters).reduce((n, v) => n + (Array.isArray(v) ? v.length : v ? 1 : 0), 0);

/* ---------- small helpers ---------- */

// Builds an element. Text is always inserted as text, so file names cannot inject markup.
function h(tag, props, ...kids) {
  const [name, ...classes] = tag.split(".");
  const el = document.createElement(name || "div");
  if (classes.length) el.className = classes.join(" ");
  for (const [k, v] of Object.entries(props ?? {})) {
    if (v === undefined || v === null || v === false) continue;
    if (k.startsWith("on")) el.addEventListener(k.slice(2), v);
    else if (k in el && k !== "list") el[k] = v;
    else el.setAttribute(k, v === true ? "" : v);
  }
  el.append(...kids.flat(Infinity).filter((k) => k !== null && k !== undefined && k !== false && k !== ""));
  return el;
}

const icons = {
  find: "M10.5 17a6.5 6.5 0 1 0 0-13 6.5 6.5 0 0 0 0 13zM15.5 15.5L20 20",
  check: "M5 13l5 5L20 7",
  doubt: "M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM9.5 9.5a2.5 2.5 0 1 1 3.5 2.3c-.6.3-1 .9-1 1.6v.6M12 17v.01",
  book: "M4 5.5A2.5 2.5 0 0 1 6.5 3H20v15H6.5A2.5 2.5 0 0 0 4 20.5zM4 20.5A2.5 2.5 0 0 0 6.5 23H20v-5",
  folder: "M3 6.5A1.5 1.5 0 0 1 4.5 5H9l2 2.5h8.5A1.5 1.5 0 0 1 21 9v9.5a1.5 1.5 0 0 1-1.5 1.5h-15A1.5 1.5 0 0 1 3 18.5z",
  gear: "M4 7h10M18 7h2M4 17h2M10 17h10M14 4.5v5M10 14.5v5",
  keys: "M3 7h18v11H3zM7 11h.01M11 11h.01M15 11h.01M8 15h8",
  star: "M12 3.5l2.6 5.4 5.9.8-4.3 4.1 1 5.9-5.2-2.8-5.2 2.8 1-5.9L3.5 9.7l5.9-.8z",
  heart: "M12 20s-7.5-4.6-7.5-10.2A4.3 4.3 0 0 1 12 7.3a4.3 4.3 0 0 1 7.5 2.5C19.5 15.4 12 20 12 20z",
  plus: "M12 5v14M5 12h14",
  cross: "M7 7l10 10M17 7L7 17",
  twist: "M8 4l8 8-8 8",
  bag: "M5 8h14l-1 12H6zM9 8V6a3 3 0 0 1 6 0v2",
  reload: "M20 12a8 8 0 1 1-2.4-5.7M20 3v4.5h-4.5",
  open: "M14 4h6v6M20 4l-9 9M18 14v5a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V7a1 1 0 0 1 1-1h5",
};
function icon(name) {
  const ns = "http://www.w3.org/2000/svg";
  const s = document.createElementNS(ns, "svg");
  s.setAttribute("viewBox", "0 0 24 24");
  s.setAttribute("aria-hidden", "true");
  const p = document.createElementNS(ns, "path");
  for (const [k, v] of Object.entries({ d: icons[name], fill: "none", stroke: "currentColor", "stroke-width": 2, "stroke-linecap": "round", "stroke-linejoin": "round" })) p.setAttribute(k, v);
  s.append(p);
  return s;
}
const iconButton = (name, label, onclick, pressed, cls = "") => h("button.icon" + cls, { type: "button", title: label, "aria-label": label, "aria-pressed": pressed == null ? null : String(pressed), onclick }, icon(name));
const segment = (options, value, pick, label) => h("div.seg", { role: "group", "aria-label": label },
  options.map(([v, text]) => h("button", { type: "button", "aria-pressed": String(v === value), onclick: () => v !== value && pick(v) }, text)));
const btn = (text, onclick, cls = "", more = {}) => h("button.btn" + cls, { type: "button", onclick, ...more }, text);
const link = (text, onclick, more = {}) => h("button.link", { type: "button", onclick, ...more }, text);
const badge = (level) => h(`span.level${level ? "." + level[0] : ""}${level?.[1] ? ".wide" : ""}`, null, format(level));
/** Puts the children in place; false and empty values are left out, as in h(). */
const fill = (el, ...kids) => el.replaceChildren(...kids.flat(Infinity).filter((k) => k !== null && k !== undefined && k !== false && k !== ""));
const baseName = (path) => path.split(/[\\/]/).filter(Boolean).pop() ?? path;

function dialog(kind, ...content) {
  return new Promise((done) => {
    const d = h("dialog" + kind, { onclose: () => { d.remove(); done(d.returnValue); } });
    d.append(...content.flat().filter(Boolean).map((c) => (typeof c === "function" ? c(d) : c)));
    document.body.append(d);
    d.showModal();
  });
}

let toastTimer;
function toast(text) {
  const box = $("toast");
  box.textContent = text;
  box.className = "on";
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => (box.className = ""), 3800);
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
  const theme = home.settings.theme === "grey" ? "dark" : home.settings.theme;
  document.documentElement.dataset.theme = theme || system;
  for (const [id, , , category] of allNames.topics) categories.set(id, category);
  for (const kind of Object.keys(names)) names[kind] = new Map(allNames[kind].map(([id, english, cs]) => [id, czech ? cs : english]));
}

/* ---------- data ---------- */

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

const saveSettings = async (patch) => { await call("change_settings", { patch }); await refresh(); };

async function go(page) {
  state.page = page;
  state.naming = false;
  if (page === "review") {
    state.skipped = [];
    await nextReview();
  } else {
    draw();
    if (page === "search") $("query")?.focus();
  }
}

/* ---------- side bar: folder, pages, filters ---------- */

function setFilters(patch) {
  Object.assign(state.filters, patch);
  state.limit = PAGE;
  state.picked = null;
  if (state.page !== "search") state.page = "search";
  return runSearch();
}
const toggled = (list, value) => (list.includes(value) ? list.filter((x) => x !== value) : [...list, value]);

/** Which groups the user opened or closed, kept in this window's storage. */
const folds = {
  read() { try { return JSON.parse(localStorage.getItem("folds")) ?? {}; } catch { return {}; } },
  write(key, open) { try { localStorage.setItem("folds", JSON.stringify({ ...folds.read(), [key]: open })); } catch { /* only a convenience */ } },
};

function drawSide() {
  const side = $("side");
  const at = side.querySelector(".tree")?.scrollTop ?? 0;
  const brand = h("div.brand", null, "TeachingMaterials", h("div.row", null, iconButton("keys", `${t.help} (F1)`, showKeys), iconButton("gear", t.settings, openSettings)));
  if (!home.root) return fill(side, brand);
  const folder = baseName(home.root);
  const status = state.progress ?? (state.away ? t.unavailable : t.materials(home.total));
  const tab = (page, iconName, text, count, warn) => h("button", { type: "button", "aria-current": state.page === page ? "page" : null, onclick: () => go(page) },
    icon(iconName), text, count ? h("span.count" + (warn ? ".warn" : ""), null, String(count)) : "");
  const n = active();
  fill(side, brand,
    h("button.where", { type: "button", title: home.root, onclick: openSettings }, icon("folder"), h("span", null, h("b", null, folder), h("small", null, status))),
    h("nav", null, tab("search", "find", t.search), tab("review", "doubt", t.review, home.review, true), tab("lessons", "book", t.lessons, home.lessons.length)),
    h("div.filters-head", null, h("h2", null, t.filters), n > 0 && link(`${t.clearFilters} (${n})`, () => setFilters(noFilters()), { "data-key": "clear" })),
    h("div.tree", { "aria-label": t.filters }, filterGroups()));
  side.querySelector(".tree").scrollTop = at;
}

function filterGroups() {
  const r = state.results;
  const f = state.filters;
  if (!r) return [];
  const opt = (key, text, n, on, change) => h("label.opt" + (on ? ".on" : "") + (!n && !on ? ".zero" : ""), null,
    h("input", { type: "checkbox", checked: on, "data-key": key, onchange: change }), h("span", { title: text }, text), h("small", null, String(n)));
  const group = (key, open, picked, ...content) => {
    const inner = content.flat(Infinity).filter(Boolean);
    if (!inner.length) return null;
    const e = h("details.fg", { open: picked > 0 || (folds.read()[key] ?? open) }, h("summary", null, icon("twist"), t.groups[key], picked > 0 && h("span.on", null, String(picked))), h("div.fg-body", null, inner));
    e.addEventListener("toggle", () => folds.write(key, e.open));
    return e;
  };
  // Ticked values stay visible even when nothing is left of them; long lists are cut.
  const list = (key, field, values, name, max = 7) => {
    const all = [...values, ...f[field].filter((id) => !values.some((v) => v[0] === id)).map((id) => [id, 0])].filter(([id]) => key === "tags" || name(id));
    const shown = state.unfolded.has(key) ? all : all.filter(([id], i) => i < max || f[field].includes(id));
    return [...shown.map(([id, n]) => opt(`${key}:${id}`, name(id), n, f[field].includes(id), () => setFilters({ [field]: toggled(f[field], id) }))),
      all.length > shown.length && link(t.moreValues(all.length - shown.length), () => { state.unfolded.add(key); draw(); }),
      state.unfolded.has(key) && all.length > max && link(t.less, () => { state.unfolded.delete(key); draw(); })];
  };
  const topicList = (key, ...wanted) => {
    const own = f.topics.filter((id) => wanted.includes(categories.get(id)));
    const values = [...r.topics.filter(([id]) => wanted.includes(categories.get(id))), ...own.filter((id) => !r.topics.some((v) => v[0] === id)).map((id) => [id, 0])];
    const shown = state.unfolded.has(key) ? values : values.filter(([id], i) => i < 7 || own.includes(id));
    return [own.length, [...shown.map(([id, n]) => opt(`${key}:${id}`, names.topics.get(id), n, own.includes(id), () => setFilters({ topics: toggled(f.topics, id) }))),
      values.length > shown.length && link(t.moreValues(values.length - shown.length), () => { state.unfolded.add(key); draw(); }),
      state.unfolded.has(key) && values.length > 7 && link(t.less, () => { state.unfolded.delete(key); draw(); })]];
  };
  const flag = (key, text, n) => (n > 0 || f[key]) && opt(key, text, n, f[key], () => setFilters({ [key]: !f[key] }));
  const anyLevel = f.levels.length > 0;
  const levels = h("div.levels", null, r.levels.map(([l, n]) => {
    const on = f.levels.includes(l);
    return h(`button.level.${l}${anyLevel && !on ? ".faded" : ""}${n ? "" : ".zero"}`, { type: "button", "data-key": `level:${l}`, "aria-pressed": String(on), title: `${l}: ${t.materials(n)}`, onclick: () => setFilters({ levels: toggled(f.levels, l) }) }, l, h("small", null, String(n)));
  }));
  const [topicsOn, topics] = topicList("topics", "Vocabulary", "Occasion");
  const [grammarOn, grammar] = topicList("grammar", "Grammar");
  const [examsOn, exams] = topicList("exams", "Exam");
  const folder = f.folder ?? "";
  const mine = (f.favorite ? 1 : 0) + (f.rating ? 1 : 0);
  return [
    group("level", true, f.levels.length + (f.noLevel ? 1 : 0), levels, flag("noLevel", t.noLevelShort, r.noLevel)),
    group("mine", true, mine, flag("favorite", t.special.Favorite, r.favorites),
      (r.rated > 0 || f.rating > 0) && [5, 4, 3].map((n) => h("label.opt" + (f.rating === n ? ".on" : ""), null, h("input", { type: "radio", name: "rating", checked: f.rating === n, "data-key": `rating:${n}`, onclick: () => setFilters({ rating: f.rating === n ? 0 : n }) }), h("span", null, t.stars(n))))),
    group("types", true, f.types.length, list("types", "types", r.types, (id) => names.types.get(id))),
    group("topics", true, topicsOn, topics),
    group("grammar", false, grammarOn, grammar),
    group("exercises", false, f.exercises.length, list("exercises", "exercises", r.exercises, (id) => names.exercises.get(id))),
    group("exams", false, examsOn, exams),
    group("tags", true, f.tags.length, list("tags", "tags", r.tags, (id) => id)),
    group("folder", false, folder ? 1 : 0, h("div.folders", null,
      folder && h("label.opt.on", null, h("input", { type: "checkbox", checked: true, "data-key": "folder-off", onchange: () => setFilters({ folder: null }) }), h("span", { title: folder }, folder)),
      folder && link(t.up, () => setFilters({ folder: folder.includes("/") ? folder.slice(0, folder.lastIndexOf("/")) : null })),
      r.folders.map(([path, n]) => h("label.opt", { style: `--depth:${folder ? 1 : 0}` }, h("input", { type: "checkbox", checked: false, "data-key": `folder:${path}`, onchange: () => setFilters({ folder: path }) }), h("span", { title: path }, baseName(path)), h("small", null, String(n)))))),
    group("languages", false, f.languages.length, r.languages.length + f.languages.length > 1 && list("languages", "languages", r.languages, (id) => t.languages[id] ?? id)),
    group("kinds", false, f.kinds.length, list("kinds", "kinds", r.kinds, (id) => t.formats[id])),
    group("tidy", false, (f.duplicates ? 1 : 0) + (f.unreadable ? 1 : 0) + (f.missing ? 1 : 0), flag("duplicates", t.special.Duplicates, r.duplicates), flag("unreadable", t.unreadableFiles, r.unreadable), flag("missing", t.special.Missing, r.missing)),
  ];
}

/* ---------- the list ---------- */

const meaningText = (p) => {
  switch (p.kind) {
    case "Level": return format(p.value);
    case "Type": return names.types.get(p.value);
    case "Topic": return names.topics.get(p.value);
    case "Exercise": return names.exercises.get(p.value);
    default: return p.value ?? t.special[p.kind];
  }
};

/** Every ticked filter as a chip that takes it away again. */
function filterChips() {
  const f = state.filters;
  const chip = (kind, text, off) => h("button.chip.on", { type: "button", title: t.remove(text), "aria-label": t.remove(text), onclick: () => setFilters(off) }, kind && h("span.kind", null, kind), h("b", null, text), icon("cross"));
  return [
    ...f.levels.map((l) => chip(t.kinds.Level, l, { levels: f.levels.filter((x) => x !== l) })),
    f.noLevel && chip("", t.noLevelShort, { noLevel: false }),
    f.favorite && chip("", t.special.Favorite, { favorite: false }),
    f.rating > 0 && chip("", t.stars(f.rating), { rating: 0 }),
    ...f.types.map((x) => chip(t.kinds.Type, names.types.get(x), { types: f.types.filter((y) => y !== x) })),
    ...f.topics.map((x) => chip(t.kinds.Topic, names.topics.get(x), { topics: f.topics.filter((y) => y !== x) })),
    ...f.exercises.map((x) => chip(t.kinds.Exercise, names.exercises.get(x), { exercises: f.exercises.filter((y) => y !== x) })),
    ...f.tags.map((x) => chip(t.kinds.Tag, x, { tags: f.tags.filter((y) => y !== x) })),
    f.folder && chip(t.kinds.Folder, baseName(f.folder), { folder: null }),
    ...f.languages.map((x) => chip(t.kinds.Language, t.languages[x] ?? x, { languages: f.languages.filter((y) => y !== x) })),
    ...f.kinds.map((x) => chip(t.kinds.Extension, t.formats[x], { kinds: f.kinds.filter((y) => y !== x) })),
    f.duplicates && chip("", t.special.Duplicates, { duplicates: false }),
    f.unreadable && chip("", t.unreadableFiles, { unreadable: false }),
    f.missing && chip("", t.special.Missing, { missing: false }),
  ].filter(Boolean);
}

function setQuery(query, focus = true) {
  if (state.query !== query) state.picked = null; // the best result of the new question
  state.query = query;
  state.limit = PAGE;
  const input = $("query");
  if (input && input.value !== query) input.value = query;
  if (focus) input?.focus();
  return runSearch();
}

/** What the search understood, as chips that take a part out of the query. */
function queryChips() {
  const parts = state.results?.parts ?? [];
  return parts.map((p, i) => {
    const text = meaningText(p);
    const plain = ["Words", "Phrase", "Without"].includes(p.kind);
    return h("button.chip.text", { type: "button", title: t.remove(text), "aria-label": t.remove(text), onclick: () => setQuery(parts.filter((_, j) => j !== i).map((x) => x.typed).join(" ")) },
      !plain && h("span.kind", null, t.kinds[p.kind]), h("b", null, text), icon("cross"));
  });
}

function describe(r) {
  return [r.types.map((x) => names.types.get(x)).join(", "), r.topics.map((x) => names.topics.get(x)?.toLowerCase()).join(", "), r.pages ? t.pages(r.pages) : "", r.extension].filter(Boolean).join(" · ");
}

function row(r) {
  const has = inBasket(r.id);
  return h("div.mat" + (r.status === "Missing" ? ".gone" : ""), { role: "option", "aria-selected": String(r.id === state.picked), "data-id": r.id, onclick: () => pick(r.id), ondblclick: () => call("open", { id: r.id }) },
    badge(r.level),
    h("div", { style: "min-width:0" }, h("div.name", { title: r.name }, r.name),
      h("div.meta", { title: r.folder }, describe(r), r.hasKey && h("span.key", null, ` · + ${t.key.toLowerCase()}`), r.folder && ` · ${r.folder}`)),
    h("div.side", null, r.favorite && icon("heart"), r.rating > 0 && h("span.stars", { "aria-label": t.rate(r.rating) }, "★".repeat(r.rating)),
      iconButton(has ? "check" : "plus", has ? t.fromLesson : t.addToLesson, (e) => { e.stopPropagation(); toggleBasket(r.id); }, has, ".add")));
}

function drawMain() {
  const main = $("main");
  if (!$("query")) {
    let timer;
    const input = h("input", { id: "query", type: "text", value: state.query, placeholder: t.placeholder, autocomplete: "off", spellcheck: false, "aria-label": t.ask,
      oninput: (e) => { $("clear").hidden = !e.target.value; clearTimeout(timer); timer = setTimeout(() => setQuery(e.target.value, false), 120); },
      onkeydown: (e) => {
        if (e.key === "Enter" && state.picked) call("open", { id: state.picked });
        if (e.key === "Escape") setQuery("");
      } });
    fill(main, 
      h("div.top", null,
        h("div.row", null, h("div.search", null, icon("find"), input, Object.assign(iconButton("cross", t.clearAll, () => { $("clear").hidden = true; setQuery(""); }), { id: "clear", hidden: !state.query })), h("label.sort", { title: t.sortBy }, h("select", { id: "sort", "aria-label": t.sortBy }))),
        h("div", { id: "chips" }), h("div", { id: "saved" })),
      h("div.progress.idle", { id: "progress" }, h("i")),
      h("div.list", { id: "list", role: "listbox", tabIndex: 0, "aria-label": t.search }));
    main.dataset.language = "";
  }
  if (main.dataset.language !== document.documentElement.lang) {
    $("query").placeholder = t.placeholder;
    main.dataset.language = document.documentElement.lang;
  }
  const sort = $("sort");
  fill(sort, ...Object.entries(t.sorts).map(([id, text]) => h("option", { value: id, selected: id === home.settings.sort }, text)));
  sort.onchange = (e) => saveSettings({ sort: e.target.value });

  const r = state.results;
  const chips = [...queryChips(), ...filterChips()];
  fill($("chips"), h("div.chips", null,
    r && h("span.found", null, h("b", null, t.materials(r.total)), r.total !== home.total && ` ${t.ofAll(home.total)}`),
    chips,
    chips.length > 1 && link(t.clearAll, () => { state.filters = noFilters(); setQuery("", false); }),
    h("span.gap"),
    h("button.btn.quiet.small", { type: "button", "aria-expanded": String(state.savedOpen), onclick: () => { state.savedOpen = !state.savedOpen; draw(); } }, t.savedSearches)));
  fill($("saved"), state.savedOpen ? savedList() : "");
  $("saved").hidden = !state.savedOpen;

  const p = $("progress");
  p.className = "progress" + (state.progress ? (state.percent == null ? " wait" : "") : " idle");
  p.firstChild.style.width = state.percent == null ? "" : `${state.percent}%`;

  const list = $("list");
  const question = JSON.stringify([state.query, state.filters, home.settings.sort]);
  const top = list.dataset.query === question ? list.scrollTop : 0;
  list.dataset.query = question;
  fill(list, 
    state.away && h("div.box", null, t.unavailable),
    ...(r?.rows.map(row) ?? []),
    r && !r.total && h("div.none", null, h("p", null, state.query.trim() || active() ? t.nothing : (state.progress ?? t.emptyFolder)),
      (state.query.trim() || active() > 0) && btn(t.clearAll, () => { state.filters = noFilters(); setQuery("", false); })),
    r && r.total > r.rows.length && btn(t.more, () => { state.limit += PAGE * 2; runSearch(); }, ".more"));
  list.scrollTop = top;
}

function savedList() {
  const saved = home.settings.saved;
  const name = h("input", { type: "text", placeholder: t.searchName, "aria-label": t.searchName, maxLength: 60 });
  const save = async (e) => {
    e.preventDefault();
    const text = name.value.trim();
    if (!text) return name.focus();
    await saveSettings({ saved: [...saved.filter((x) => x.name !== text), { name: text, query: state.query, filters: state.filters }] });
    toast(t.searchSaved(text));
  };
  const use = (x) => { state.filters = { ...noFilters(), ...structuredClone(x.filters) }; state.savedOpen = false; setQuery(x.query, false); };
  return h("div.saved-list", null,
    saved.length ? h("div.chips", null, saved.map((x) => h("span.chip", null, h("button.link", { type: "button", onclick: () => use(x) }, x.name), h("button.link", { type: "button", title: t.remove1, "aria-label": `${t.remove1} ${x.name}`, onclick: () => saveSettings({ saved: saved.filter((y) => y !== x) }) }, "×")))) : h("small.dim", null, t.noSaved),
    (state.query.trim() || active() > 0) && h("form", { onsubmit: save }, name, h("button.btn", { type: "submit" }, t.saveSearch)));
}

function moveSelection(step) {
  const rows = state.results?.rows ?? [];
  const next = rows[rows.findIndex((r) => r.id === state.picked) + step];
  if (next) pick(next.id).then(() => document.querySelector('.mat[aria-selected="true"]')?.scrollIntoView({ block: "nearest" }));
}

/* ---------- the panel ---------- */

function scale(current, choose) {
  const on = (l) => !!current && l >= current[0] && l <= (current[1] ?? current[0]);
  return h("div.scale", { role: "group", "aria-label": t.level }, LEVELS.map((l) => h(`button.level.${l}`, { type: "button", "aria-pressed": String(on(l)), onclick: () => choose(l) }, l)));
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
  const tag = (kind, id, on) => h("button.chip", { type: "button", "aria-pressed": String(on), onclick: () => edit(d.id, { [kind]: toggle(d[kind], id) }) }, names[kind].get(id));
  const rest = [...names.topics].filter(([id]) => !d.topics.includes(id)).sort((a, b) => a[1].localeCompare(b[1], document.documentElement.lang));
  return h("div.editor", null, h("div.chips", null, [...names.types.keys()].map((id) => tag("types", id, d.types.includes(id)))),
    d.topics.length > 0 && h("div.chips", null, d.topics.map((id) => tag("topics", id, true))),
    h("select", { "aria-label": t.addTopic, onchange: (e) => edit(d.id, { topics: [...d.topics, e.target.value] }) }, h("option", { value: "" }, t.addTopic), rest.map(([id, name]) => h("option", { value: id }, name))));
}

const size = (bytes) => (bytes < 1e6 ? `${Math.max(1, Math.round(bytes / 1000))} kB` : `${(bytes / 1e6).toLocaleString(document.documentElement.lang, { maximumFractionDigits: 1 })} MB`);
const mini = (r, note, onclick = () => pick(r.id)) => h("button.mini", { type: "button", onclick, ondblclick: () => call("open", { id: r.id }), title: r.name }, badge(r.level), h("span", { style: "min-width:0" }, h("b", null, r.name), h("small.dim", null, note)));
const levelColor = { A1: "#7cc3a2", A2: "#4fae8c", B1: "#3e98a8", B2: "#2f6f96", C1: "#3f5f95", C2: "#5a4c9e" };

function drawPanel() {
  const panel = $("panel");
  const d = state.detail;
  const at = panel.dataset.id === state.picked ? panel.scrollTop : 0;
  panel.dataset.id = state.picked ?? "";
  // Do not pull a field from under the user's hands.
  if (panel.contains(document.activeElement) && document.activeElement.matches("input[type=text], textarea")) return;
  if (!d) return fill(panel, h("div.panel-empty", null, t.pickOne));
  const has = inBasket(d.id);
  const own = d.origin === "Manual" && !d.level?.[1] ? d.level[0] : null;
  const related = [d.key && mini(d.key, t.key), d.material && mini(d.material, t.materialOf), d.versionsList.map((r) => mini(r, `${t.version} · ${r.extension}`)), d.copies.map((r) => mini(r, `${t.copy} · ${r.folder}`))].flat().filter(Boolean);
  const saveNotes = (patch) => call("edit", { id: d.id, patch }).then(() => { Object.assign(d, patch); toast(t.saved); });
  const facts = [
    [t.facts.format, d.extension], d.pages && [t.facts.pages, String(d.pages)], d.words && [t.facts.words, d.words.toLocaleString(document.documentElement.lang)],
    [t.facts.size, size(d.size)], d.language && [t.facts.language, t.languages[d.language] ?? d.language], [t.facts.changed, new Date(d.modified).toLocaleDateString(document.documentElement.lang)],
  ].filter(Boolean);
  fill(panel, 
    h("div.part.head-part", null,
      h("div.name", null, badge(d.level), h("div", { style: "flex:1;min-width:0" }, h("h1", null, d.name), h("div.path", null, d.path)),
        iconButton("heart", t.favorite, () => edit(d.id, { favorite: !d.favorite }), d.favorite, ".fav")),
      d.status === "Missing" && h("div.box", null, t.gone), d.status === "Error" && h("div.box", { title: d.error }, t.unreadable),
      h("div.actions", null, btn(t.open, () => call("open", { id: d.id }), ".primary"), h("button.btn.with-icon" + (has ? ".on" : ""), { type: "button", onclick: () => toggleBasket(d.id) }, icon(has ? "check" : "plus"), has ? t.inLesson : t.addToLesson)),
      h("div.rating", { role: "group", "aria-label": t.rating }, h("span", null, t.rating),
        [1, 2, 3, 4, 5].map((n) => iconButton("star", t.rate(n), () => edit(d.id, { rating: n === d.rating ? 0 : n }), n <= d.rating)))),
    h("div.part", null,
      h("div.title", null, h("h2", null, d.level ? `${t.level} ${format(d.level)}` : t.noLevel)),
      h("small", null, reason(d)),
      scale(d.level, (l) => edit(d.id, { level: { level: l, max: null } })),
      h("div.links", null,
        d.origin === "Manual" ? link(t.reset, () => edit(d.id, { level: { level: null, max: null } })) : h("small", null, t.wrong),
        own && own !== "C2" && link(t.range(own, LEVELS[LEVELS.indexOf(own) + 1]), () => edit(d.id, { level: { level: own, max: LEVELS[LEVELS.indexOf(own) + 1] } })),
        own && d.inFolder > 1 && link(t.folderLevel(own, d.folder, d.inFolder), async () => { await call("set_folder_level", { folder: d.folder, level: own }); toast(t.folderDone(own, d.folder)); await refresh(); }),
        d.origin === "FolderRule" && link(t.folderOff, async () => { await call("set_folder_level", { folder: d.ruleFolder, level: null }); await refresh(); }))),
    h("div.part", null,
      h("div.title", null, h("h2", null, t.what), link(state.editing ? t.done : t.change, () => { state.editing = !state.editing; draw(); })),
      state.editing ? kindEditor(d) : h("div.chips", null, [...d.types.map((x) => names.types.get(x)), ...d.topics.map((x) => names.topics.get(x))].filter(Boolean).map((x) => h("span.chip", null, x)), !d.types.length && !d.topics.length && h("small", null, "–")),
      d.exercises.length > 0 && h("small", null, `${t.exercises}: ${d.exercises.map((x) => names.exercises.get(x)?.toLowerCase()).join(", ")}`),
      d.examPart && h("small", null, `${t.exam}: ${d.examPart}`)),
    related.length > 0 && h("div.part", null, h("h2", null, t.related), related),
    d.similar.length > 0 && h("div.part", null, h("h2", null, t.similar), d.similar.map((r) => mini(r, describe(r)))),
    h("div.part", null, h("h2", null, t.notes),
      h("input", { type: "text", value: d.tags.join(", "), placeholder: t.tags, "aria-label": t.tags, onchange: (e) => saveNotes({ tags: e.target.value.split(",").map((x) => x.trim()).filter(Boolean) }) }),
      h("textarea", { value: d.note, placeholder: t.note, "aria-label": t.note, onchange: (e) => saveNotes({ note: e.target.value }) })),
    d.excerpt && h("div.part", null, h("h2", null, t.preview), h("div.paper", null, d.excerpt.slice(0, 700) + (d.excerpt.length > 700 ? "…" : ""))),
    h("div.part", null,
      h("div.title", null, h("h2", null, t.file), h("button.btn.quiet.small.with-icon", { type: "button", onclick: () => call("reveal", { id: d.id }) }, icon("folder"), t.reveal)),
      h("dl.details", null, facts.flatMap(([k, v]) => [h("dt", null, k), h("dd", null, v)])),
      d.profile && h("details.more-part", null, h("summary", null, t.byLevel), h("div.profile", null, d.profile.map((share, i) => [
        h("span", null, LEVELS[i] ?? t.unlisted), h("div.track", null, h("i", { style: `width:${share * 100}%;background:${levelColor[LEVELS[i]] ?? "var(--dim)"}` })), h("small", null, `${Math.round(share * 100)} %`)])))));
  panel.scrollTop = at;
}

/* ---------- footer: the materials for the lesson ---------- */

function drawFoot() {
  const foot = $("foot");
  const show = home.root && state.page === "search" && (home.basket.length > 0 || state.naming);
  foot.hidden = !show;
  if (!show) return;
  const ids = home.basket.map((r) => r.id);
  if (state.naming) {
    const name = h("input", { type: "text", placeholder: t.lessonName, "aria-label": t.lessonName, maxLength: 80 });
    const save = async (e) => {
      e.preventDefault();
      const text = name.value.trim();
      if (!text) return name.focus();
      state.naming = false;
      await call("save_lesson", { name: text });
      toast(t.lessonSaved(text));
      await refresh();
    };
    fill(foot, h("form", { onsubmit: save }, name, h("button.btn.primary", { type: "submit" }, t.save), btn(t.cancel, () => { state.naming = false; draw(); }, ".quiet")));
    return name.focus();
  }
  fill(foot, 
    h("div.basket", null, icon("bag"), h("b", null, t.basket(ids.length)), h("span", { title: home.basket.map((r) => r.name).join(", ") }, home.basket.map((r) => r.name).join(", "))),
    h("div.actions", null,
      btn(t.clear, async () => { await call("set_basket", { ids: [] }); await refresh(); }, ".quiet"),
      btn(t.openAll, async () => { for (const id of ids) await call("open", { id }); }),
      btn(t.copyTo, () => copyFiles(ids)),
      btn(t.saveLesson, () => { state.naming = true; draw(); }, ".primary")));
}

/* ---------- check the doubtful levels ---------- */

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
  if (!d) return h("div.center", null, h("h1", null, t.reviewDone), h("p", null, t.reviewDoneText), btn(t.search, () => go("search"), ".primary.big"));
  const guess = d.level?.[0];
  const label = !state.choice ? t.choose : state.choice === guess ? t.agree(format(d.level)) : t.correct(state.choice);
  return h("div.page", null,
    h("header", null, h("h1", null, t.reviewTitle), h("p", null, t.remaining(home.review))),
    h("p.dim", null, t.reviewText),
    h("div.check-page", null,
      h("section.card", { "aria-label": t.preview }, h("div.title.row", null, h("div", { style: "flex:1;min-width:0" }, h("h2", null, d.name), h("small.dim.text", null, d.path)), btn(t.open, () => call("open", { id: d.id }), ".small")),
        h("div.paper", null, d.excerpt || t.noText)),
      h("section.card", null,
        h("h2", null, d.level ? `${t.level} ${format(d.level)}` : t.noLevel), h("small.dim", null, reason(d)),
        scale(state.choice && [state.choice, state.choice === guess ? d.level[1] : null], (l) => { state.choice = l; draw(); }),
        h("small.dim", null, [...d.types.map((x) => names.types.get(x)), ...d.topics.map((x) => names.topics.get(x))].join(", ")),
        d.inFolder > 1 && state.choice && h("label.check", null, h("input", { type: "checkbox", checked: state.wholeFolder, onchange: (e) => (state.wholeFolder = e.target.checked) }), h("span", null, t.folderLevel(state.choice, d.folder, d.inFolder))),
        h("div.row", null, btn(label, confirmReview, ".primary.big", { disabled: !state.choice }), btn(t.skip, skipReview, ".big")),
        h("small.dim", null, t.keys))));
}

/* ---------- lessons ---------- */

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
    return h("section.card", null, h("div.row", null, h("h2", { style: "flex:1" }, lesson.name), h("small.dim", null, new Date(lesson.created).toLocaleDateString(document.documentElement.lang))),
      h("div", null, rows.map((r) => mini(r, describe(r), () => show(r)))),
      h("div.row", null, btn(t.useAgain, async () => { await call("set_basket", { ids: rows.map((r) => r.id) }); await go("search"); await refresh(); }, ".primary"), btn(t.copyTo, () => copyFiles(rows.map((r) => r.id))), btn(t.remove1, remove, ".quiet")));
  }));
  return h("div.page", null, h("header", null, h("h1", null, t.lessons)), cards.length ? h("div.lessons", null, cards) : h("p.dim", null, t.noLessons));
}

/* ---------- settings, keys, first start ---------- */

async function chooseFolder() {
  if (await call("choose_folder")) {
    Object.assign(state, { page: "search", query: "", filters: noFilters(), away: false, picked: null });
    $("query") && ($("query").value = "");
    await refresh();
  }
}

function openSettings() {
  if (document.querySelector("dialog")) return;
  const body = h("div");
  const line = (title, ...content) => h("div.set", null, h("b", null, title), h("div.stack", null, content));
  const check = (text, checked, change) => h("label.check", null, h("input", { type: "checkbox", checked, onchange: (e) => change(e.target.checked) }), h("span", null, text));
  const set = async (patch) => { await call("change_settings", { patch }); await refresh(); paint(); };
  function paint() {
    const s = home.settings;
    const a = home.agreement;
    const others = s.recent.filter((r) => r !== home.root);
    fill(body, 
      h("h2", null, t.settings),
      line(t.folderPart, home.root ? h("span.text", null, home.root) : h("span.dim", null, t.welcome),
        state.away && h("small.warn", null, t.unavailable),
        h("div.row", null, btn(home.root ? t.otherFolder : t.chooseFolder, async () => { body.closest("dialog").close(); await chooseFolder(); }), home.root && btn(t.checkNow, () => { state.asked = true; call("check"); }, "", { disabled: !!state.progress })),
        others.length > 0 && [h("small.dim", null, t.recent), others.map((root) => link(root, async () => { await call("switch_folder", { root }); state.away = false; state.filters = noFilters(); body.closest("dialog").close(); await refresh(); }))],
        check(t.auto, s.auto_check, (v) => set({ autoCheck: v })), check(t.media, s.media, (v) => set({ media: v })),
        home.missing > 0 && [h("small.dim", null, t.missingFiles(home.missing)), btn(t.forget, async () => { await call("forget_missing"); await refresh(); paint(); }, ".small")]),
      home.root && line(t.estimatePart, h("span.dim", null, a.files >= 20 ? `${t.accuracyText(a)} ${t.accuracyShift}` : t.accuracyFew(a.files))),
      line(t.theme, segment(Object.entries(t.themes), s.theme === "grey" ? "dark" : s.theme, (v) => set({ theme: v }), t.theme)),
      line(t.language, segment([["", t.system], ["cs", "Čeština"], ["en", "English"]], s.language, (v) => set({ language: v }), t.language)),
      line(t.version1, h("span.dim", null, home.version)));
  }
  paint();
  dialog(".big", body, (d) => h("div.actions", null, h("button.btn", { autofocus: true, onclick: () => d.close() }, t.close)));
}

function showKeys() {
  if (document.querySelector("dialog")) return;
  dialog("", h("h2", null, t.help), h("dl.details", null, t.keyList.flatMap(([k, what]) => [h("dt", null, h("kbd", null, k)), h("dd", null, what)])),
    (d) => h("div.actions", null, h("button.btn", { autofocus: true, onclick: () => d.close() }, t.close)));
}

const welcome = () => h("div.center", null, h("h1", null, t.welcome), h("p", null, t.welcomeText), btn(t.chooseFolder, chooseFolder, ".primary.big"));

/* ---------- the width of the panel ---------- */

function setPanelWidth(w) {
  const width = Math.round(Math.max(PANEL.min, Math.min(w, innerWidth - 264 - 380)));
  document.body.style.setProperty("--panel-w", `${width}px`);
  try { localStorage.setItem("panel", String(width)); } catch { /* only a convenience */ }
}
function startSplit() {
  const split = $("split");
  split.title = t.panelWidth;
  split.addEventListener("pointerdown", (e) => {
    e.preventDefault();
    split.setPointerCapture(e.pointerId);
    document.body.classList.add("splitting");
    const move = (m) => setPanelWidth(innerWidth - m.clientX);
    const stop = () => { document.body.classList.remove("splitting"); split.removeEventListener("pointermove", move); };
    split.addEventListener("pointermove", move);
    split.addEventListener("pointerup", stop, { once: true });
  });
  split.addEventListener("dblclick", () => setPanelWidth(PANEL.normal));
  split.addEventListener("keydown", (e) => {
    const now = $("panel").getBoundingClientRect().width;
    if (e.key === "ArrowLeft") setPanelWidth(now + 24);
    if (e.key === "ArrowRight") setPanelWidth(now - 24);
  });
  const saved = Number(localStorage.getItem("panel"));
  if (saved) setPanelWidth(saved);
}

/* ---------- drawing and events ---------- */

/** Draws again; the keyboard stays on the control it was on. */
async function draw() {
  const key = document.activeElement?.dataset.key;
  await drawAll();
  if (key) document.querySelector(`[data-key="${CSS.escape(key)}"]`)?.focus();
}

async function drawAll() {
  drawSide();
  const bare = !home.root;
  document.body.classList.toggle("bare", bare);
  $("panel").hidden = $("split").hidden = bare;
  const cover = $("cover");
  if (bare) {
    cover.hidden = true;
    $("foot").hidden = true;
    fill($("main"), welcome());
    return;
  }
  if ($("main").firstChild?.classList.contains("center")) fill($("main"));
  drawMain();
  drawPanel();
  drawFoot();
  if (state.page === "search" || state.page === "settings") {
    cover.hidden = true;
    return;
  }
  const at = cover.dataset.shown === state.page ? cover.querySelector(".page")?.scrollTop : 0;
  fill(cover, state.page === "review" ? reviewPage() : await lessonsPage());
  cover.hidden = false;
  cover.dataset.shown = state.page;
  if (state.page !== "review" && at) cover.querySelector(".page").scrollTop = at;
}

const typing = (e) => e.target.matches("input:not([type=checkbox], [type=radio]), textarea, select");
document.addEventListener("keydown", (e) => {
  if (document.querySelector("dialog")) return;
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "f") {
    e.preventDefault();
    return go("search").then(() => $("query")?.select());
  }
  if (e.key === "F1") {
    e.preventDefault();
    return showKeys();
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
  if (state.page === "search" && !typing(e) && e.key === "Enter" && state.picked && !e.target.matches("button, input")) return call("open", { id: state.picked });
  if (state.page === "search" && !typing(e) && e.key === "+" && state.picked) return toggleBasket(state.picked);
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
  refreshTimer ??= setTimeout(() => {
    refreshTimer = undefined;
    const field = document.activeElement;
    if (!state.naming && (!field || !typing({ target: field }) || field.id === "query")) refresh();
  }, 400);
});
listen("progress", async ({ payload: p }) => {
  state.progress = p.state === "listing" ? t.listing : p.state === "reading" ? t.reading(p.done, p.total) : null;
  state.percent = p.state === "reading" && p.total ? Math.round((100 * p.done) / p.total) : null;
  if (p.state === "unavailable") state.away = true;
  if (p.state === "done") {
    state.away = false;
    const changes = t.changes(p.summary);
    if (changes) toast(t.updated(changes));
    else if (state.asked) toast(t.upToDate);
    state.asked = false;
    home = await call("overview");
  }
  if (p.state === "reading" && $("progress")) {
    drawSide();
    $("progress").className = "progress";
    $("progress").firstChild.style.width = `${state.percent ?? 0}%`;
    return;
  }
  if (!state.naming) draw();
});
listen("problem", ({ payload }) => toast(t.failed(payload)));

matchMedia("(prefers-color-scheme: dark)").addEventListener("change", () => { useLanguage(); draw(); });
addEventListener("resize", () => { const w = Number(localStorage.getItem("panel")); if (w) setPanelWidth(w); });

allNames = await invoke("names");
startSplit();
await refresh();
