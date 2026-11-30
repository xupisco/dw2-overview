// Builds web/i18n/pt-BR.js from tools/i18n/parts/ov*.json (ov0 = decisions, merged first; then the areas A-F; ovZ = additions). Run: node tools/i18n/merge.js
// ovA..ovF.json -> Overview\web\i18n\pt-BR.js. First translation of an English text wins; conflicts are listed.
const fs = require('fs'), path = require('path');
const dir = path.join(__dirname, 'parts');
const text = {}, from = {}, conflicts = [], patterns = [], seenPat = new Set(), bad = [];
for (const f of fs.readdirSync(dir).filter(f => /^ov[0A-FZ]\.json$/.test(f)).sort()) {
  const j = JSON.parse(fs.readFileSync(path.join(dir, f), 'utf8'));
  for (const [en, pt] of Object.entries(j.text || {})) {
    if (typeof pt !== 'string' || !pt.trim()) continue;
    if (text[en] !== undefined && text[en] !== pt) { conflicts.push(`${en} | ${from[en]}: ${text[en]} | ${f}: ${pt}`); continue; }
    text[en] = pt; from[en] = f;
  }
  for (const p of j.patterns || []) {
    if (!Array.isArray(p) || p.length !== 2) { bad.push(`${f}: ${JSON.stringify(p)}`); continue; }
    try { new RegExp('^(?:' + p[0] + ')$'); } catch (e) { bad.push(`${f}: ${p[0]} (${e.message})`); continue; }
    if (seenPat.has(p[0])) continue;
    seenPat.add(p[0]); patterns.push(p);
  }
}
// Each part keeps its own order (specific before general); patterns with few literal letters go last, so a
// generic one from one part never shadows a specific one from another.
const literal = s => s.replace(/\\./g, '').replace(/\([^)]*\)|\[[^\]]*\]|[.*+?{}|^$]/g, '').replace(/[^A-Za-z]/g, '').length;
const specific = patterns.filter(p => literal(p[0]) >= 8), generic = patterns.filter(p => literal(p[0]) < 8);
patterns.length = 0; patterns.push(...specific, ...generic);
const out = '// Brazilian Portuguese table for i18n.js: "text" = exact English (trimmed text node or attribute) -> Portuguese;\n' +
  '// "patterns" = [regex source, replacement], tested as ^(?:source)$ on the whole text (longer patterns first).\n' +
  'window.OV_PT = ' + JSON.stringify({ text, patterns }, null, 1) + ';\n';
fs.writeFileSync(path.join(__dirname, '..', '..', 'web', 'i18n', 'pt-BR.js'), out, 'utf8');
console.log(`text ${Object.keys(text).length}, patterns ${patterns.length}, conflicts ${conflicts.length}, bad ${bad.length}`);
for (const c of conflicts.slice(0, 40)) console.log('C ' + c);
for (const b of bad) console.log('B ' + b);
