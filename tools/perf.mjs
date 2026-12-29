// What the mod costs the running game, about a minute: with no page, with each screen's data, and with a page open.
//   node tools/perf.mjs [port]      (a game loaded and not paused, the Overview's page closed)
const base = `http://localhost:${process.argv[2] ?? 4722}`;
const wait = ms => new Promise(r => setTimeout(r, ms));
const get = async path => {
  const t = performance.now();
  const r = await fetch(base + path, { signal: AbortSignal.timeout(20000) });
  const text = await r.text();
  return { ok: r.ok, ms: performance.now() - t, kb: text.length / 1024, text };
};
const perf = async (reset = true) => JSON.parse((await get('/api/perf' + (reset ? '?reset=1' : ''))).text);
const frames = p => p.frames.map(f => `${f.name}: ${f.count} frames, avg ${f.avg} ms, max ${f.max} ms`).join(' | ')
  + ` | victory from the game ${p.victory?.fromGame}, ours ${p.victory?.ours}`
  + ` | GC ${p.memory.collections.join('/')} paused ${p.memory.pauseMs} ms, managed ${p.memory.managedMb} MB, process ${p.memory.processMb} MB`;
const table = (p, min = 0) => console.table(Object.fromEntries(p.reads.filter(r => r.max >= min).map(({ name, ...r }) => [name, r])));

const first = await perf();
console.log(`mod ${first.mod}, ${first.status}`, first.size);

console.log('\n== No page (15 s; the first 11 s may still collect for a page just closed)');
await wait(11000);
await perf();
await wait(15000);
let p = await perf();
console.log(frames(p));
table(p);

console.log('\n== Each screen, 3 times');
const paths = ['/api/info', '/api/ships', '/api/resources', '/api/index', '/api/researchview', '/api/reference', '/api/refstate', '/api/galaxy',
  '/api/diplomacy', '/api/chronicle', '/api/characters', '/api/quests', '/api/contracts', '/api/wars', '/api/history', '/api/search?q=a', '/api/commands'];
const sizes = {};
for (const path of paths) {
  for (let i = 0; i < 3; i++) {
    const r = await get(path);
    sizes[path] = { ok: r.ok, ms: Math.round(r.ms), kb: Math.round(r.kb) };
    await wait(250);
  }
}
console.table(sizes);
p = await perf();
console.log(frames(p));
table(p);

console.log('\n== Like a page open, Diplomacy too (24 s, everything every 2 s)');
for (let i = 0; i < 12; i++) {
  await Promise.all([...['/api/info', '/api/construction', '/api/colonies', '/api/research', '/api/messages', '/api/ships', '/api/resources', '/api/follow', '/api/diplomacy'].map(get), wait(2000)]);
}
p = await perf();
console.log(frames(p));
table(p);
