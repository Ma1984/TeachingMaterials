// Drives the real application window (Linux, through tauri-driver) and checks what a teacher does most:
// filters narrow the list, the search understands words, materials go into the basket.
// Usage: xvfb-run node e2e/run.mjs <path to the program>
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawn } from "node:child_process";

const [app] = process.argv.slice(2);
const dir = fs.mkdtempSync(path.join(os.tmpdir(), "tm-e2e-"));
const shots = path.resolve("e2e/screenshots");
fs.rmSync(shots, { recursive: true, force: true });
fs.mkdirSync(shots, { recursive: true });

// A small library, named the way teachers name their files.
const library = path.join(dir, "Materials");
const files = {
  "English/A1/Animals vocabulary.txt": "Animals. Match the words with the pictures. dog cat bird fish horse cow. I have a dog. My cat is black.",
  "English/A1/Family game.txt": "Family board game. Roll the dice. mother father sister brother. This is my family.",
  "English/A2/Grammar/Past simple test.txt": "Past simple test\nName: ______\n1. I ______ (visit) my grandma yesterday.\n2. We ______ (go) to the cinema last weekend.\n3. She ______ (not watch) TV last night.\n4. They ______ (buy) a new car two years ago.\nTotal: __/10",
  "English/A2/Grammar/Past simple test - key.txt": "Key 1 visited 2 went 3 didn't watch 4 bought",
  "English/A2/Food reading.txt": "Food. Read the text. Tom likes pizza and pasta. For breakfast he eats bread and butter. He drinks orange juice.",
  "English/B1/Travel speaking.txt": "Speaking: holidays and travel. Discuss with your partner. Where did you go on holiday last year? Do you prefer travelling by plane or by train?",
  "English/B1/Present perfect worksheet.txt": "Present perfect worksheet\n1. I ______ (already / finish) my homework.\n2. She ______ (never / be) to London.\n3. Have you ever ______ (eat) sushi?",
  "English/B2/Environment essay.txt": "Write an essay about climate change and the environment. Pollution, renewable energy and recycling are among the most pressing issues.",
  "English/C1/Advanced reading.txt": "The unprecedented proliferation of misinformation has profoundly undermined public confidence in institutions.",
  "Other/Christmas quiz.txt": "Christmas quiz. Santa Claus, presents, Christmas tree, snow. Answer the questions.",
};
for (const [name, text] of Object.entries(files)) {
  fs.mkdirSync(path.dirname(path.join(library, name)), { recursive: true });
  fs.writeFileSync(path.join(library, name), text);
}
const config = path.join(dir, "config", "TeachingMaterials");
fs.mkdirSync(config, { recursive: true });
fs.writeFileSync(path.join(config, "app.json"), JSON.stringify({ root: library, recent: [library], language: "en" }));
// The catalog of the C# version 0.2, which had no ids: the materials taken over must still be told apart.
{
  const { createHash } = await import("node:crypto");
  const { gzipSync } = await import("node:zlib");
  const hash = createHash("sha256").update(library).digest("hex").slice(0, 16);
  const entries = Object.keys(files).map((name) => ({ RelativePath: name, Kind: "Text", Size: 1, LastWriteUtc: "2026-01-01T00:00:00Z", Status: "Ok", AddedUtc: "2026-01-01T00:00:00Z" }));
  fs.mkdirSync(path.join(config, "Catalogs"), { recursive: true });
  fs.writeFileSync(path.join(config, "Catalogs", `${hash}.catalog.json.gz`), gzipSync(JSON.stringify({ Format: 1, RootPath: library, Entries: entries })));
}

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const env = { ...process.env, HOME: dir, XDG_CONFIG_HOME: path.join(dir, "config") };
const driver = spawn("tauri-driver", [], { env, stdio: "inherit" });
const call = async (method, url, body) => {
  const r = await fetch("http://127.0.0.1:4444" + url, { method, body: body && JSON.stringify(body), signal: AbortSignal.timeout(60000) });
  const { value } = await r.json();
  if (value?.error) throw Error(JSON.stringify(value).slice(0, 500));
  return value;
};
let id;
for (let i = 0; !id; i++) {
  await sleep(1000);
  try {
    id = (await call("POST", "/session", { capabilities: { alwaysMatch: { "tauri:options": { application: path.resolve(app) } } } })).sessionId;
  } catch (e) {
    if (i > 10) throw e;
  }
}
await call("POST", `/session/${id}/window/rect`, { width: 1400, height: 860 }).catch(() => {});
const run = (script) => call("POST", `/session/${id}/execute/async`, { script: `const done = arguments[arguments.length - 1]; (async () => { ${script} })().then(done, (e) => done("ERROR " + e))`, args: [] });
const shot = async (name) => fs.writeFileSync(path.join(shots, `${name}.png`), Buffer.from(await call("GET", `/session/${id}/screenshot`), "base64"));
const settle = "await new Promise((r) => setTimeout(r, 1200));";
const names = async () => (await run(`return [...document.querySelectorAll("#list .mat .name")].map((e) => e.textContent)`)) ?? [];
const click = async (selector) => {
  const r = await run(`const e = document.querySelector(${JSON.stringify(selector)}); if (!e) return "missing"; e.click(); ${settle} return "ok";`);
  if (r !== "ok") throw Error(`${selector}: ${r}`);
};
const type = (text) => run(`const q = document.getElementById("query"); q.value = ${JSON.stringify(text)}; q.dispatchEvent(new Event("input")); ${settle} return 1;`);
let failures = 0;
const expect = (what, ok, detail) => {
  console.log(`${ok ? "ok  " : "FAIL"} ${what}${ok ? "" : `: ${JSON.stringify(detail)}`}`);
  if (!ok) failures++;
};
const same = (a, b) => JSON.stringify([...a].sort()) === JSON.stringify([...b].sort());

