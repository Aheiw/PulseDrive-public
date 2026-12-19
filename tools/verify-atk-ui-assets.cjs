const fs = require('node:fs');
const crypto = require('node:crypto');
const path = require('node:path');

const [directory, output] = process.argv.slice(2);
if (!directory || !output) {
  throw new Error('Usage: node tools/verify-atk-ui-assets.cjs <evidence-directory> <output-directory>');
}
const samples = [
  {
    file: 'DynamicConfiguration-CkbDOyGL.js',
    hash: '574068D32822A239534FB8B5072A35FE5B6771FDDA3E74764B1FC88660785258',
    anchors: [
      "'./compx-mouse/ConfigPage.vue':()=>",
      "import('./ConfigPage-Dx0I0yd3.js')"
    ]
  },
  {
    file: 'MacroEditorPopper-Bj0NsWEO.js',
    hash: 'E14909D959B536ADE740D104CE927F6E9993C29A6844A49A03FD7DC3614995F8',
    anchors: [
      "'max':'65535','min':'1','step':'1','type':'number'",
      "'class':'tip'},'ms'"
    ]
  }
];
// Validate every input before creating outputs. Only literal anchors are inspected.
const manifest = samples.map(sample => {
  const bytes = fs.readFileSync(path.join(directory, sample.file));
  const hash = crypto.createHash('sha256').update(bytes).digest('hex').toUpperCase();
  if (hash !== sample.hash) throw new Error(`Unknown official UI asset: ${sample.file}.`);
  const source = bytes.toString('utf8');
  return {
    source: sample.file,
    sha256: hash,
    offsetUnit: 'JavaScript UTF-16 code units, zero based',
    anchors: sample.anchors.map(anchor => {
      const offset = source.indexOf(anchor);
      if (offset < 0) throw new Error(`Missing literal anchor in ${sample.file}: ${anchor}.`);
      return { anchor, offset, excerpt: source.slice(Math.max(0, offset - 120), offset + 400) };
    })
  };
});
fs.mkdirSync(output, { recursive: true });
fs.writeFileSync(path.join(output, 'manifest.json'), JSON.stringify({
  method: 'Pinned literal anchors only; no downloaded JavaScript executed.',
  samples: manifest
}, null, 2));
console.log(JSON.stringify({ verifiedAssets: manifest.length, literalAnchors: 4 }));
