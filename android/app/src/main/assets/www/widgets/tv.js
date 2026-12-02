// The Flywell TV remote: a full remote for the TV page, and the key sender the trackpad uses in its TV mode. The tablet
// talks to the TV itself over Wi-Fi (Android TV Remote protocol, TvRemote.kt), so it works without the computer.
import { bridge, h, haptic, toast } from '../main.js';
import { W } from '../registry.js';

// Android KeyEvent codes (the TV protocol uses the same numbers)
export const TV = { UP: 19, DOWN: 20, LEFT: 21, RIGHT: 22, OK: 23, BACK: 4, HOME: 3, MENU: 82, VOL_UP: 24, VOL_DOWN: 25,
  MUTE: 164, PLAY: 85, REWIND: 89, FORWARD: 90, POWER: 26, INPUT: 178, SEARCH: 84 };

export const tvAvailable = () => typeof bridge?.tvKey === 'function';
export const tvState = () => { try { return JSON.parse(bridge?.tvStatus?.() || '{}'); } catch (_) { return {}; } };
export function tvKey(code) { if (tvAvailable()) bridge.tvKey(code); }

// the shell's events (code shown, ready, closed, error) as a DOM event every remote on screen listens to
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

    // pairing: once per TV; the TV shows a 6-character code
    const status = h('div', 'tv-status');
    const ip = h('input', 'tv-in');
    Object.assign(ip, { type: 'text', inputMode: 'decimal', placeholder: 'TV IP address' });
    ip.setAttribute('aria-label', 'TV IP address');
    const code = h('input', 'tv-in');
    Object.assign(code, { type: 'text', placeholder: 'Code on the TV', maxLength: 6, autocapitalize: 'characters' });
    code.setAttribute('aria-label', 'Code on the TV');
    const pairBtn = h('button', 'tv-act', 'Pair with TV');
    const codeBtn = h('button', 'tv-act', 'Confirm');
    const forgetBtn = h('button', 'tv-act ghost', 'Pair again');
    pairBtn.type = codeBtn.type = forgetBtn.type = 'button';
    pairBtn.onclick = () => { haptic(); status.textContent = 'Asking the TV to show a code…'; bridge.tvPair(ip.value.trim()); };
    codeBtn.onclick = () => { haptic(); status.textContent = 'Pairing…'; bridge.tvCode(code.value.trim()); };
    forgetBtn.onclick = () => { haptic(); bridge.tvForget(); };
    const codeRow = h('div', 'tv-coderow', code, codeBtn);
    const pairing = h('div', 'tv-pairing', ip, pairBtn, codeRow);

    const side = h('div', 'tv-side', h('div', 'w-title', 'TV'), status, pairing, forgetBtn);
    const draw = (s = tvState(), note = '') => {
      ip.value = ip.value || s.host || '';
      pairing.hidden = !!s.paired;
      forgetBtn.hidden = !s.paired;
      codeRow.hidden = !(note === 'code' || (note === 'error' && !codeRow.hidden)); // a wrong code keeps the field
      status.textContent = note === 'code' ? 'Type the code the TV shows'
        : s.ready ? `Connected to ${s.host}` : s.paired ? `Paired with ${s.host} · connects on the first key` : 'Not paired yet';
      status.classList.toggle('on', !!s.ready);
    };
    const onEvent = (e) => draw(e.detail, e.detail?.type);
    document.addEventListener('pb:tv', onEvent);
    draw();
    box.append(h('div', 'tv-body', pad, keys, side));
    return { destroy() { document.removeEventListener('pb:tv', onEvent); } };
  },
};
