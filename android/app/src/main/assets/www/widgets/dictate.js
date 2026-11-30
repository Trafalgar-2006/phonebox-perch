import { API, PANEL_HEADERS, bridge, curPage, h, haptic, icon, pages, t, toast, tp } from '../main.js';
import { W } from '../registry.js';

// ---------------------------------------------------------------- dictation
// Tap the microphone, speak, and the text is typed into the app in front on the PC. The phone's own speech recognizer
// (Android, through the app's bridge) turns speech into text; the agent types it, and only when this widget's own
// "Type the text on the computer" option is on. The microphone is open only while the button shows it, at most a
// minute, and never while the widget is out of sight. Nothing is stored.
// With the widget's keyboard on, the phone's keyboard types on the PC too, as it writes, with a row of a keyboard's keys.

// Each recognition session has an id from the bridge; its events go to the widget that started it, so one widget's
// session never ends or answers another's.
const sessions = new Map();
window.onAndroidSpeech = (kind, text, id) => { const handler = sessions.get(id); if (handler) handler(kind, text); };

const MAX_CHARS = 1000; // Dictation.MaxChars on the agent

const ERRORS = {
  '1': 'w.dictate.network', '2': 'w.dictate.network', '4': 'w.dictate.network', '13': 'w.dictate.network',
  '6': 'w.dictate.noMatch', '7': 'w.dictate.noMatch',
  '9': 'w.dictate.permission', permission: 'w.dictate.permission', 'permission-blocked': 'w.dictate.permissionBlocked',
  unavailable: 'w.dictate.unavailable', 'offline-unsupported': 'w.dictate.offlineUnsupported', 'offline-unavailable': 'w.dictate.network',
};

// The text, keys and Backspaces go in the query: the app's transport sends no request bodies. The agent may take up to
// 25 s for the longest text (typing plus the queue); the app's transport waits 30 s.
async function request(query) {
  const ctl = new AbortController();
  const timer = setTimeout(() => ctl.abort(), 30_000);
  try {
    const r = await fetch(`${API}/dictate?${query}`, { method: 'POST', cache: 'no-store', signal: ctl.signal, headers: PANEL_HEADERS });
    if (!r.ok) {
      let error = 'HTTP ' + r.status;
      try { error = (await r.json()).error || error; } catch (_) {}
      throw new Error(error);
    }
  } finally { clearTimeout(timer); }
}

// ---------------------------------------------------------------- keyboard
// The field holds what was typed since the last key of the row, Enter, click on the trackpad or leaving the field. Each
// change goes out as Backspaces for what the field lost and the text it gained, so the keyboard's autocorrect and
// suggestions fix the computer's text too. That holds while the computer's caret stays at the end of that text, which
// is why anything that may move it starts the field afresh.
// [key, label]: a label in {braces} is an icon
const ROW = [['esc', 'Esc'], ['tab', 'Tab'], ['ctrl', 'Ctrl'], ['alt', 'Alt'], ['shift', 'Shift'], ['win', 'Win'],
  ['left', '{arrow-left}'], ['up', '{arrow-up}'], ['down', '{arrow-down}'], ['right', '{arrow-right}'],
  ['backspace', '{delete}'], ['enter', '{corner-down-left}']];
const MODS = ['ctrl', 'alt', 'shift', 'win'];
const DEFAULT_SHORTCUTS = ['Copy=ctrl+c', 'Paste=ctrl+v', 'Undo=ctrl+z', 'Snip=win+shift+s', 'Alt+Tab=alt+tab'];
// a hardware keyboard's keys (a Bluetooth keyboard on the phone), by KeyboardEvent.key
const NAMED = { Enter: 'enter', Tab: 'tab', Escape: 'esc', ArrowLeft: 'left', ArrowRight: 'right', ArrowUp: 'up', ArrowDown: 'down',
  Delete: 'delete', Home: 'home', End: 'end', PageUp: 'pageup', PageDown: 'pagedown', Insert: 'insert' };

