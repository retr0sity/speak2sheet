// Builds the website into dist/: npm ci, then npm run build. Needs the .NET 10 SDK.
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";

process.chdir(import.meta.dirname);
const assets = "../Speak2Sheet/Assets/";
const published = "bin/published";
for (const folder of ["dist", published]) fs.rmSync(folder, { recursive: true, force: true });

execFileSync("dotnet", ["publish", "-c", "Release", "-o", published, "-nologo", "-v", "quiet"], { stdio: "inherit" });
fs.cpSync("wwwroot", "dist", { recursive: true });
fs.cpSync(published + "/wwwroot/_framework", "dist/_framework", { recursive: true });

// What the app already has: icons, fonts and texts
const copy = (from, to) => {
  fs.mkdirSync(path.dirname("dist/" + to), { recursive: true });
  fs.copyFileSync(from, "dist/" + to);
};
for (const icon of fs.readdirSync(assets + "UI/Sprites").filter((file) => /^icon-.*\.png$/.test(file))) copy(assets + "UI/Sprites/" + icon, "images/" + icon);
for (const size of [32, 128]) copy(assets + "Logo/" + size + ".png", `images/logo-${size}.png`);
for (const font of ["Inter-Regular.ttf", "Inter-SemiBold.ttf"]) copy(assets + "UI/Fonts/" + font, "fonts/" + font);
for (const licence of ["Inter-LICENSE.txt", "cohere-transcribe-LICENSE.txt"]) copy(assets + "StreamingAssets/licenses/" + licence, "licenses/" + licence);

copy(assets + "Packages/NPOI.2.7.3/LICENSE", "licenses/NPOI-LICENSE.txt");

const texts = { ...unityTexts("SpeechToTextUI"), ...unityTexts("UIStrings/UIStrings"), ...JSON.parse(fs.readFileSync("texts.json", "utf8")) };
const notes = (language) => fs.readFileSync(`${assets}Locales/WhatsNew_${language}.txt`, "utf8");
texts.notes = { en: notes("en"), el: notes("el") };
texts.version = fs.readFileSync("../Speak2Sheet/ProjectSettings/ProjectSettings.asset", "utf8").match(/bundleVersion: (\S+)/)[1];
fs.writeFileSync("dist/texts.json", JSON.stringify(texts));

for (const file of ["ort.webgpu.min.mjs", "ort-wasm-simd-threaded.asyncify.mjs", "ort-wasm-simd-threaded.asyncify.wasm"])
  copy("node_modules/onnxruntime-web/dist/" + file, "ort/" + file);

fs.writeFileSync("dist/.nojekyll", ""); // GitHub Pages would leave out _framework otherwise

const code = ["app.js", "tour.js"].map((file) => fs.readFileSync("wwwroot/" + file, "utf8")).join("\n");
const missing = [...fs.readFileSync("wwwroot/index.html", "utf8").matchAll(/data-(?:text|label)="(\w+)"/g), ...code.matchAll(/(?:say|fail|text)\("(\w+)"(?! \+)/g)]
  .map((match) => match[1]).filter((key) => !texts[key]?.en || !texts[key]?.el);
if (missing.length) throw new Error("Texts that do not exist: " + [...new Set(missing)].join(", "));

const size = fs.readdirSync("dist", { recursive: true, withFileTypes: true }).filter((entry) => entry.isFile())
  .reduce((sum, entry) => sum + fs.statSync(path.join(entry.parentPath, entry.name)).size, 0);
console.log(`dist: ${Math.round(size / 1e6)} MB, ${Object.keys(texts).length} texts`);

/** The texts of a Unity string table: { key: { en, el } } */
function unityTexts(table) {
  const read = (suffix) => fs.readFileSync(`${assets}Locales/${table}${suffix}.asset`, "utf8").replace(/\r/g, "");
  const keys = new Map([...read(" Shared Data").matchAll(/m_Id: (\d+)\n\s+m_Key: (.*)/g)].map((match) => [match[1], match[2].trim()]));
  const found = {};
  for (const language of ["en", "el"])
    for (const [, id, value] of read("_" + language).matchAll(/m_Id: (\d+)\n\s+m_Localized: (.*(?:\n {6,}.*)*)/g))
      if (keys.has(id)) (found[keys.get(id)] ??= {})[language] = fromYaml(value);
  return found;
}

function fromYaml(value) {
  const line = value.replace(/\s*\n\s+/g, " ").trim();
  if (line.startsWith('"')) return JSON.parse(line.replace(/\\x([0-9A-F]{2})/gi, "\\u00$1").replace(/\\ /g, " "));
  return line.startsWith("'") ? line.slice(1, -1).replaceAll("''", "'") : line;
}
