const { test, expect } = require('@playwright/test');

// #879: the computer chooses which output Listen to PC audio captures. The system default is "", and a saved output
// that is not connected stays selected instead of silently turning into another one.
async function open(page, controls) {
  await page.goto('/panel/style.css');
  await page.evaluate((controls) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [], display: { idleReturnSec: 0 },
      controls, pages: [{ id: 'p', title: 'P', widgets: [] }] }));
  }, controls);
  await page.setViewportSize({ width: 1280, height: 1000 });
  await page.goto('/settings/#general');
  return page.locator('#controlSettings').getByRole('combobox', { name: 'Output to listen to', exact: true });
}

test('the output to listen to defaults to the system output and lists the computer outputs', async ({ page }) => {
  const select = await open(page, { actions: [], profiles: [] });
  await expect(select).toHaveValue('');
  await expect(select.locator('option').first()).toHaveText('System default output');
  await expect.poll(() => select.locator('option').count()).toBeGreaterThan(1);
  const chosen = await select.locator('option').nth(1).getAttribute('value');
  await select.selectOption(chosen);
  await expect(select).toHaveValue(chosen);
});

test('a saved output that is not connected stays selected', async ({ page }) => {
  const select = await open(page, { actions: [], profiles: [], listenDevice: 'unplugged-cable' });
  await expect.poll(() => select.locator('option').count()).toBeGreaterThan(2);
  await expect(select).toHaveValue('unplugged-cable');
  await expect(select.locator('option:checked')).toHaveText('unplugged-cable (not connected)');
});

