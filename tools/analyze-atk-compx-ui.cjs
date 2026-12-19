const fs = require('node:fs');
const crypto = require('node:crypto');
const path = require('node:path');

const [input, output] = process.argv.slice(2);
if (!input || !output) {
  throw new Error('Usage: node tools/analyze-atk-compx-ui.cjs <ConfigPage-Dx0I0yd3.js> <output-directory>');
}
const bytes = fs.readFileSync(input);
const hash = crypto.createHash('sha256').update(bytes).digest('hex').toUpperCase();
if (hash !== 'F9E641A1B59E947B1CDA17A88E7900392E7BC4782B4D86328CD4F22E0D409776') {
  throw new Error('Unknown Compx UI sample; review before extending the analysis.');
}
const source = bytes.toString('utf8');
const marker = 'const _0x4221dc=[';
const start = source.indexOf(marker) + marker.length;
const end = source.indexOf('];', start);
const literal = /'((?:\\.|[^'\\])*)'/y;
const table = [];
let cursor = start;
while (cursor < end) {
  literal.lastIndex = cursor;
  const match = literal.exec(source);
  if (!match) throw new Error(`Unexpected string-table token at ${cursor}.`);
  table.push(match[1].replace(/\\(?:x([0-9a-fA-F]{2})|u([0-9a-fA-F]{4})|(.))/g,
    (_, hex, unicode, escaped) => hex || unicode
      ? String.fromCharCode(parseInt(hex || unicode, 16))
      : ({ n: '\n', r: '\r', t: '\t', b: '\b', f: '\f', v: '\v', '0': '\0' }[escaped] ?? escaped)));
  cursor = literal.lastIndex;
  if (source[cursor] === ',') cursor++;
}
const value = index => table[index - 0x159];
let rotations = 0;
while (rotations < table.length) {
  const n = index => parseInt(value(index), 10);
  const check = n(0x350) + n(0x1e8) / 2 * (n(0x312) / 3) - n(0x1ad) / 4
    + n(0x37f) / 5 * (-n(0x263) / 6) + n(0x356) / 7
    - n(0x3bb) / 8 * (-n(0x20c) / 9) - n(0x2ca) / 10;
  if (check === 0x587e8) break;
  table.push(table.shift());
  rotations++;
}
if (rotations === table.length || value(0x318) !== 'downLoadData') {
  throw new Error('Compx UI table does not match the pinned sample.');
}
const aliases = new Set(['a20_0x25148d', 'a20_0x5b2c']);
for (let pass = 0; pass < 10; pass++) {
  let added = 0;
  for (const match of source.matchAll(/(_0x[0-9a-f]+)=(a20_0x25148d|a20_0x5b2c|_0x[0-9a-f]+)\b/g)) {
    if (aliases.has(match[2]) && !aliases.has(match[1])) {
      aliases.add(match[1]);
      added++;
    }
  }
  if (!added) break;
}
const callPattern = /\b(a20_0x25148d|a20_0x5b2c|_0x[0-9a-f]+)\((0x[0-9a-f]+)\)/g;
const readable = text => text.replace(callPattern,
  (original, alias, index) => aliases.has(alias) ? JSON.stringify(value(Number(index))) : original);
const spans = [
  ['imports', 15866, 20200],
  ['button-ui', 20000, 51000],
  ['assignment-ui', 51000, 64500],
  ['dpi-ui', 64500, 79000],
  ['performance-ui', 109000, 122000],
  ['extended-performance-ui', 121000, 137000],
  ['startup-and-profile', 150000, 160000],
  ['lifecycle', 160000, source.length]
];
const names = new Set([
  'downLoadData', 'downLoadDriverStatus', 'getWirelessMouseOnline', 'getMouseCIDMID',
  'getMouseButton', 'getShortcutAction', 'setShortcutAction', 'setMouseButtonOne',
  'getMouseMacroList', 'setMouseMacroList', 'delay', 'loopNumber', 'stabilizationTime',
  'motionSync', 'sensorTime', 'closeLedTime', 'linearCorrection', 'rippleControl',
  'setMouseBeforePerformanceSetting', 'setMouseAfterPerformanceSetting'
]);
const references = [];
for (const match of source.matchAll(callPattern)) {
  if (match.index >= end && aliases.has(match[1]) && names.has(value(Number(match[2])))) {
    references.push({ offset: match.index, value: value(Number(match[2])) });
  }
}
for (const match of source.matchAll(/(['"])([A-Za-z][A-Za-z0-9]+)\1/g)) {
  if (match.index >= end && names.has(match[2])) references.push({ offset: match.index, value: match[2] });
}
references.sort((left, right) => left.offset - right.offset);
fs.mkdirSync(output, { recursive: true });
for (const [name, from, to] of spans) {
  fs.writeFileSync(path.join(output, `${name}.txt`),
    `SHA256 ${hash}\nSource UTF-16 offsets [${from}, ${to})\n` + readable(source.slice(from, to)));
}
for (const ref of references) {
  fs.writeFileSync(path.join(output, `${ref.value}-${ref.offset}.txt`),
    `SHA256 ${hash}\nReference ${ref.value}; source UTF-16 offset ${ref.offset}\n` +
    readable(source.slice(Math.max(end, ref.offset - 700), ref.offset + 1200)));
}
fs.writeFileSync(path.join(output, 'manifest.json'), JSON.stringify({
  source: path.basename(input), sha256: hash, stringCount: table.length, rotations,
  offsetUnit: 'JavaScript UTF-16 code units, zero based', spans, references,
  method: 'Literal parsing and bounded numeric rotation; no downloaded JavaScript executed.'
}, null, 2));
console.log(JSON.stringify({ sha256: hash, stringCount: table.length, rotations, spans: spans.length }));
