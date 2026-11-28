// The panel's widgets write some text as English literals. Those go through tp() / tpv() (i18n.js PANEL, keyed by the
// English text), so a language can translate them without touching the widgets. These tests keep it that way.
const { test, expect } = require('@playwright/test');
const fs = require('fs');
const path = require('path');

const WWW = path.join(__dirname, '..', '..', 'android', 'app', 'src', 'main', 'assets', 'www');
const FILES = ['main.js', ...fs.readdirSync(path.join(WWW, 'widgets')).filter((f) => f.endsWith('.js')).map((f) => `widgets/${f}`)];
const LIT = String.raw`'((?:[^'\\\n]|\\.)*)'`;
const unquote = (s) => s.replace(/\\'/g, "'");

// Where a widget puts text on screen: h(tag, class, 'text'), toast('text'), an aria-label, or el.textContent / title /
// placeholder = 'text'. A literal there that reads as English words (a capitalised word, or words with a space) is
// text the user sees, and it has to be wrapped. Names, units and symbols ('CPU', 'GB', '—') are not matched.
const SHOWN = [
  new RegExp(String.raw`\bh\(\s*'[\w-]+'\s*,\s*(?:'[^'\n]*'|null)\s*,\s*` + LIT, 'g'),
  new RegExp(String.raw`\btoast\(\s*` + LIT, 'g'),
  new RegExp(String.raw`'aria-label'\s*,\s*` + LIT, 'g'),
  new RegExp(String.raw`\.(?:textContent|title|placeholder)\s*=\s*` + LIT, 'g'),
];
const words = (s) => /[A-Za-z]{3,}/.test(s) && /\s[a-z]|^[A-Z][a-z]+$/.test(s);

test('widget text shown on screen goes through the PANEL table', () => {
  const bare = [];
  for (const f of FILES) {
    const src = fs.readFileSync(path.join(WWW, f), 'utf8');
    for (const re of SHOWN) {
      for (const m of src.matchAll(re)) {
        const s = unquote(m[1]);
        if (words(s)) bare.push(`${f}:${src.slice(0, m.index).split('\n').length} ${JSON.stringify(s)}`);
      }
    }
  }
  expect(bare, 'wrap these in tp() / tpv() and add them to PANEL').toEqual([]);
});

// Every literal handed to tp() / tpv() / en(), for the language tables below.
function panelLiterals() {
  const used = new Set();
  for (const f of FILES) {
    const src = fs.readFileSync(path.join(WWW, f), 'utf8');
    for (const m of src.matchAll(new RegExp(String.raw`\b(?:tp|tpv)\(\s*` + LIT, 'g'))) used.add(unquote(m[1]));
    for (const m of src.matchAll(/\ben\(([^()]*)\)/g)) for (const x of m[1].matchAll(new RegExp(LIT, 'g'))) used.add(unquote(x[1]));
  }
  return [...used].filter((s) => /[A-Za-z]{2,}/.test(s));
}

