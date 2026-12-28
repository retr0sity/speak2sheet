// Shows the test results on the pull request's page: node ci/summary.js results.trx
const fs = require('fs');
const xml = fs.readFileSync(process.argv[2], 'utf8');
const plain = s => s.replace(/&#x([0-9A-F]+);/gi, (_, h) => String.fromCodePoint(parseInt(h, 16))).replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&quot;/g, '"').replace(/&apos;/g, "'").replace(/&amp;/g, '&');
const count = name => Number((xml.match(new RegExp(`<Counters[^>]* ${name}="(\\d+)"`)) || [])[1] || 0);
const failed = [...xml.matchAll(/<UnitTestResult [^>]*testName="([^"]*)"[^>]*outcome="Failed"[^>]*>([\s\S]*?)<\/UnitTestResult>/g)]
  .map(m => ({ name: plain(m[1]), message: plain((m[2].match(/<Message>([\s\S]*?)<\/Message>/) || [, ''])[1]).trim() }));

let text = `### ${failed.length ? '❌' : '✅'} ${process.env.RUNNER_OS || ''}: ${count('passed')} of ${count('total')} tests passed\n\n`;
for (const { name, message } of failed) {
  text += `**${name}**\n\n\`\`\`\n${message}\n\`\`\`\n\n`;
  console.log(`::error title=${name.replace(/[\r\n:,]/g, ' ')}::${message.replace(/%/g, '%25').replace(/\r?\n/g, '%0A')}`);
}
if (process.env.GITHUB_STEP_SUMMARY) fs.appendFileSync(process.env.GITHUB_STEP_SUMMARY, text);
else console.log(text);