function keyboard(o, wq) {
  const field = h('input', 'kb-field');
  Object.assign(field, { type: 'text', maxLength: MAX_CHARS, autocomplete: 'off', disabled: o.control !== true });
  field.setAttribute('autocapitalize', 'off');
  field.setAttribute('enterkeyhint', 'send');
  field.setAttribute('aria-label', tp('Type on the computer'));
  let alive = true, sent = '', last = '', busy = false;
  const steps = []; // { text, key }: what the field held when a key was pressed, and the key (null: only start afresh)
  const mods = new Set();

  const buttons = ROW.map(([k, label]) => {
    const b = h('button', 'kb-key', label.startsWith('{') ? icon(label.slice(1, -1)) : label);
    b.disabled = o.control !== true;
    b.setAttribute('aria-label', k);
    // the field keeps the focus, so the phone's keyboard stays up while the row is tapped
    b.addEventListener('pointerdown', (e) => e.preventDefault());
    b.onclick = () => {
      haptic();
      if (!MODS.includes(k)) { press(combo(k)); return; }
      if (mods.has(k)) mods.delete(k); else mods.add(k);
      b.classList.toggle('on', mods.has(k));
    };
    return b;
  });
  const row = h('div', 'kb-keys', buttons);

  // Ctrl, Alt, Shift and Win of the row hold for the next key, with those a hardware keyboard holds
  function combo(k, held = []) {
    const all = new Set([...held, ...mods]);
    mods.clear();
    for (const b of buttons) b.classList.remove('on');
    return [...MODS.filter((m) => all.has(m)), k].join('+');
  }

  async function pump() {
    if (busy) return;
    busy = true;
    try {
      while (alive) {
        const step = steps[0];
        const target = step ? step.text : field.value;
        if (target !== sent) {
          const a = Array.from(sent), b = Array.from(target); // by code point: one Backspace erases an emoji
          let i = 0;
          while (i < a.length && i < b.length && a[i] === b[i]) i++;
          sent = target;
          await request(`${wq}&back=${a.length - i}&typed=${encodeURIComponent(b.slice(i).join(''))}`);
          continue;
        }
        if (!step) break;
        steps.shift();
        sent = '';
        if (step.key) await request(`${wq}&key=${encodeURIComponent(step.key)}`);
      }
    } catch (e) {
      steps.length = 0;
      sent = field.value; // carry on from here rather than repeat what failed
      if (alive) toast(e?.message || t('w.offline'), 'err');
    } finally { busy = false; }
  }

  function press(key) {
    steps.push({ text: field.value, key });
    field.value = last = '';
    pump();
  }
  const restart = () => { if (field.value) press(null); };

  field.addEventListener('input', () => {
    // with Ctrl, Alt, Shift or Win of the row on, a letter or digit typed now is that key: Ctrl + C, Win + E...
    const ch = field.value.startsWith(last) ? field.value.slice(last.length) : '';
    if (mods.size && /^[a-z0-9]$/i.test(ch)) {
      field.value = last;
      press(combo(ch.toLowerCase()));
      return;
    }
    last = field.value;
    pump();
  });
  field.addEventListener('keydown', (e) => {
    if (e.isComposing || e.keyCode === 229) return;
    const held = [e.ctrlKey && 'ctrl', e.altKey && 'alt', e.shiftKey && 'shift', e.metaKey && 'win'].filter(Boolean);
    let k = NAMED[e.key] || (/^F([1-9]|1[0-2])$/.test(e.key) ? e.key.toLowerCase() : null);
    // Backspace in an empty field erases on the computer; in a full one the field's own change does
    if (!k && e.key === 'Backspace' && !field.value) k = 'backspace';
    if (!k && (e.ctrlKey || e.altKey || e.metaKey) && /^[a-z0-9]$/i.test(e.key)) k = e.key.toLowerCase();
    if (!k) return;
    e.preventDefault();
    press(combo(k, held));
  });
  field.addEventListener('blur', restart);
  document.addEventListener('pb:pointer', restart);

  // One-tap chips beside the field: shortcuts ("shortcuts", a "Label=keys" line each, e.g. "Snip=win+shift+s") and
  // snippets ("snippets", a "Label=text" or plain text line each), typed at the computer's caret.
  const lines = (v, fallback) => (Array.isArray(v) ? v : typeof v === 'string' ? v.split('\n') : fallback)
    .map((l) => String(l).trim()).filter(Boolean)
    .map((l) => { const i = l.indexOf('='); return i > 0 ? [l.slice(0, i).trim(), l.slice(i + 1).trim()] : [l.length > 18 ? l.slice(0, 17) + '…' : l, l]; })
    .filter(([label, value]) => label && value);
  const typeSnippet = (text) => {
    steps.push({ text: field.value + Array.from(text).slice(0, MAX_CHARS).join(''), key: null });
    field.value = last = '';
    pump();
  };
  const chip = (label, run, cls) => {
    const b = h('button', cls, label);
    b.disabled = o.control !== true;
    b.addEventListener('pointerdown', (e) => e.preventDefault()); // keeps the phone's keyboard up, like the row
    b.onclick = () => { haptic(); run(); };
    return b;
  };
  const chips = h('div', 'kb-chips',
    ...lines(o.shortcuts, DEFAULT_SHORTCUTS).map(([label, keys]) => chip(label, () => press(keys.toLowerCase().replace(/\s+/g, '')), 'kb-chip')),
    ...lines(o.snippets, []).map(([label, text]) => chip(label, () => typeSnippet(text), 'kb-chip snip')));

  return {
    field, row, chips, restart,
    destroy() { alive = false; document.removeEventListener('pb:pointer', restart); },
  };
}

