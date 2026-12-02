// The Flywell TV remote: a full remote for the TV page, and the key sender the trackpad uses in its TV mode. The tablet
// talks to the TV itself over Wi-Fi (the TV's button listener, TvRemote.kt), so it works without the computer.
import { bridge, h, haptic, toast } from '../main.js';
import { W } from '../registry.js';

// Android KeyEvent codes (the TV protocol uses the same numbers)
export const TV = { UP: 19, DOWN: 20, LEFT: 21, RIGHT: 22, OK: 23, BACK: 4, HOME: 3, MENU: 82, VOL_UP: 24, VOL_DOWN: 25,
  MUTE: 164, PLAY: 85, REWIND: 89, FORWARD: 90, POWER: 26, INPUT: 178, SEARCH: 84 };

export const tvAvailable = () => typeof bridge?.tvKey === 'function';
export const tvState = () => { try { return JSON.parse(bridge?.tvStatus?.() || '{}'); } catch (_) { return {}; } };
export function tvKey(code) { if (tvAvailable()) bridge.tvKey(code); }

// the shell's events (ready, error) as a DOM event every remote on screen listens to
window.onTvEvent = (json) => {
  let e = {};
  try { e = JSON.parse(json); } catch (_) {}
  document.dispatchEvent(new CustomEvent('pb:tv', { detail: e }));
  if (e.type === 'error' && e.message) toast(e.message, 'err');
};

W.tvremote = {
  needs: [],
  create(box) {
    if (!tvAvailable()) { box.append(h('div', 'empty', 'The TV remote works in the Perch app on the tablet')); return {}; }
    const btn = (label, code, cls = '') => {
      const b = h('button', 'tv-b ' + cls, label);
      b.type = 'button';
      b.onclick = () => { haptic(); tvKey(code); };
      return b;
    };
    const pad = h('div', 'tv-pad',
      btn('▲', TV.UP, 'up'), btn('◀', TV.LEFT, 'left'), btn('OK', TV.OK, 'ok'), btn('▶', TV.RIGHT, 'right'), btn('▼', TV.DOWN, 'down'));
    const keys = h('div', 'tv-keys',
      btn('Back', TV.BACK), btn('Home', TV.HOME), btn('Menu', TV.MENU),
      btn('Vol −', TV.VOL_DOWN), btn('Mute', TV.MUTE), btn('Vol +', TV.VOL_UP),
      btn('Rewind', TV.REWIND), btn('Play / pause', TV.PLAY), btn('Forward', TV.FORWARD),
      btn('Power', TV.POWER, 'power'), btn('Source', TV.INPUT), btn('Search', TV.SEARCH));

    // the TV's address: set once; every key press after that connects by itself
    const status = h('div', 'tv-status');
    const ip = h('input', 'tv-in');
    Object.assign(ip, { type: 'text', inputMode: 'decimal', placeholder: 'TV IP address' });
    ip.setAttribute('aria-label', 'TV IP address');
    const connect = h('button', 'tv-act', 'Connect');
    connect.type = 'button';
    connect.onclick = () => { haptic(); status.textContent = 'Connecting…'; bridge.tvSetHost(ip.value.trim()); };
    const side = h('div', 'tv-side', h('div', 'w-title', 'TV'), status, ip, connect);
    const draw = (s = tvState()) => {
      ip.value = ip.value || s.host || '';
      status.textContent = s.ready ? `Connected to ${s.host}` : `TV at ${s.host || '?'} · connects on the first key`;
      status.classList.toggle('on', !!s.ready);
    };
    const onEvent = (e) => draw(e.detail);
    document.addEventListener('pb:tv', onEvent);
    draw();
    box.append(h('div', 'tv-body', pad, keys, side));
    return { destroy() { document.removeEventListener('pb:tv', onEvent); } };
  },
};
