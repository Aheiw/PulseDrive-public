#!/usr/bin/env node
'use strict';

// Static file analysis only. Never loads the OEM program or opens a device.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const cp = require('node:child_process');

const knownHash = '91710C954C1B1BCC1B0C15D10E0D4FA2543D68816E8B9901FFB29EDA22935988';
const args = process.argv.slice(2);
if (args.includes('--help')) {
  console.log('node tools/analyze-f87-official.cjs --driver-dir DIR --profile FILE --dumpbin EXE --output-dir DIR');
  console.log('Reads OEM files and writes hashes, PE/INI/profile structure, verified anchors, and dumpbin excerpts.');
  console.log('No OEM execution, device access, profile contents export, or software installation.');
  process.exit(0);
}
const options = {};
for (let i = 0; i < args.length; i += 2) {
  if (!['--driver-dir', '--profile', '--dumpbin', '--output-dir'].includes(args[i]) ||
      !args[i + 1] || options[args[i]]) throw new Error('Invalid or duplicate argument: ' + args[i]);
  options[args[i]] = path.resolve(args[i + 1]);
}
for (const key of ['--driver-dir', '--profile', '--dumpbin', '--output-dir']) {
  if (!options[key]) throw new Error('Missing ' + key + ' (see --help)');
}
const driverDir = fs.realpathSync(options['--driver-dir']);
const profilePath = fs.realpathSync(options['--profile']);
const outputDir = options['--output-dir'];
const dumpbin = fs.realpathSync(options['--dumpbin']);
function inside(parent, child) {
  const relative = path.relative(parent, child);
  return relative === '' || (!relative.startsWith('..' + path.sep) &&
    relative !== '..' && !path.isAbsolute(relative));
}
// Resolve existing parents first, including junctions, before creating outputs.
let ancestor = outputDir;
while (!fs.existsSync(ancestor)) ancestor = path.dirname(ancestor);
const projectedOutput = path.resolve(fs.realpathSync(ancestor), path.relative(ancestor, outputDir));
if (inside(driverDir, projectedOutput) || inside(path.dirname(profilePath), projectedOutput)) {
  throw new Error('Output directory must be outside the installation and profile directory.');
}
fs.mkdirSync(outputDir, { recursive: true });
const resolvedOutput = fs.realpathSync(outputDir);
function hash(data) {
  return crypto.createHash('sha256').update(data).digest('hex').toUpperCase();
}
function metadata(file) {
  const data = fs.readFileSync(file);
  return { name: path.basename(file), bytes: data.length, sha256: hash(data) };
}
function text(file) {
  const data = fs.readFileSync(file);
  return data.subarray(0, 2).equals(Buffer.from([0xff, 0xfe]))
    ? data.subarray(2).toString('utf16le') : data.toString('utf8').replace(/^\uFEFF/, '');
}
function ini(file) {
  const sections = {};
  let section;
  for (const line of text(file).split(/\r?\n/)) {
    const trimmed = line.trim();
    if (/^\[.*\]$/.test(trimmed)) section = sections[trimmed.slice(1, -1)] = {};
    else if (section && trimmed && !trimmed.startsWith(';') && !trimmed.startsWith('//')) {
      const equals = trimmed.indexOf('=');
      if (equals > 0) section[trimmed.slice(0, equals).trim()] = trimmed.slice(equals + 1).trim();
    }
  }
  return sections;
}
function hex(number) { return '0x' + number.toString(16).toUpperCase(); }
function pe(data) {
  if (data.toString('ascii', 0, 2) !== 'MZ') throw new Error('Not a PE file');
  const header = data.readUInt32LE(0x3c);
  if (data.readUInt32LE(header) !== 0x4550) throw new Error('Invalid PE signature');
  const optional = header + 24;
  if (data.readUInt16LE(optional) !== 0x10b) throw new Error('Expected PE32');
  const imageBase = data.readUInt32LE(optional + 28);
  const count = data.readUInt16LE(header + 6);
  const sectionStart = optional + data.readUInt16LE(header + 20);
  const sections = [];
  for (let i = 0; i < count; i++) {
    const start = sectionStart + i * 40;
    sections.push({
      name: data.toString('ascii', start, start + 8).replace(/\0.*$/, ''),
      rva: data.readUInt32LE(start + 12),
      virtualBytes: data.readUInt32LE(start + 8),
      rawBytes: data.readUInt32LE(start + 16),
      rawOffset: data.readUInt32LE(start + 20)
    });
  }
  function offset(va) {
    const rva = va - imageBase;
    const section = sections.find(s => rva >= s.rva && rva < s.rva + s.rawBytes);
    if (!section) throw new Error('Unmapped file address ' + hex(va));
    return section.rawOffset + rva - section.rva;
  }
  const imports = [];
  const importRva = data.readUInt32LE(optional + 104);
  if (importRva) {
    for (let at = offset(imageBase + importRva); data.readUInt32LE(at + 12); at += 20) {
      const nameAt = offset(imageBase + data.readUInt32LE(at + 12));
      imports.push(data.toString('ascii', nameAt, data.indexOf(0, nameAt)));
    }
  }
  const resource = sections.find(s => s.name === '.rsrc');
  const fixedVersions = [];
  if (resource) {
    const bytes = data.subarray(resource.rawOffset, resource.rawOffset + resource.rawBytes);
    const marker = Buffer.from('bd04effe00000100', 'hex');
    for (let at = bytes.indexOf(marker); at >= 0; at = bytes.indexOf(marker, at + 1)) {
      if (at + 24 > bytes.length) continue;
      const version = start => {
        const ms = bytes.readUInt32LE(start);
        const ls = bytes.readUInt32LE(start + 4);
        return [ms >>> 16, ms & 0xffff, ls >>> 16, ls & 0xffff].join('.');
      };
      fixedVersions.push({ resourceFileOffset: hex(resource.rawOffset + at),
        fileVersion: version(at + 8), productVersion: version(at + 16) });
    }
  }
  return {
    machine: hex(data.readUInt16LE(header + 4)),
    peTimestampUtc: new Date(data.readUInt32LE(header + 8) * 1000).toISOString(),
    imageBase: hex(imageBase), sections, imports, fixedVersions, offset
  };
}