W.dictate = {
  needs: ['tick'],
  create(box, { o, page, w }) {
    box.classList.add('dc');
    const wq = 'widget=' + encodeURIComponent(`${page.id}/${w.id}`);
    const mic = h('button', 'dc-mic', icon('mic'));
    mic.setAttribute('aria-label', t('w.dictate.tap'));
    const said = h('div', 'dc-text');
    const note = h('div', 'dc-note', t('w.dictate.tap'));
    const kb = o.keyboard === true ? keyboard(o, wq) : null;
    if (kb) {
      box.classList.add('kb');
      box.append(h('div', 'kb-line', mic, kb.field, kb.chips), kb.row);
    } else box.append(mic, said, note);

    let alive = true, session = 0;
    const can = !!(bridge && bridge.listen && bridge.canListen);
    const visible = () => !document.body.classList.contains('night') && pages[curPage] === page && !box.closest('.stack-item:not(.active)');
    let watch = 0;
    const done = () => { sessions.delete(session); session = 0; mic.classList.remove('on'); clearInterval(watch); watch = 0; };
    // update() reaches only widgets near the shown page and stops at night, so a session watches by itself
    const guard = () => { if (session && !visible()) { bridge.cancelListening(session); done(); say('w.dictate.tap'); } };
    // with the keyboard, what the microphone hears and says shows in the empty field
    const show = (text) => { if (kb) kb.field.placeholder = text || tp('Type here: it goes to the computer'); else note.textContent = text; };
    const say = (key) => show(key ? t(key) : '');
    const heard = (text) => { if (kb) show(text); else said.textContent = text; };

    async function send(text) {
      if (o.control !== true) { say('w.dictate.controlOff'); return; }
      // Nothing is cut short: a text the agent wouldn't take whole (Dictation.MaxChars, its 16 KB request line) isn't sent at all
      const query = encodeURIComponent(text);
      if (text.length > MAX_CHARS || query.length > 12_000) { say('w.dictate.tooLong'); return; }
      try {
        await request(`${wq}&text=${query}`);
        if (alive) say('w.dictate.sent');
      } catch (e) {
        if (alive) { say(''); toast(e?.message || t('w.offline'), 'err'); }
      }
    }

    function onSpeech(kind, text) {
      if (!alive) return;
      if (kind === 'ready') { heard(''); say('w.dictate.listening'); }
      else if (kind === 'partial') heard(text);
      else if (kind === 'final') {
        done();
        heard(text);
        if (text.trim()) send(text); else say('w.dictate.noMatch');
      } else if (kind === 'error') {
        done();
        say(text === 'cancelled' ? 'w.dictate.tap' : ERRORS[text] || 'w.dictate.noMatch');
      }
    }

    mic.onclick = () => {
      haptic();
      if (!can) { say('w.dictate.update'); return; }
      if (session) { bridge.stopListening(session); return; }
      if (!bridge.canListen()) { say('w.dictate.unavailable'); return; }
      kb?.restart(); // the spoken text lands after what the field typed, so the field starts afresh
      // a session another widget runs is cancelled by the bridge, and that widget hears so through its own id
      session = bridge.listen(String(o.language || '').trim(), o.offline === true) || 0;
      if (!session) return;
      sessions.set(session, onSpeech);
      watch = setInterval(guard, 500);
      mic.classList.add('on');
      heard('');
      say('w.dictate.listening');
    };

    if (kb) say(o.control !== true ? 'w.dictate.controlOff' : '');
    else if (!can) say('w.dictate.update');
    else if (o.control !== true) say('w.dictate.controlOff');

    return {
      update() {
        // the microphone closes when the widget leaves the screen (another page or card, the night screen)
        guard();
      },
      destroy() {
        alive = false;
        if (session) bridge.cancelListening(session);
        done();
        kb?.destroy();
      },
    };
  },
};
