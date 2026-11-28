import { $, API, I18n, LOCALE, PANEL_HEADERS, ago, api, h, haptic, icon, safeFetch, sizeCanvas, store, t, tick, toast, tp } from '../main.js';
import { W } from '../registry.js';
import { cached, every, fmtNum, lines, pctSpan, sparkLine } from './helpers.js';

// Headlines from the RSS / Atom feeds set up on the PC. The agent fetches them (at most every 15 minutes); the
// phone gets titles, the feed's name and times, and opens an article on the PC by its id. The list scrolls, and an
// article opened from this phone loses its accent bar (the ids it opened are kept on the phone).
const FEEDS_READ = 'feeds-read', FEEDS_READ_MAX = 500, FEEDS_SHOWN = 60;
const feedsRead = () => new Set(store.get(FEEDS_READ, []));
const markFeedRead = (id) => {
  const ids = store.get(FEEDS_READ, []).filter((x) => x !== id);
  ids.push(id);
  store.set(FEEDS_READ, ids.slice(-FEEDS_READ_MAX));
};
W.feeds = {
  needs: ['tick'],
  create(box, { o }) {
    const only = String(o.feed || '').trim().toLowerCase();
    const onlyCat = String(o.category || '').trim().toLowerCase();
    const showSource = o.showSource !== false, showTime = o.showTime !== false;
    const lineCount = ['2', '3'].includes(String(o.lines)) ? +o.lines : 1;
    const list = h('div', 'fd-list', h('div', 'empty', t('w.loading')));
    if (lineCount > 1) { list.classList.add('wrap'); list.style.setProperty('--fl', lineCount); }
    const sub = h('span', 'w-sub', '');
    box.style.setProperty('--c', '#f59e0b');
    if (o.title !== '') box.append(h('div', 'w-title', o.title || tp('News'), sub));
    box.append(list);
    let data = null, lastKey = '', busy = null;
    const open = async (it) => {
      if (!it.openable || busy) return;
      // this widget's own option, not just whether some widget allows it (the agent checks the latter)
      if (o.open !== true || !data?.canOpen) { toast(t('w.feeds.openOff'), 'err'); return; }
      haptic();
      busy = it.id;
      // one deadline for the request and its body, so a stalled answer can't leave the widget refusing taps
      const ctl = new AbortController();
      const timer = setTimeout(() => ctl.abort(), 8000);
      try {
        const r = await fetch(`${API}/feeds/open?id=${encodeURIComponent(it.id)}`, { method: 'POST', cache: 'no-store', headers: PANEL_HEADERS, signal: ctl.signal });
        const j = await r.json().catch(() => ({}));
        if (r.ok) { toast(t('w.feeds.opening'), 'ok'); markFeedRead(it.id); lastKey = ''; render(); }
        else toast(j.error || t('w.feeds.openFailed'), 'err');
      } catch (_) { toast(t('panel.pcNoAnswer'), 'err'); }
      finally { clearTimeout(timer); busy = null; }
    };
    const render = () => {
      const items = (data?.items || []).filter((i) => {
        if (only && i.source.toLowerCase() !== only) return false;
        if (onlyCat && (i.category || '').toLowerCase() !== onlyCat) return false;
        return true;
      }).slice(0, FEEDS_SHOWN);
      const canOpen = o.open === true && !!data?.canOpen;
      const read = feedsRead();
      const key = JSON.stringify([!!data, canOpen, items.map((i) => i.id + (read.has(i.id) ? '.' : '')), data?.errors, Math.floor(Date.now() / 60_000)]);
      if (key === lastKey) return;
      lastKey = key;
      const err = (data?.errors || []).filter((e) => !only || e.toLowerCase().startsWith(only + ':'));
      sub.replaceChildren(...(err.length ? [icon('warn')] : []));
      sub.title = err.join('\n');
      if (!data) return;
      if (!items.length) {
        const filterName = o.category && o.feed ? `${o.category} · ${o.feed}` : (o.category || o.feed);
        list.replaceChildren(h('div', 'empty', err.length ? err[0] : data.updated && (data.items || []).length ? t('w.feeds.noneFrom', { name: filterName }) : t('w.feeds.addInSettings')));
        return;
      }
      // the list is rebuilt every minute (the ages): keep where it was scrolled to
      const top = list.scrollTop;
      list.replaceChildren(...items.map((it) => {
        const meta = [showSource ? it.source : '', showTime && it.published ? ago(it.published) : ''].filter(Boolean).join(' · ');
        const link = it.openable && canOpen;
        const row = h('div', 'fd-i' + (link ? ' link' + (read.has(it.id) ? ' read' : '') : ''), h('div', 'fd-t', it.title), meta ? h('div', 'fd-m', meta) : null);
        row.onclick = () => open(it);
        return row;
      }));
      list.scrollTop = top;
    };
    const load = every(60_000, async () => {
      try { data = await api('/feeds', 'GET', 5000); lastKey = ''; render(); }
      catch (_) { if (!data) list.replaceChildren(h('div', 'empty', t('w.offline'))); return false; }
    });
    return { update() { load(); render(); } };
  },
};

const stockText = source => I18n?.tc(source) ?? source;
const quotePercent = n => (n > 0 ? '+' : '') + (n || 0).toFixed(2) + '%';
const stockName = q => ((I18n?.getLang?.() || 'en').startsWith('zh') ? q.name : q.englishName || q.name) || q.code;
