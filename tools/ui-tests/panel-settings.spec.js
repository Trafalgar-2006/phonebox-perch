// The tablet's Settings sheet (overview › Settings): standby colour kept on the tablet, page order and shown pages saved
// on the computer (the demo plays the agent's /api/panel/settings).
const { test, expect } = require('@playwright/test');

const note = (id) => ({ id, title: id.toUpperCase(), widgets: [{ id: 'n', type: 'note', x: 0, y: 0, w: 6, h: 4, options: { text: id } }] });

test('Settings: standby colour, page order and a hidden page', async ({ page }) => {
  const errors = [];
  page.on('pageerror', (e) => errors.push(e.message));
  await page.goto('/panel/style.css');
  await page.evaluate((pages) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, rules: [], shortcuts: [], display: { idleReturnSec: 0 }, pages }));
  }, [note('a'), note('b'), note('c')]);
  await page.goto('/panel/');
  await expect(page.locator('.w-note').first()).toBeVisible();

  await page.keyboard.press('o');
  await page.locator('#ovSet').click();
  const sheet = page.locator('#setSheet');
  await expect(sheet).toBeVisible();

  await sheet.getByRole('button', { name: 'White' }).click();
  await expect(page.locator('body')).toHaveClass(/sb-white/);

  const names = () => sheet.locator('.set-page b').allTextContents();
  await expect.poll(names).toEqual(['A', 'B', 'C']);
  await sheet.getByRole('button', { name: 'Move B up' }).click();
  await expect.poll(names).toEqual(['B', 'A', 'C']);

  await sheet.getByRole('switch', { name: 'Show C' }).click();
  await expect(sheet.locator('.set-page.off b')).toHaveText('C');
  const saved = await page.evaluate(() => JSON.parse(localStorage.getItem('pb-demo-config')).pages.map((p) => `${p.id}:${p.enabled !== false}`));
  expect(saved).toEqual(['b:true', 'a:true', 'c:false']);

  await sheet.getByRole('button', { name: 'Done' }).click();
  await expect(sheet).toBeHidden();
  expect(errors).toEqual([]);
});
