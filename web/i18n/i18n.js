// Page language. The page is written and rendered in English; in another language this script translates what is
// shown (text nodes and the title / placeholder / aria-label attributes) from a table, as the page draws it. The
// English stays the page's own words, so labels the code uses as keys keep working, and text that comes from the
// game (names, descriptions: already in the game's language) passes through untouched.
// The choice is the browser's (localStorage 'overview.lang'); nothing on the server.
(() => {
  const KEY = 'overview.lang';
  let lang = 'en';
  try { lang = localStorage.getItem(KEY) || 'en'; } catch { }
  if (!['en', 'pt'].includes(lang)) lang = 'en';
  window.OV_LANG = lang;
  window.setOverviewLang = l => { try { localStorage.setItem(KEY, l); } catch { } location.reload(); };
  document.documentElement.lang = lang === 'pt' ? 'pt-BR' : 'en';
  if (lang === 'en') return;

  const table = window.OV_PT || { text: {}, patterns: [] };
  const exact = new Map(Object.entries(table.text));
  // Patterns are whole-text regexes ("^...$") for text with values in it: "5 of 12", "3 ships".
  const patterns = (table.patterns || []).map(([re, to]) => [new RegExp('^(?:' + re + ')$'), to]);
  const cache = new Map();            // text -> translation, or null when there is none
  const ours = new Set();             // translations we wrote, so their own mutations are left alone
  const misses = new Set();
  window.OV_MISSES = misses;          // in the console: copy([...OV_MISSES].join('\n'))
  window.OV_TRANSLATE = s => translate(s) ?? s;   // in the console, to try a text

  // Multi-line text (tooltips built as one title with "\n" between parts): each line on its own.
  function translate(raw) {
    if (raw.includes('\n')) {
      let changed = false;
      const lines = raw.split('\n').map(l => { const v = translateLine(l); if (v !== null) { changed = true; return v; } return l; });
      if (!changed) return null;
      const out = lines.join('\n');
      ours.add(out.trim());
      return out;
    }
    return translateLine(raw);
  }

  function translateLine(raw) {
    const text = raw.trim();
    if (!text || ours.has(text) || !/[A-Za-z]{2}/.test(text)) return null;
    let out = cache.get(text);
    if (out === undefined) {
      out = exact.get(text) ?? null;
      if (out === null && text.length < 300) {
        for (const [re, to] of patterns) {
          if (re.test(text)) { out = text.replace(re, to); break; }
        }
      }
      // Parts joined with " · " (the page's separator): each part on its own when the whole has no entry.
      if (out === null && text.includes(' · ')) {
        let changed = false;
        const parts = text.split(' · ').map(p => { const v = translateLine(p); if (v !== null) { changed = true; return v.trim(); } return p; });
        if (changed) out = parts.join(' · ');
      }
      if (out === null && misses.size < 5000) misses.add(text);
      if (cache.size > 50000) cache.clear();
      cache.set(text, out);
    }
    if (out === null || out === text) return null;
    ours.add(out);
    return raw.replace(text, out);
  }

  const ATTRS = ['title', 'placeholder', 'aria-label', 'data-label'];   // data-label: cell labels on narrow screens
  const SKIP = new Set(['SCRIPT', 'STYLE', 'TEXTAREA', 'CODE', 'KBD']);

  function visit(n) {
    if (n.nodeType === 3) {
      const p = n.parentNode;
      if (!p || SKIP.has(p.nodeName) || (p.closest && p.closest('[data-no-i18n]'))) return;
      const v = translate(n.nodeValue);
      if (v !== null) n.nodeValue = v;
      return;
    }
    if (n.nodeType !== 1 || SKIP.has(n.nodeName) || n.hasAttribute('data-no-i18n')) return;
    for (const a of ATTRS) {
      const val = n.getAttribute(a);
      if (val) {
        const v = translate(val);
        if (v !== null) n.setAttribute(a, v);
      }
    }
    for (const c of n.childNodes) visit(c);
  }

  const observer = new MutationObserver(list => {
    for (const m of list) {
      if (m.type === 'childList') m.addedNodes.forEach(visit);
      else if (m.type === 'characterData') visit(m.target);
      else if (m.type === 'attributes') {
        const val = m.target.getAttribute(m.attributeName);
        if (val) {
          const v = translate(val);
          if (v !== null) m.target.setAttribute(m.attributeName, v);
        }
      }
    }
  });

  function start() {
    visit(document.body);
    observer.observe(document.body, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ATTRS });
  }
  if (document.body) start(); else document.addEventListener('DOMContentLoaded', start);
})();
