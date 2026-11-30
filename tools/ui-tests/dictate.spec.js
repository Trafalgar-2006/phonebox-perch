const { test, expect } = require('@playwright/test');

// Dictation: the Android bridge recognizes speech (faked here), the widget sends the text to the agent (the demo).
// The fake has to be there before main.js builds the bridge, so it comes from an init script.
async function layout(page, options, { app = true } = {}) {
  if (app) {
    await page.addInitScript(() => {
      window.__listen = [];
      window.__cancelled = [];
      let next = 0;
      window.Android = {
        canListen: () => true,
        listen: (key, lang, offline) => {
          const id = ++next;
          window.__listen.push({ lang, offline });
          if (window.__hold) return id; // a session that keeps listening until it is cancelled
          setTimeout(() => window.onAndroidSpeech('ready', '', id), 10);
          setTimeout(() => window.onAndroidSpeech('partial', 'hello', id), 30);
          setTimeout(() => window.onAndroidSpeech('final', 'hello world', id), 60);
          return id;
        },
        stopListening: () => {},
        cancelListening: (key, id) => { window.__cancelled.push(id); setTimeout(() => window.onAndroidSpeech('error', 'cancelled', id), 5); },
      };
    });
  }
  await page.goto('/panel/');
  await page.evaluate((options) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [],
      pages: [{ id: 'test', title: 'Test', enabled: true, widgets: [{ id: 'dc', type: 'dictate', x: 0, y: 0, w: 12, h: 6, options }] }] }));
  }, options);
  await page.reload();
  await expect(page.locator('.w.dc')).toBeVisible();
  await page.evaluate(() => {
    window.__posts = [];
    const demo = window.fetch;
    window.fetch = (url, init) => {
      if (init && init.method === 'POST' && String(url).includes('/dictate')) window.__posts.push([String(url).replace(/^.*\/agent\/api/, ''), init.body ?? null]);
      return demo(url, init);
    };
  });
}

test('dictation sends what the phone heard for its own widget', async ({ page }) => {
  const errors = []; page.on('pageerror', (e) => errors.push(String(e)));
  await layout(page, { control: true, language: 'tr-TR' });
  await page.locator('.dc-mic').click();
  await expect(page.locator('.dc-text')).toHaveText('hello world');
  // in the query, no body: the app's transport doesn't carry request bodies
  await expect.poll(() => page.evaluate(() => window.__posts)).toEqual([['/dictate?widget=test%2Fdc&text=hello%20world', null]]);
  await expect(page.locator('.dc-note')).toHaveText('Typed on the computer');
  expect(await page.evaluate(() => window.__listen)).toEqual([{ lang: 'tr-TR', offline: false }]);
  expect(errors).toEqual([]);
});

test('dictation without its switch keeps the text on the phone', async ({ page }) => {
  await layout(page, {});
  await expect(page.locator('.dc-note')).toContainText('Type the text on the computer');
  await page.locator('.dc-mic').click();
  await expect(page.locator('.dc-text')).toHaveText('hello world');
  expect(await page.evaluate(() => window.__posts)).toEqual([]);
});

test('a session from another widget never answers or ends this one', async ({ page }) => {
  await layout(page, { control: true });
  await page.evaluate(() => { window.__hold = true; });
  await page.locator('.dc-mic').click();
  await expect(page.locator('.dc-mic')).toHaveClass(/on/);
  // events for an id this widget didn't start (another widget's session) are ignored
  await page.evaluate(() => { window.onAndroidSpeech('final', 'not mine', 99); window.onAndroidSpeech('error', 'cancelled', 99); });
  await expect(page.locator('.dc-mic')).toHaveClass(/on/);
  await expect(page.locator('.dc-text')).toHaveText('');
  expect(await page.evaluate(() => window.__posts)).toEqual([]);
});

test('a dictation too long to type whole is not sent cut short', async ({ page }) => {
  await page.addInitScript(() => { window.__long = 'x'.repeat(1200); });
  await layout(page, { control: true });
  await page.evaluate(() => {
    window.__hold = true; // no default events: only the long final below
    const listen = window.Android.listen;
    window.Android.listen = (key, lang, offline) => { const id = listen(key, lang, offline); setTimeout(() => window.onAndroidSpeech('final', window.__long, id), 80); return id; };
  });
  await page.locator('.dc-mic').click();
  await expect(page.locator('.dc-note')).toContainText('too long');
  expect(await page.evaluate(() => window.__posts)).toEqual([]);
});

test('dictation in a browser or an older app says to update', async ({ page }) => {
  await layout(page, { control: true }, { app: false });
  await expect(page.locator('.dc-note')).toHaveText('Update the Perch app to dictate');
});

// The keyboard: what the phone's keyboard writes is typed on the computer as it is written. Each change of the field goes
// out as Backspaces for what it lost and the text it gained; replaying them gives what the computer's app holds.
const onComputer = (page) => page.evaluate(() => {
  const text = [];
  for (const [url] of window.__posts) {
    const q = new URLSearchParams(url.split('?')[1]);
    if (q.has('back')) { text.splice(text.length - Number(q.get('back'))); text.push(...Array.from(q.get('typed') || '')); }
    if (q.has('key')) text.push(`[${q.get('key')}]`);
  }
  return text.join('');
});