const exePath = path.join(driverDir, 'OemDrv.exe');
const exe = fs.readFileSync(exePath);
const executable = { ...metadata(exePath), ...pe(exe) };
const offset = executable.offset;
delete executable.offset;
const manifest = {
  schemaVersion: 1,
  method: 'Offline file inspection only; no OEM module execution or HID requests.',
  analyzedAtUtc: new Date().toISOString(),
  executable,
  files: [],
  currentAddressMapSupported: executable.sha256 === knownHash
};
const relativeFiles = ['InitSetup.dll', 'uninstall.dll', 'Cfg.ini',
  'Dev/kb/F87PRO/KB.ini', 'Dev/kb/wired/KB.ini'];
for (const relative of relativeFiles) {
  const full = path.join(driverDir, relative);
  const item = { relativePath: relative, ...metadata(full) };
  if (relative.endsWith('.dll')) {
    const dll = fs.readFileSync(full);
    const parsed = pe(dll);
    item.machine = parsed.machine;
    item.peTimestampUtc = parsed.peTimestampUtc;
    item.fixedVersions = parsed.fixedVersions;
    item.importedByOemExe = executable.imports.some(name => name.toLowerCase() === item.name.toLowerCase());
  }
  manifest.files.push(item);
}
const board = ini(path.join(driverDir, 'Dev/kb/F87PRO/KB.ini'));
const config = ini(path.join(driverDir, 'Cfg.ini'));
const opt = board.OPT;
manifest.config = { version: config.OPT.Ver, appDirectory: config.OPT.Appdir };
manifest.board = {
  options: Object.fromEntries(['VID', 'PID', 'VID_Wireless', 'PID_Wireless',
    'Fw', 'Psd', 'CRC', 'MatrixLen', 'KeyNotToSet'].map(k => [k, opt[k]])),
  keyRecords: Object.keys(board.KEY).filter(k => /^K\d+$/.test(k)).length,
  fn1Records: Object.keys(board.FN1).filter(k => /^K\d+$/.test(k)).length,
  slots: Object.fromEntries(Object.entries(board.KEY).filter(([k]) => /^K\d+$/.test(k))
    .map(([k, v]) => [k, Number(v.split(',').at(-1).trim())]))
};
const profile = fs.readFileSync(profilePath);
manifest.profile = { ...metadata(profilePath), recordBytes: 0x33fc,
  selectedIdBytes: 4, recordCount: (profile.length - 4) / 0x33fc,
  singleProfileF87LayoutMatches: false };