try {
  // The first check of the folder reads every file.
  for (let i = 0; i < 30 && (await names()).length < 10; i++) await sleep(1000);
  const all = await names();
  expect("all materials are listed", all.length === 10, all);
  expect("each row is a different material", new Set(all).size === 10, all);
  await shot("1-library");
  // The first time, the bubble help walks through the window by itself.
  for (let i = 0; i < 10 && !(await run(`return !!document.getElementById("tour")`)); i++) await sleep(500);
  expect("the bubble help starts the first time", await run(`return !!document.querySelector("#tour .tour-bubble p")?.textContent`));
  await run(`document.querySelector("#tour .primary").click(); return 1`);
  await shot("0-help");
  expect("it goes step by step", (await run(`return document.querySelector("#tour .tour-top small").textContent`)).startsWith("2 "));
  await click("#tour .tour-top .icon");
  expect("it can be closed", !(await run(`return !!document.getElementById("tour")`)));

  await click('[data-key="level:B1"]');
  expect("level B1 narrows the list", same(await names(), ["Present perfect worksheet", "Travel speaking"]), await names());
  expect("the chosen level is shown above the list", (await run(`return document.querySelector("#chips .chip.on")?.textContent`)) === "LevelB1");
  await shot("2-level");
  await click('[data-key="level:A2"]');
  expect("two levels are alternatives", (await names()).length === 5, await names());
  await click("#chips .chip.on");
  expect("the chip takes its filter away", (await names()).length === 3, await names());
  await click('[data-key="types:Test"]');
  expect("a kind narrows it further", same(await names(), ["Past simple test", "Past simple test - key"]), await names());
  await click('[data-key="clear"]');
  expect("clear filters shows everything again", (await names()).length === 10, await names());

  await type("past simple");
  expect("the search understands a grammar topic", same(await names(), ["Past simple test", "Past simple test - key"]), await names());
  await click("#list .mat .add");
  await click("#list .mat:nth-child(2) .add");
  expect("materials go into the basket", /2/.test(await run(`return document.querySelector("#foot .basket b")?.textContent`)));
  await click("#foot .basket");
  expect("the basket lists them", (await run(`return document.querySelectorAll("#foot .cart-item").length`)) === 2);
  await shot("3-basket");
  await click("#foot .cart-item .icon");
  expect("one can be taken out", (await run(`return document.querySelectorAll("#foot .cart-item").length`)) === 1);
  expect("the panel shows no text preview", !(await run(`return document.getElementById("panel").textContent.includes("Start of the text")`)));
  await type("");

  await click("nav button:nth-child(2)");
  expect("the check page lists the quiz without a level", (await run(`return [...document.querySelectorAll("#cover .check-row .name")].map((e) => e.textContent).join()`)) === "Christmas quiz");
  await shot("4-check");
  await click('#cover .check-row .levels-row button.A2');
  expect("one click saves the level", (await run(`return document.querySelector("#cover .check-row.done .ok")?.textContent`)) === "Saved");
  expect("nothing is left to check", (await run(`return document.querySelector("nav button:nth-child(2) .count")`)) === null);
  await click("nav button:nth-child(1)");

  await click(".brand .icon:last-child");
  await run(`document.querySelectorAll("dialog .seg")[0].querySelectorAll("button")[2].click(); ${settle} document.querySelector("dialog").close(); ${settle} return 1;`);
  await click('[data-key="level:A2"]');
  await shot("5-dark");
} finally {
  await call("DELETE", `/session/${id}`).catch(() => {});
  driver.kill();
}
console.log(failures ? `${failures} failed` : "all passed");
process.exit(failures ? 1 : 0);
