const fs = require('node:fs');
const crypto = require('node:crypto');
const path = require('node:path');

const input = process.argv[2];
const output = process.argv[3];
if (!input || !output) {
  throw new Error('Usage: node tools/analyze-atk-official.cjs <bundle.js> <output-directory>');
}
const source = fs.readFileSync(input, 'utf8');
const expectedHash = 'B52C43DA2A40FB022C3EA39C3B0B71104538CA64668D779D09410213CADC902E';
const hash = crypto.createHash('sha256').update(fs.readFileSync(input)).digest('hex').toUpperCase();
if (hash !== expectedHash) {
  throw new Error('Unknown official bundle; verify its structure before extending the analysis.');
}

// Parse only single-quoted string literals. No downloaded JavaScript is executed.
const tableStart = source.indexOf("const _0x386df4=[") + "const _0x386df4=[".length;
const tableEnd = source.indexOf('];', tableStart);
const literal = /'((?:\\.|[^'\\])*)'/y;
const table = [];
let cursor = tableStart;
while (cursor < tableEnd) {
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
const value = index => table[index - 0x116];
let rotations = 0;
while (rotations < table.length) {
  const n = index => parseInt(value(index), 10);
  const check = -n(0xaab) - n(0x18f9) / 2 * (-n(0x10a6) / 3)
    + n(0x761) / 4 * (-n(0xf00) / 5)
    + n(0x1194) / 6 * (-n(0x15e7) / 7)
    - n(0x1416) / 8 * (n(0x50b) / 9)
    - n(0xc59) / 10 * (n(0x1ee0) / 11) + n(0xc9d) / 12;
  if (check === 0x89df6) break;
  table.push(table.shift());
  rotations++;
}
if (rotations === table.length || value(0x183a) !== 'getUint8') {
  throw new Error('String-table rotation did not match the fixed official sample.');
}

const aliases = new Set(['a54_0xec8b17', 'a54_0x2f70']);
for (let pass = 0; pass < 10; pass++) {
  let added = 0;
  for (const match of source.matchAll(/(_0x[0-9a-f]+)=(a54_0xec8b17|a54_0x2f70|_0x[0-9a-f]+)\b/g)) {
    if (aliases.has(match[2]) && !aliases.has(match[1])) {
      aliases.add(match[1]);
      added++;
    }
  }
  if (!added) break;
}
function readable(text) {
  return text.replace(/\b(a54_0xec8b17|a54_0x2f70|_0x[0-9a-f]+)\((0x[0-9a-f]+)\)/g,
    (original, alias, index) => aliases.has(alias) ? JSON.stringify(value(Number(index))) : original);
}
const spans = [
  ['routes', 3149000, 3151000],
  ['webhid-device', source.indexOf('class WebHidGeneral'), source.indexOf('var Ng=')],
  ['connection-manager', source.indexOf('Ns=async function'), source.indexOf('function DM(')],
  ['connection-reports', source.indexOf('class DownLoadData'), source.indexOf('class MouseCIDMID')],
  ['compx-transport', source.indexOf('let Kp=class HidDevice'), source.indexOf('class Compx extends Kp')],
  ['report-envelope', source.indexOf('let zg='), source.indexOf('var Jg,')],
  ['enums-addresses', source.indexOf('var Jg,'), source.indexOf('class DownLoadData')],
  ['report-and-settings', 1155000, 1183100],
  ['button-actions-and-macros', 1183100, 1200000],
  ['compx-settings-controller', source.indexOf("async['getMouseButton']"), source.indexOf('const Lp=')]
];
const anchors = {};
for (const name of [
  'MouseReportRateDpi', 'MouseDpiConfig', 'MouseBeforePerformanceSetting',
  'MouseAfterPerformanceSetting', 'MouseButton', 'MouseMacroAction', 'ButtonAction'
]) {
  anchors[name] = source.indexOf(`class ${name}`);
}
const references = [];
const connectionNames = new Set([
  'onboardCount', 'customIndex', 'setCurrentConfigFile', 'setFarDistanceMode', 'getFarDistanceMode',
  'mouseAngleSetting', 'angleSetting', 'dpiRGBLightingEffects',
  'requestDevice', 'getDevices', 'open', 'collections', 'inputReports', 'outputReports',
  'getWirelessMouseOnline', 'getMouseCIDMID', 'downLoadData', 'downLoadDriverStatus',
  'getMouseReportRateDpi', 'getMouseBeforePerformanceSetting', 'getMouseAfterPerformanceSetting',
  'getMouseButton', 'getShortcutAction', 'getMouseMacroList', 'setMouseButtonOne',
  'setShortcutAction', 'setMouseMacroList'
]);
const connectionReferences = [];
for (const match of source.matchAll(/\b(a54_0xec8b17|a54_0x2f70|_0x[0-9a-f]+)\((0x[0-9a-f]+)\)/g)) {
  if (aliases.has(match[1]) &&
      ['r1-se', 'r1-se+', '2,29', '2,30', '2,31', '2,32'].includes(value(Number(match[2])))) {
    references.push({ offset: match.index, value: value(Number(match[2])) });
  }
  if (match.index >= 956000 && aliases.has(match[1]) &&
      connectionNames.has(value(Number(match[2])))) {
    connectionReferences.push({ offset: match.index, value: value(Number(match[2])) });
  }
}
for (const match of source.matchAll(/(['"])([A-Za-z][A-Za-z0-9]+)\1/g)) {
  if (match.index >= 956000 && connectionNames.has(match[2])) {
    connectionReferences.push({ offset: match.index, value: match[2] });
  }
}
connectionReferences.sort((left, right) => left.offset - right.offset);
fs.mkdirSync(output, { recursive: true });
for (const [name, start, end] of spans) {
  if (start < 0 || end <= start) throw new Error(`Missing official anchor ${name}.`);
  fs.writeFileSync(path.join(output, `${name}.txt`),
    `SHA256 ${hash}\nSource UTF-16 offsets [${start}, ${end})\n` + readable(source.slice(start, end)));
}
for (const { offset, value: model } of references) {
  fs.writeFileSync(path.join(output, `model-${offset}.txt`),
    `Model ${model}; source UTF-16 offset ${offset}\n` +
    readable(source.slice(Math.max(0, offset - 400), offset + 900)));
}
for (const { offset, value: name } of connectionReferences) {
  fs.writeFileSync(path.join(output, `connection-${name}-${offset}.txt`),
    `SHA256 ${hash}\nReference ${name}; source UTF-16 offset ${offset}\n` +
    readable(source.slice(Math.max(0, offset - 1400), offset + 2200)));
}
fs.writeFileSync(path.join(output, 'manifest.json'), JSON.stringify({
  source: path.basename(input), sha256: hash, stringCount: table.length, rotations,
  offsetUnit: 'JavaScript UTF-16 code units, zero based', spans, anchors, modelReferences: references,
  connectionReferences,
  method: 'Literal table parsing and bounded numeric rotation; no downloaded JavaScript executed.'
}, null, 2));
fs.writeFileSync(path.join(output, 'asset-names.json'), JSON.stringify(
  table.filter(item => /(?:^|\/)[^/]+\.js$/.test(item)), null, 2));
console.log(JSON.stringify({ sha256: hash, stringCount: table.length, rotations, spans: spans.length }));
