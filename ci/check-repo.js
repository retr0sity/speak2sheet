// Finds mistakes that no unit test sees. Run from anywhere: node ci/check-repo.js
const fs = require('fs'), path = require('path'), { execFileSync } = require('child_process');
process.chdir(path.join(__dirname, '..'));

const files = execFileSync('git', ['ls-files', '-z', '--cached', '--others', '--exclude-standard'], { encoding: 'utf8', maxBuffer: 1e8 })
  .split('\0').filter(f => f && fs.existsSync(f));
const known = new Set(files);
const problems = [];
const report = (file, text) => problems.push({ file, text });
const read = file => fs.readFileSync(file, 'utf8').replace(/\r\n/g, '\n');

// Student data must never get into a public repository. Invented examples can be allowed here one by one.
const examples = new Set(['Speak2Sheet/Assets/Excel Tests/grades.xlsx']);
for (const file of files)
  if (!examples.has(file) && /\.(xls[xmb]?|f?ods|csv|tsv|wav|mp3|m4a|ogg)$/i.test(file)) report(file, 'gradebooks and recordings do not belong in the repository');

for (const file of files)
  if (fs.statSync(file).size > 50 * 1024 * 1024) report(file, 'larger than 50 MB');

for (const file of files.filter(f => /\.(cs|js|md|yml|unity|asset|prefab|json|meta)$/.test(f)))
  if (/^(<<<<<<< |>>>>>>> )/m.test(read(file))) report(file, 'contains an unresolved merge conflict');

// Without its .meta file an asset gets a new ID on every computer, and references to it break.
const assets = 'Speak2Sheet/Assets/';
const hidden = file => file.slice(assets.length).split('/').some(part => part.startsWith('.') || part.endsWith('~'));
const inAssets = files.filter(f => f.startsWith(assets) && !hidden(f));
const folders = new Set();
for (const file of inAssets)
  for (let dir = path.posix.dirname(file); dir.length >= assets.length; dir = path.posix.dirname(dir)) folders.add(dir);
for (const item of [...inAssets.filter(f => !f.endsWith('.meta')), ...folders])
  if (!known.has(item + '.meta')) report(item, 'has no .meta file');

const ids = new Map();
for (const meta of files.filter(f => f.startsWith(assets) && f.endsWith('.meta'))) {
  const guid = (read(meta).match(/^guid: (\w+)/m) || [])[1];
  if (ids.has(guid)) report(meta, 'has the same guid as ' + ids.get(guid));
  ids.set(guid, meta);
}

// Every text must exist in both languages, and every text the code asks for must exist at all.
const keys = new Set();
for (const shared of files.filter(f => f.startsWith(assets + 'Locales/') && f.endsWith(' Shared Data.asset'))) {
  const entries = [...read(shared).matchAll(/- m_Id: (\d+)\n\s+m_Key: (.+)/g)];
  if (entries.length === 0) report(shared, 'no texts found; does this check still understand the format?');
  for (const language of ['en', 'el']) {
    const table = shared.replace(' Shared Data.asset', `_${language}.asset`);
    const texts = new Map([...read(table).matchAll(/- m_Id: (\d+)\n\s+m_Localized: ?(.*)/g)].map(m => [m[1], m[2].trim()]));
    for (const [, id, key] of entries)
      if (!texts.get(id) || /^(""|'')$/.test(texts.get(id))) report(table, `"${key}" is not translated`);
  }
  for (const [, , key] of entries) keys.add(key.trim());
}
for (const file of files.filter(f => f.startsWith(assets + 'script/') && f.endsWith('.cs')))
  for (const [, key] of read(file).matchAll(/(?:Texts\.Get|ShowStatus|ShowError|Failed\?\.Invoke|Noticed\?\.Invoke)\("(\w+)"(?! \+)/g))
    if (!keys.has(key)) report(file, `asks for the text "${key}", which does not exist`);

// The app shows what is new in both languages, and the release on GitHub uses the same text.
const version = (read('Speak2Sheet/ProjectSettings/ProjectSettings.asset').match(/^ +bundleVersion: (.+)/m) || [])[1];
const outline = language => read(`${assets}Locales/WhatsNew_${language}.txt`).split('\n').filter(Boolean)
  .map(line => line.startsWith('# ') ? line : line.startsWith('**') ? '**' : line.startsWith('- ') ? '-' : '?' + line);
const [english, greek] = [outline('en'), outline('el')];
if (!english.includes('# ' + version)) report('Speak2Sheet/ProjectSettings/ProjectSettings.asset', `nothing says what is new in version ${version}`);
if (english.join() !== greek.join()) report(assets + 'Locales/WhatsNew_el.txt', 'does not have the same versions, sections and items as the English one');
for (const line of [...english, ...greek].filter(line => line.startsWith('?'))) report(assets + 'Locales/WhatsNew_en.txt', `has a line that nobody will see: "${line.slice(1)}"`);

for (const { file, text } of problems)
  console.log(process.env.GITHUB_ACTIONS ? `::error file=${file}::${file}: ${text}` : `${file}: ${text}`);
console.log(problems.length ? `${problems.length} problem(s)` : `OK: ${files.length} files, ${keys.size} texts`);
process.exit(problems.length ? 1 : 0);