test('the keyboard types as the field changes, autocorrect and edits included', async ({ page }) => {
  const errors = []; page.on('pageerror', (e) => errors.push(String(e)));
  await layout(page, { control: true, keyboard: true });
  const field = page.locator('.kb-field');
  await field.pressSequentially('helo');
  // the keyboard's autocorrect replaces the word as the space goes in
  await field.evaluate((f) => { f.value = 'hello '; f.dispatchEvent(new Event('input', { bubbles: true })); });
  await field.pressSequentially('world  ok');
  await expect.poll(() => onComputer(page)).toBe('hello world  ok'); // spaces as written, none added
  // an edit in the middle (the caret moved in the field) retypes what follows it
  await field.evaluate((f) => { f.value = 'hello there world  ok'; f.dispatchEvent(new Event('input', { bubbles: true })); });
  await expect.poll(() => onComputer(page)).toBe('hello there world  ok');
  // Enter presses Enter after the text and starts the field afresh
  await field.press('Enter');
  await expect.poll(() => onComputer(page)).toBe('hello there world  ok[enter]');
  await expect(field).toHaveValue('');
  // nothing went out as dictation: no trailing space, no text= request
  expect(await page.evaluate(() => window.__posts.filter(([u]) => u.includes('text=')).length)).toBe(0);
  expect(errors).toEqual([]);
});

test('the keyboard row presses keys, and Ctrl / Alt / Shift / Win hold for the next one', async ({ page }) => {
  await layout(page, { control: true, keyboard: true });
  const field = page.locator('.kb-field');
  const key = (name) => page.locator(`.kb-key[aria-label="${name}"]`);
  await field.pressSequentially('ab');
  await key('left').click();
  await key('ctrl').click();
  await expect(key('ctrl')).toHaveClass(/on/);
  await field.pressSequentially('c'); // a letter with Ctrl held is Ctrl + C, not a "c"
  await expect(key('ctrl')).not.toHaveClass(/on/);
  await key('shift').click();
  await key('tab').click();
  await field.press('Backspace'); // the field is empty: Backspace erases on the computer
  await field.press('Control+v'); // a hardware keyboard's own Ctrl
  await expect.poll(() => onComputer(page)).toBe('ab[left][ctrl+c][shift+tab][backspace][ctrl+v]');
  await expect(field).toHaveValue('');
});

test('a click on the trackpad starts the keyboard afresh, so its later edits never reach other text', async ({ page }) => {
  await layout(page, { control: true, keyboard: true });
  const field = page.locator('.kb-field');
  await field.pressSequentially('abc');
  await expect.poll(() => onComputer(page)).toBe('abc');
  await page.evaluate(() => document.dispatchEvent(new Event('pb:pointer')));
  await expect(field).toHaveValue('');
  await field.pressSequentially('d');
  await field.press('Backspace'); // erases the "d" only: the field had nothing else
  await expect.poll(() => page.evaluate(() => window.__posts.at(-1)?.[0])).toContain('back=1');
  await expect.poll(() => onComputer(page)).toBe('abc');
});

test('the keyboard without its switch types nothing', async ({ page }) => {
  await layout(page, { keyboard: true });
  await expect(page.locator('.kb-field')).toBeDisabled();
  await expect(page.locator('.kb-key').first()).toBeDisabled();
  await expect(page.locator('.kb-field')).toHaveAttribute('placeholder', /Type the text on the computer/);
  expect(await page.evaluate(() => window.__posts)).toEqual([]);
});

test('the shortcut chips press their keys and a snippet types its text', async ({ page }) => {
  const errors = []; page.on('pageerror', (e) => errors.push(String(e)));
  await layout(page, { control: true, keyboard: true, snippets: ['Thanks!=Thanks, talk soon.', 'ok'] });
  const chip = (label) => page.locator('.kb-chip', { hasText: label });
  // the default shortcuts
  await expect(page.locator('.kb-chip:not(.snip)')).toHaveText(['Copy', 'Paste', 'Undo', 'Snip', 'Alt+Tab']);
  const field = page.locator('.kb-field');
  await field.pressSequentially('hi ');
  await chip('Thanks!').click(); // after what the field holds, then the field starts afresh
  await chip('Copy').click();
  await chip('Snip').click();
  await chip('Alt+Tab').click();
  await chip('ok').click(); // a plain line is its own label
  await expect.poll(() => onComputer(page)).toBe('hi Thanks, talk soon.[ctrl+c][win+shift+s][alt+tab]ok');
  await expect(field).toHaveValue('');
  expect(errors).toEqual([]);
});

test('own shortcut chips replace the defaults, and without the switch they do nothing', async ({ page }) => {
  await layout(page, { keyboard: true, shortcuts: ['Save=ctrl+s'] });
  await expect(page.locator('.kb-chip')).toHaveText(['Save']);
  await expect(page.locator('.kb-chip')).toBeDisabled();
});
