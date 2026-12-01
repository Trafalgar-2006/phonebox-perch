// The tablet's own Settings sheet (overview › Settings). Brightness and standby stay on this tablet (localStorage); the
// page order, the shown pages and four display switches are saved on the computer through /api/panel/settings, the
// phone's narrow write path (the values travel in the query string: the app's proxy forwards no request body).
import { $, api, applyBrightness, bridge, cfg, cfgVersion, h, haptic, loadConfig, setAod, store, toast } from './main.js';

export const standbyColor = () => store.get('standbyColor', 'red');
export function applyStandbyColor() { document.body.classList.toggle('sb-white', standbyColor() === 'white'); }

function sw(on, set) {
  const b = h('button', 'set-sw' + (on ? ' on' : ''));
  b.type = 'button';
  b.setAttribute('role', 'switch');
  b.setAttribute('aria-checked', String(on));
  b.onclick = () => { haptic(); on = !on; b.classList.toggle('on', on); b.setAttribute('aria-checked', String(on)); set(on); };
  return b;
}

function seg(options, cur, set) {
  const wrap = h('div', 'set-seg');
  for (const [value, label] of options) {
    const b = h('button', value === cur ? 'on' : '', label);
    b.type = 'button';
    b.onclick = () => { haptic(); wrap.querySelectorAll('button').forEach((x) => x.classList.toggle('on', x === b)); set(value); };
    wrap.append(b);
  }
  return wrap;
}

function slider(value, label, set) {
  const r = h('input', 'set-range');
  Object.assign(r, { type: 'range', min: 5, max: 100, value: Math.round(value * 100) });
  r.setAttribute('aria-label', label);
  r.oninput = () => set(r.value / 100);
  return r;
}

const row = (label, control, hint) => h('div', 'set-row', h('div', 'set-l', h('b', null, label), hint ? h('small', null, hint) : null), control);
const section = (title, ...rows) => h('section', 'set-sec', h('h3', null, title), ...rows);

async function save(params) {
  const q = new URLSearchParams({ ...params, version: cfgVersion ?? '' });
  try {
    await api('/panel/settings?' + q, 'POST', 8000);
    return true;
  } catch (e) {
    toast(e.status === 409 ? 'Changed on the computer meanwhile: try again' : 'Could not save on the computer', 'err');
    return false;
  } finally {
    await loadConfig();
  }
}

function screen() {
  const hasLight = (() => { try { return JSON.parse(bridge?.sensors?.() || '{}').light === true; } catch (_) { return false; } })();
  const cur = store.get('bright', cfg.display?.autoBrightness && hasLight ? 'room' : 'system');
  const fixed = slider(typeof cur === 'number' ? cur : 0.6, 'Brightness', (v) => { store.set('bright', v); applyBrightness(true); });
  fixed.hidden = typeof cur !== 'number';
  const modes = [['system', 'Tablet setting'], ...(hasLight ? [['room', 'Follow the room']] : []), ['fixed', 'Fixed']];
  return section('Screen',
    row('Brightness', seg(modes, typeof cur === 'number' ? 'fixed' : cur, (m) => {
      store.set('bright', m === 'fixed' ? fixed.value / 100 : m);
      fixed.hidden = m !== 'fixed';
      applyBrightness(true);
    })),
    fixed);
}

function standby(close) {
  const d = cfg.display || {};
  const go = h('button', 'set-btn', 'Start standby now');
  go.type = 'button';
  go.onclick = () => { close(); setAod(true); };
  return section('Standby',
    row('Brightness', slider(store.get('standbyBright', 0.35), 'Standby brightness', (v) => { store.set('standbyBright', v); applyBrightness(true); })),
    row('Clock colour', seg([['red', 'Red'], ['white', 'White']], standbyColor(), (c) => { store.set('standbyColor', c); applyStandbyColor(); })),
    row('On the charger', sw(!!d.idleToPanel, (on) => save({ idleToPanel: on ? 1 : 0 })), `Standby after ${d.idleToPanelSec || 120} s without a touch`),
    go);
}

function clockAndTouch() {
  const d = cfg.display || {};
  return section('Clock and touch',
    row('Seconds on the clock', sw(d.showSeconds !== false, (on) => save({ showSeconds: on ? 1 : 0 }))),
    row('24-hour clock', sw(String(d.hour12) !== 'true', (on) => save({ hour12: on ? 0 : 1 }))),
    row('Vibrate on touch', sw(d.vibrate !== false, (on) => save({ vibrate: on ? 1 : 0 }))));
}

function pages() {
  const list = h('div', 'set-pages');
  const draw = () => {
    const all = cfg.pages || [];
    list.replaceChildren(...all.map((p, i) => {
      const name = p.title || p.id;
      const move = (by) => {
        const ids = all.map((x) => x.id);
        [ids[i], ids[i + by]] = [ids[i + by], ids[i]];
        haptic();
        save({ order: ids.join(',') }).then(draw);
      };
      const arrow = (text, by, label) => {
        const b = h('button', 'set-mv', text);
        b.type = 'button';
        b.disabled = !all[i + by];
        b.setAttribute('aria-label', label);
        b.onclick = () => move(by);
        return b;
      };
      const shown = sw(p.enabled !== false, (on) => {
        const hidden = all.filter((x) => (x.id === p.id ? !on : x.enabled === false)).map((x) => x.id);
        save({ hidden: hidden.join(',') }).then(draw);
      });
      shown.setAttribute('aria-label', `Show ${name}`);
      return h('div', 'set-page' + (p.enabled === false ? ' off' : ''), h('span', 'set-pi', p.icon || ''), h('b', null, name),
        arrow('↑', -1, `Move ${name} up`), arrow('↓', 1, `Move ${name} down`), shown);
    }));
  };
  draw();
  return section('Pages', h('small', 'set-note', 'The arrows move a page, the switch hides it.'), list);
}

export const settingsOpen = () => !$('setSheet').hidden;
export function closeSettings() { const box = $('setSheet'); box.hidden = true; box.replaceChildren(); }

export function openSettings() {
  const box = $('setSheet');
  const done = h('button', 'set-x', 'Done');
  done.type = 'button';
  done.onclick = () => { haptic(); closeSettings(); };
  box.replaceChildren(
    h('header', 'set-head', h('h2', null, 'Settings'), done),
    h('div', 'set-body',
      h('div', 'set-col', screen(), standby(closeSettings)),
      h('div', 'set-col', pages(), clockAndTouch(), h('small', 'set-note', 'Widgets, shortcuts and rules are in Perch settings on the computer.'))));
  box.hidden = false;
}