if (profile.length === 0x3400) {
  const keys = Object.entries(manifest.board.slots);
  manifest.profile.singleProfileF87LayoutMatches = keys.length === 87 && keys.every(([k, slot]) => {
    const at = 0x3c + (Number(k.slice(1)) - 1) * 16;
    return profile[at + 12] === slot && profile[at + 13] === slot;
  });
  manifest.profile.firstKeyOffset = '0x3C';
  manifest.profile.fn1Stride = '0x900';
  manifest.profile.assignmentBytes = 16;
}

const anchors = [
  [0x40bce1, '6a076a138bcec644242b00e8efb20700', 'receiver status07 query before identity'],
  [0x40bcf9, '0fb644241385c07572', 'zero status waits for a notification; nonzero skips the wait'],
  [0x40bd4d, '385c242175b1807c24260175aa68c8000000', 'notification command0A byte6=1, then 200ms delay'],
  [0x40bd74, '6a14ff153c025d00', '20ms settling before identity'],
  [0x40bda1, '57536a06506a056a138bcec644243000e82ab20700', 'identity05 query requesting six Psd bytes'],
  [0x40c28a, '83be0802000013', 'receiver classifier report selector 13'],
  [0x48b539, '837a14188a9424440200000f95c0fec824fd0409884424248a44241c884424288b442418', 'Fw18 report ID 06; command, sub, packet fields'],
  [0x48b578, '885c242a884c242b', 'little-endian chunk length'],
  [0x48b6a4, '506a036a01', 'matrix setter command 03'],
  [0x48c42c, '6a146a016a006a116a01', 'reset command 11, sub0, length1'],
  [0x48c839, '83f8040f847b03000083f8030f8472030000', 'consumer majors 3 and 4'],
  [0x48cbbd, '8d41df83f8180f87ebfdffffff2485f4cd4800', 'consumer jump table'],
  [0x48d2cc, '83c6388d14ad00000000', 'profile +38 and MatrixLen*4'],
  [0x48d359, '8b4c242c8b542410c7440afc00005aa5', 'matrix trailer 00005AA5'],
  [0x48d37a, '81c60009000083f804', 'four layers, stride900'],
  [0x425d50, '8b45348d0cc08b03c1e10403cfc1e1048bd0c1fa188d4c2938', 'selected layer/key -> profile record'],
  [0x425f44, '8b0b8b44241089088b4b048948048b4b088948088b4b0c89480c8b4d34be01000000d3e6097530', '16-byte record copy and layer dirty mask'],
  [0x48c7b6, 'b801010100', 'left mouse single click includes repeat one'],
  [0x48cad9, '83f809751585c90f84a8fdffff8b4a08e8a266fdff', 'major9 minor0 copy, other minor byte swap'],
  [0x463190, '8bc1c1f8080fb6c00fb6d1c1e2080bc2', 'major9 action byte swap helper'],
  [0x48704d, '885c242dc644242e0188442430e891fcffff', 'wireless command, packet count and checksum'],
  [0x487127, '0fb66c24308b74245483e50f3bee7e048beeeb0a83fd0e7e05bd0e000000', 'copy bounded prefix of declared payload, requested length, and 14'],
  [0x61011c, '70bd4800d0bd4800c0c1480010c24800', 'vtable +68/+6C per-key RGB versus +70/+74 palette'],
  [0x48bd95, '6a066a015251', 'per-key RGB setter command06'],
  [0x48bef4, 'c644242186', 'per-key RGB getter command86'],
  [0x48d807, '240fc0e1040ac18807', 'per-effect brightness high nibble and color/direction low nibble'],
  [0x48d83a, '8a8540330000884303', 'debounce profile+3340 to LED+03'],
  [0x48d87d, '0fb7953e3300008b8496e82d0000884318', 'sleep selection indexes SleepHW table into LED+18']
];
const consumers = [
  [0x21, 'Player', 0x48c8af, 0x83010002],
  [0x22, 'PlayPause', 0x48cbd0, 0xcd000002],
  [0x23, 'Stop', 0x48c8b9, 0xb7000002],
  [0x24, 'Previous', 0x48c8c3, 0xb6000002],
  [0x25, 'Next', 0x48c8cd, 0xb5000002],
  [0x26, 'VolumeUp', 0x48c8d7, 0xe9000002],
  [0x27, 'VolumeDown', 0x48c8e1, 0xea000002],
  [0x28, 'Mute', 0x48c8eb, 0xe2000002],
  [0x29, 'BrightnessUp', 0x48cc20, 0x6f000002],
  [0x2a, 'BrightnessDown', 0x48cc2a, 0x70000002],
  [0x30, 'Mail', 0x48cbda, 0x8a010002],
  [0x31, 'Calculator', 0x48c8f5, 0x92010002],
  [0x32, 'MyComputer', 0x48c8ff, 0x94010002],
  [0x33, 'Search', 0x48cbe4, 0x21020002],
  [0x34, 'BrowserHome', 0x48c909, 0x23020002],
  [0x35, 'BrowserBack', 0x48cbee, 0x24020002],
  [0x36, 'BrowserForward', 0x48cbf8, 0x25020002],
  [0x37, 'BrowserStop', 0x48cc02, 0x26020002],
  [0x38, 'BrowserRefresh', 0x48cc0c, 0x27020002],
  [0x39, 'Favorites', 0x48cc16, 0x2a020002]
];
if (manifest.currentAddressMapSupported) {
  manifest.keyboardVkTable = [];
  for (let index = 0; index <= 0x72; index++) {
    const at = offset(0x607290) + index * 2;
    manifest.keyboardVkTable.push({ hid: exe[at], vk: exe[at + 1] });
  }
  manifest.keyboardVkTableBase64 =
    exe.subarray(offset(0x607290), offset(0x607290) + 230).toString('base64');
  manifest.mouseActions = Array.from({ length: 12 }, (_, index) => {
    const target = exe.readUInt32LE(offset(0x48cc34) + index * 4);
    const code = offset(target);
    return { minor: hex(0x11 + index), target: hex(target),
      matrixBytes: exe[code] === 0xb8
        ? exe.subarray(code + 1, code + 5).toString('hex').toUpperCase() : null };
  });
  manifest.anchors = anchors.map(([va, expectedHex, purpose]) => {
    const actualHex = exe.subarray(offset(va), offset(va) + expectedHex.length / 2).toString('hex');
    if (actualHex !== expectedHex) throw new Error('Anchor mismatch: ' + hex(va));
    return { va: hex(va), fileOffset: hex(offset(va)), purpose, hex: actualHex, verified: true };
  });
  manifest.consumerActions = consumers.map(([minor, name, target, expectedWire]) => {
    const entry = 0x48cdf4 + (minor - 0x21) * 4;
    if (exe.readUInt32LE(offset(entry)) !== target || exe[offset(target) + 1] !== 0xb8 ||
        exe.readUInt32LE(offset(target) + 2) !== expectedWire) {
      throw new Error('Consumer table mismatch: ' + hex(minor));
    }
    return { minor: hex(minor), name, tableEntry: hex(entry), target: hex(target),
      matrixBytes: exe.subarray(offset(target) + 2, offset(target) + 6).toString('hex').toUpperCase() };
  });
  for (let minor = 0x2b; minor <= 0x2f; minor++) {
    if (exe.readUInt32LE(offset(0x48cdf4 + (minor - 0x21) * 4)) !== 0x48c9b4) {
      throw new Error('Unknown consumer hole no longer uses the unsupported branch');
    }
  }
}
// Only dumpbin is executed; the OEM program is never invoked.
const dump = cp.execFileSync(dumpbin, ['/nologo', '/headers', '/imports', '/disasm', exePath],
  { maxBuffer: 128 * 1024 * 1024, windowsHide: true }).toString('utf8');
