const { test, expect } = require('@playwright/test');

async function layout(page, widgets) {
  await page.goto('/panel/style.css');
  await page.evaluate((widgets) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, pages: [{ id: 'test', title: 'Test', enabled: true, widgets }], shortcuts: [] }));
  }, widgets);
  await page.goto('/panel/');
  await expect(page.locator('.w').first()).toBeVisible();
}
const widget = (type, options = {}) => ({ id: 'test', type, x: 0, y: 0, w: 12, h: 6, options });

// The pointer: about 1:1 for slow, precise moves and up to 5x for a flick (the agent places it absolutely, so Windows'
// own pointer speed doesn't stack on top); it follows the finger from 2 px, a tap takes back what it moved, and a tap in
// the lower-right corner is a right click.
async function open(browser, baseURL, options = {}) {
  const ctx = await browser.newContext({ baseURL, viewport: { width: 780, height: 360 } });
  await ctx.addInitScript(() => {
    window.__phoneboxKey = 'pb-key-test';
    window.__tp = [];
    window.Android = {
      battery: () => '{}', version: () => 'test', haptic() {}, buzz() {}, setBrightness() {}, setVolumeKeys() {}, is24Hour: () => true,
      transport: () => 'usb', pcs: () => '[]',
      trackpad: (key, type, dx, dy) => { if (key === 'pb-key-test') window.__tp.push({ type, dx, dy }); },
    };
  });
  const page = await ctx.newPage();
  const errors = [];
  page.on('pageerror', (e) => errors.push(String(e)));
  await layout(page, [widget('trackpad', { control: true, scrollBar: 'none', ...options })]);
  await expect(page.locator('.deck-trackpad')).not.toHaveClass(/is-disabled/);
  return { ctx, page, errors };
}

// one finger from (x, y), moving by (dx, dy) in `steps` frames of 16 ms, then lifting
const stroke = (page, x, y, dx, dy, steps) => page.evaluate(async ([x, y, dx, dy, steps]) => {
  const pad = document.querySelector('.deck-trackpad');
  const fire = (type, px, py) => pad.dispatchEvent(new PointerEvent(type, { pointerId: 7, pointerType: 'touch', clientX: px, clientY: py, bubbles: true, cancelable: true }));
  fire('pointerdown', x, y);
  for (let k = 1; k <= steps; k++) { await new Promise((r) => setTimeout(r, 16)); fire('pointermove', x + (dx * k) / steps, y + (dy * k) / steps); }
  await new Promise((r) => setTimeout(r, 16));
  fire('pointerup', x + dx, y + dy);
  await new Promise((r) => setTimeout(r, 80)); // the last frame's move goes out
}, [x, y, dx, dy, steps]);
const sent = (page) => page.evaluate(() => window.__tp.splice(0));
const moved = (events) => events.filter((e) => e.type === 'move').reduce((sum, e) => sum + e.dx, 0);

test('a slow move is precise and a quick flick goes far', async ({ browser, baseURL }) => {
  const { ctx, page, errors } = await open(browser, baseURL);
  await stroke(page, 150, 160, 120, 0, 40); // 120 px in 640 ms
  const slow = moved(await sent(page));
  await stroke(page, 150, 160, 120, 0, 4); // 120 px in 64 ms
  const fast = moved(await sent(page));
  expect(slow, 'EXPECTED: close to the finger | ACTUAL: ' + slow).toBeGreaterThanOrEqual(115);
  expect(slow).toBeLessThanOrEqual(200);
  expect(fast, `EXPECTED: a flick well past the slow move | ACTUAL: slow ${slow}, fast ${fast}`).toBeGreaterThan(slow * 2);
  expect(errors).toEqual([]);
  await ctx.close();
});

test('a small correction moves the pointer at once', async ({ browser, baseURL }) => {
  const { ctx, page, errors } = await open(browser, baseURL);
  // a 4 px nudge held longer than a tap (400 ms): under the old 6 px wait this sent nothing at all
  await stroke(page, 200, 160, 0, 4, 25);
  const events = await sent(page);
  expect(events.filter((e) => e.type === 'move').reduce((s, e) => s + e.dy, 0)).toBeGreaterThanOrEqual(3);
  expect(events.some((e) => e.type === 'click')).toBe(false);
  expect(errors).toEqual([]);
  await ctx.close();
});

test('a tap that wobbled clicks where the pointer was', async ({ browser, baseURL }) => {
  const { ctx, page, errors } = await open(browser, baseURL);
  await stroke(page, 200, 160, 4, 3, 3); // a tap with a little wobble (5 px, under a drag)
  const events = await sent(page);
  expect(events.at(-1).type).toBe('click');
  expect(Math.abs(moved(events)), 'EXPECTED: the wobble taken back | ACTUAL: ' + JSON.stringify(events)).toBeLessThanOrEqual(1);
  expect(errors).toEqual([]);
  await ctx.close();
});

test('a tap in the lower-right corner is a right click, and the corner can be turned off', async ({ browser, baseURL }) => {
  let { ctx, page, errors } = await open(browser, baseURL);
  const corner = await page.locator('.deck-trackpad-rzone').boundingBox();
  expect(corner).not.toBeNull();
  await stroke(page, corner.x + corner.width - 12, corner.y + corner.height - 12, 0, 0, 1);
  expect((await sent(page)).map((e) => e.type)).toEqual(['rightClick']);
  await stroke(page, 120, 80, 0, 0, 1); // elsewhere: a click
  expect((await sent(page)).map((e) => e.type)).toEqual(['click']);
  expect(errors).toEqual([]);
  await ctx.close();

  ({ ctx, page, errors } = await open(browser, baseURL, { rightClickZone: false }));
  await expect(page.locator('.deck-trackpad-rzone')).toHaveCount(0);
  const pad = await page.locator('.deck-trackpad').boundingBox();
  await stroke(page, pad.x + pad.width - 12, pad.y + pad.height - 12, 0, 0, 1);
  expect((await sent(page)).map((e) => e.type)).toEqual(['click']);
  expect(errors).toEqual([]);
  await ctx.close();
});
