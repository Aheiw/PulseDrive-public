const fs = require('node:fs');
const crypto = require('node:crypto');
const path = require('node:path');

const [input, output] = process.argv.slice(2);
if (!input || !output) throw new Error('Usage: node tools/verify-atk-auxiliary.cjs <Auxiliary-DIRXzF2Z.js> <output-directory>');
const bytes = fs.readFileSync(input);
const hash = crypto.createHash('sha256').update(bytes).digest('hex').toUpperCase();
if (hash !== 'EB22C5E884C0BD8ED424B4932BC126C42621A71057172DA6D957E015D9317AE2') {
  throw new Error('Unknown Auxiliary sample; review before extending verification.');
}
const source = bytes.toString('utf8');
const start = source.indexOf('x=[') + 3;
const end = source.indexOf('][', start);
const entries = [];
const entryPattern = /\{'hex':(0x[0-9a-f]+),'target':(0x[0-9a-f]+)(,'double':!0x0)?\}/gy;
let cursor = start;
while (cursor < end) {
  entryPattern.lastIndex = cursor;
  const match = entryPattern.exec(source);
  if (!match) throw new Error(`Unexpected DPI table entry at ${cursor}.`);
  entries.push({ code: Number(match[1]), dpi: Number(match[2]), doubled: !!match[3] });
  cursor = entryPattern.lastIndex;
  if (source[cursor] === ',') cursor++;
}
if (entries.length !== 200 || !source.includes("'PAW3395SE':0x4650") ||
    !source.includes("'PAW3395SE':0xc8")) throw new Error('Unexpected DPI bounds or lookup size.');
const codec = fs.readFileSync(path.join(__dirname,
  '../src/PulseDrive.Core/Protocols/Atk/DragonflyR1SeMouseDpiCodec.cs'), 'utf8');
const omitted = codec.match(/MissingDpiCodes\s*=\s*\{([\d,\s]+)\}/);
if (!omitted) throw new Error('Cannot verify the local omitted-code table.');
const missing = new Set(omitted[1].split(',').map(item => Number(item.trim())));
const localCodes = Array.from({ length: 235 }, (_, index) => index + 1).filter(code => !missing.has(code));
for (let index = 0; index < entries.length; index++) {
  const entry = entries[index];
  if (entry.code !== localCodes[index] || entry.dpi !== (index + 1) * 50 ||
      entry.doubled !== (entry.dpi >= 5050 && entry.dpi <= 9000)) {
    throw new Error(`Local DPI table disagrees with official entry ${index}.`);
  }
}
const supported = entries.flatMap(entry => [
  ...(entry.dpi >= 200 ? [entry.dpi] : []),
  ...(entry.doubled ? [entry.dpi * 2] : [])
]).sort((left, right) => left - right);
const spans = [
  ['bounds-and-lookup', source.indexOf('const t='), end + 2],
  ['axis-conversions', source.indexOf('function I('), source.indexOf('function a0_0x6323')],
  ['positions-and-firmware-gates', source.indexOf('const o='), source.indexOf('function P(')]
];
fs.mkdirSync(output, { recursive: true });
for (const [name, from, to] of spans) {
  if (from < 0 || to <= from) throw new Error(`Missing Auxiliary anchor ${name}.`);
  fs.writeFileSync(path.join(output, `${name}.txt`),
    `SHA256 ${hash}\nSource UTF-16 offsets [${from}, ${to})\n` + source.slice(from, to));
}
fs.writeFileSync(path.join(output, 'manifest.json'), JSON.stringify({
  source: path.basename(input), sha256: hash,
  offsetUnit: 'JavaScript UTF-16 code units, zero based', spans,
  minimumDpi: 200, maximumDpi: 18000, entries, supported,
  verifiedLocalLookupEntries: entries.length,
  method: 'Pinned literal numeric records only; no downloaded JavaScript executed.'
}, null, 2));
console.log(JSON.stringify({ sha256: hash, lookupEntries: entries.length, supportedValues: supported.length }));