fs.writeFileSync(path.join(resolvedOutput, 'OemDrv.disasm.txt'), dump);
const ranges = [
  [0x40b826, 0x40b91c, 'protocol factory'],
  [0x40bc60, 0x40bef0, 'receiver identity thread'],
  [0x40c240, 0x40c2ec, 'receiver interface classifier'],
  [0x40c530, 0x40c72d, 'receiver attachment'],
  [0x410887, 0x410905, 'INI identity and Fw loader'],
  [0x415fb0, 0x416105, 'first HID capability report ID'],
  [0x424750, 0x424a23, 'assignment selection record'],
  [0x425cc0, 0x425ffc, 'profile layer slot and dirty mask'],
  [0x465870, 0x465902, 'profile path and local save'],
  [0x46caf0, 0x46cbc1, 'VID PID and six-byte identity matching'],
  [0x46df50, 0x46e390, 'profile clone load save'],
  [0x463190, 0x4631b9, 'major9 byte reversal'],
  [0x475290, 0x4752b0, 'keyboard VK lookup'],
  [0x486d40, 0x486fe0, 'receiver passive input and output primitives'],
  [0x486fe0, 0x48728b, 'receiver generic read framing'],
  [0x48b090, 0x48b3e0, 'wired discovery'],
  [0x48b440, 0x48b8c0, 'feature header set and get matrix'],
  [0x48b8d0, 0x48b990, 'macro set and get commands'],
  [0x48bb20, 0x48bbd0, 'lighting set and get commands'],
  [0x48bd70, 0x48bfc0, 'per-key color set06 and get86'],
  [0x48c1c0, 0x48c270, 'separate palette set0A and get8A'],
  [0x48c410, 0x48c658, 'reset and identity'],
  [0x48c780, 0x48cc34, 'assignment conversion (code only)'],
  [0x48ce60, 0x48d0e3, 'official macro record conversion'],
  [0x48d230, 0x48d392, 'profile to matrices'],
  [0x48d3a0, 0x48d6bc, 'macro references and offset length directory'],
  [0x48d770, 0x48dae0, 'lighting and system settings builder'],
  [0x48db20, 0x48e60f, 'apply and per-layer matrix sends']
];
if (manifest.currentAddressMapSupported) {
  const lines = dump.split(/\r?\n/);
  const excerpts = ranges.map(([start, end, label]) => {
    const selected = lines.filter(line => {
      const match = /^  ([0-9A-F]{8}):/.exec(line);
      return match && Number.parseInt(match[1], 16) >= start &&
        Number.parseInt(match[1], 16) < end;
    });
    return '## ' + label + ' ' + hex(start) + '..' + hex(end) + '\n' + selected.join('\n');
  });
  fs.writeFileSync(path.join(resolvedOutput, 'verified-excerpts.txt'),
    'SHA256 ' + executable.sha256 + '\nPreferred image base 0x400000; addresses are VA, not RVA.\n\n' + excerpts.join('\n\n'));
} else {
  fs.writeFileSync(path.join(resolvedOutput, 'verified-excerpts.txt'),
    'SHA256 ' + executable.sha256 + '\nUnsupported executable hash. No address-specific conclusions verified.\n');
}
fs.writeFileSync(path.join(resolvedOutput, 'manifest.json'), JSON.stringify(manifest, null, 2) + '\n');
console.log(JSON.stringify({
  outputDir: resolvedOutput, sha256: executable.sha256,
  addressMapVerified: manifest.currentAddressMapSupported,
  anchorsVerified: manifest.anchors?.length ?? 0,
  consumerActionsVerified: manifest.consumerActions?.length ?? 0,
  profileLayoutMatches: manifest.profile.singleProfileF87LayoutMatches
}, null, 2));
