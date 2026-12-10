// Runs the reference rules (app-reference.html) on an exported state and writes the Bảng công values
// the reference shows for one month: cell markup + class per day, and the summary columns per employee.
//
// Usage:
//   node tests/fixtures/reference-parity.mjs <app-reference.html> <state.json> <today yyyy-mm-dd> <ym> > out.json
// Example (the committed fixture):
//   node tests/fixtures/reference-parity.mjs ../kdso-chamcong/reference/app-reference.html \
//        tests/fixtures/sample-state.json 2026-12-10 2026-12 > tests/fixtures/parity-2026-12.json
//
// The functions are copied verbatim from the reference script by name (top-level statements start at column 0,
// continuation lines are indented), then evaluated with S = state and today fixed. Visibility = Admin (everyone).
import { readFileSync } from 'node:fs';

const [, , htmlPath, statePath, today, ym] = process.argv;
if (!htmlPath || !statePath || !today || !ym) {
  console.error('usage: reference-parity.mjs <app-reference.html> <state.json> <today> <ym>');
  process.exit(2);
}
const html = readFileSync(htmlPath, 'utf8');
const lines = html.split(/\r?\n/);

// Top-level statement starting at line i, plus its indented continuation lines and a lone closing brace.
function block(i) {
  const out = [lines[i]];
  for (let j = i + 1; j < lines.length && /^(\s|\}$)/.test(lines[j]) && lines[j].trim(); j++) out.push(lines[j]);
  return out.join('\n');
}
function def(name) {
  const re = new RegExp(`^(?:const|let|function)\\s+${name}\\b`);
  const i = lines.findIndex(l => re.test(l));
  if (i < 0) throw new Error('not found in reference: ' + name);
  return block(i);
}
// The state normalisation run at load (defaults, leave type catalog, gm/pm fix-ups).
function normalisation() {
  const a = lines.findIndex(l => l.startsWith('S.projects||=[];S.cfg.cats||='));
  const b = lines.findIndex(l => l.startsWith('S.tasks||=[];S.cfg.ltypes||='));
  const c = lines.findIndex(l => l.startsWith('const STG='));
  if (a < 0 || b < 0 || c < 0) throw new Error('normalisation block not found');
  return [lines[a], ...lines.slice(b, c)].join('\n');
}

const names = ['esc', 'pad', 'ymd', 'tm', 'hm', 'pd', 'num', 'q4', 'LV', 'isHol', 'baseW', 'dayKind', 'dtype', 'shift',
  'fullStdH', 'nightOv', 'cellTxt', 'negH', 'calc', 'wkSeg', 'wkPool', 'calcW', 'otInfo', 'key', 'emp', 'chainUp',
  'PTY', 'pauseOn', 'empSt', 'offWhy', 'inMonth', 'notLeft', 'monthDays', 'summary', 'LTD', 'syncLV', 'lsymOf'];
const src = [
  'let S = STATE;',
  normalisation(),
  ...names.map(def),
  `let today = ${JSON.stringify(today)};`,
  'syncLV();',
  `const ym = ${JSON.stringify(ym)}, days = monthDays(ym);`,
  `const rows = S.emps.filter(e => inMonth(e, ym)).map(e => {
     const s = summary(e.id, days);
     const cells = {};
     for (const d of days) {
       const c = calcW(e.id, d), ow = !c ? offWhy(e.id, d) : '', miss = !c && !ow && d < today && shift(d);
       const r = S.recs[key(e.id, d)];
       const txt = c ? cellTxt(c, r) : miss ? '·' : ow && shift(d) ? '<span class="offd">–</span>' : '';
       const cls = c ? 'c-' + c.cls : miss ? 'c-miss' : '';
       if (txt || cls) cells[d] = { txt, cls };
     }
     return {
       id: e.id, name: e.name, state: empSt(e),
       summary: {
         cong: num(s.cong), paid: num(s.paid), hrs: num(s.hrs), otAll: num(s.otAll), otWait: s.otWait ? num(s.otWait) : '',
         late: s.late, p: s.p, v: s.v, neg: s.neg ? '−' + num(s.neg) : '', ph: num(s.ph), adj: s.adj,
         otNo: num(s.otNo), conv: num(s.conv), otNet: num(s.otAll - s.neg),
         lv: Object.fromEntries(Object.entries(s.lv).map(([k, v]) => [k, num(v)])),
       },
       cells,
     };
   });`,
  'return { today, ym, std: num(days.reduce((a, d) => a + (shift(d)?.w || 0), 0)), rows };',
].join('\n');

const state = JSON.parse(readFileSync(statePath, 'utf8'));
const result = new Function('STATE', src)(state);
process.stdout.write(JSON.stringify(result, null, 1) + '\n');
