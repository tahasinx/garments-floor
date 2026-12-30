import { expect, test, type Page } from '@playwright/test';

const enter = async (page: Page, role: string) => {
  await page.goto('/login');
  await page.getByRole('button', { name: role, exact: true }).click();
  await expect(page).toHaveURL(role === 'Buyer' ? /portal/ : /dashboard/);
};
const openBundles = (page: Page, line: number) => page.evaluate(async (id) => (await (await fetch(`/api/lines/${id}/offline`)).json()).bundles.filter((b: { lineId: number | null; steps: { waiting: number }[] }) => b.lineId === null && b.steps[0]!.waiting > 0).map((b: { code: string }) => b.code) as string[], line);

test('scanning goes on without a network, survives a reload and is sent once', async ({ page, context }) => {
  await enter(page, 'Line supervisor');
  const [code] = (await openBundles(page, 1)).slice(-1);
  await page.goto('/scan');
  await page.getByLabel('Keep this line ready').selectOption({ label: 'Line 1' });
  await expect(page.getByText(/bundles are on this device/)).toBeVisible();
  await page.evaluate(() => navigator.serviceWorker.ready);

  await context.setOffline(true);
  await page.getByLabel('Bundle ticket').fill(code!);
  await page.getByRole('button', { name: 'Open bundle' }).click();
  await page.getByLabel('Operator card').fill('E101');
  await page.getByRole('button', { name: 'Save scan' }).click();
  await expect(page.getByText(/Kept on this device/)).toBeVisible();
  // The next step is open already, so the bundle can go on down the line.
  await page.getByLabel('Operator card').fill('E103');
  await page.getByRole('button', { name: 'Save scan' }).click();
  await expect(page.getByText('2 scans waiting to be sent')).toBeVisible();

  await page.reload();
  await expect(page.getByText('2 scans waiting to be sent')).toBeVisible();
  await expect(page.getByText(/Make placket/).first()).toBeVisible();

  await context.setOffline(false);
  await expect(page.getByText('2 scans waiting to be sent')).toBeHidden({ timeout: 20_000 });
  const steps = await page.evaluate(async (c) => (await (await fetch(`/api/bundles/${c}`)).json()).steps.map((s: { good: number }) => s.good) as number[], code);
  expect(steps[0]).toBeGreaterThan(0);
  expect(steps[1]).toBe(steps[0]);
  expect(steps[2]).toBe(0);
});

test('a scan that turns out wrong is handed back with the reason', async ({ page, context, browser }) => {
  await enter(page, 'Line supervisor');
  const code = (await openBundles(page, 1)).at(-2)!;
  await page.goto('/scan');
  await page.getByLabel('Keep this line ready').selectOption({ label: 'Line 1' });
  await expect(page.getByText(/bundles are on this device/)).toBeVisible();
  await page.goto(`/scan/${code}`);
  await expect(page.getByLabel('Operator card')).toBeVisible();
  await context.setOffline(true);
  await page.getByLabel('Operator card').fill('E101');
  await page.getByRole('button', { name: 'Save scan' }).click();
  await expect(page.getByText(/Kept on this device/)).toBeVisible();
  // Meanwhile somebody else scans the same work with a working network.
  const other = await (await browser.newContext()).newPage();
  await enter(other, 'Production manager');
  await other.goto(`/scan/${code}`);
  await other.getByLabel('Operator card').fill('E102');
  await other.getByRole('button', { name: 'Save scan' }).click();
  await expect(other.getByText(/Scan saved/)).toBeVisible();
  await context.setOffline(false);
  await expect(page.getByRole('heading', { name: 'Not accepted' })).toBeVisible({ timeout: 20_000 });
  await expect(page.getByText(/Only 0 pieces are waiting/)).toBeVisible();
  await page.getByRole('button', { name: 'Remove' }).click();
  await expect(page.getByRole('heading', { name: 'Not accepted' })).toBeHidden();
});

test('an order is dragged to a line, its date changes, and the plan is saved', async ({ page }) => {
  await enter(page, 'Production manager');
  await page.goto('/planning');
  const row = page.getByRole('row').filter({ hasText: 'NV-4502' });
  await expect(row.getByText('1,400 pieces have no line')).toBeVisible();
  const chip = page.locator('.chip').filter({ hasText: 'NV-4502' });
  await chip.scrollIntoViewIfNeeded();
  const from = (await chip.boundingBox())!;
  const to = (await page.locator('[data-line="3"] .plan-track').boundingBox())!;
  await page.mouse.move(from.x + 40, from.y + 20);
  await page.mouse.down();
  await page.mouse.move(to.x + 200, to.y + 30, { steps: 8 });
  await page.mouse.up();
  await expect(page.getByText('This plan is not saved yet.')).toBeVisible();
  await expect(page.locator('[data-line="3"]').getByText('NV-4502')).toBeVisible();
  await expect(row.getByText('was –')).toBeVisible();
  await page.getByRole('button', { name: 'Save the plan' }).click();
  await expect(page.getByText('The plan is saved.')).toBeVisible();
  await page.reload();
  await expect(page.locator('[data-line="3"]').getByText('NV-4502')).toBeVisible();
});

test('the same move works without a mouse and can be discarded', async ({ page }) => {
  await enter(page, 'Production manager');
  await page.goto('/planning');
  await page.locator('[data-line="2"] [data-order="5"]').press('Enter');
  await page.getByLabel('Line', { exact: true }).selectOption({ label: 'Line 1' });
  await page.getByRole('button', { name: 'Apply' }).click();
  await expect(page.locator('[data-line="1"]').getByText('LM-2110')).toBeVisible();
  await page.getByRole('button', { name: 'Discard' }).click();
  await expect(page.locator('[data-line="2"]').getByText('LM-2110')).toBeVisible();
});

test('an alert is taken on, and its rule can be changed', async ({ page }) => {
  await enter(page, 'Production manager');
  await page.getByRole('link', { name: /new alerts/ }).click();
  const alert = page.getByRole('listitem').filter({ hasText: 'Line 3 has been standing' });
  await alert.getByRole('button', { name: 'I am on it' }).click();
  await expect(alert.getByText(/Farhana Akter is on it/)).toBeVisible();
  const rule = page.getByRole('listitem').filter({ hasText: 'pieces wait at one step' });
  await rule.getByLabel('Limit').fill('5000');
  await rule.getByRole('button', { name: 'Save' }).click();
  await expect(rule.getByText('Rule saved.')).toBeVisible();
  await expect(page.locator('.alerts').getByText(/pieces are piling up/)).toHaveCount(0, { timeout: 15_000 });
});

test('better seats are suggested and taken over', async ({ page }) => {
  await enter(page, 'Line supervisor');
  await page.goto('/lines/2');
  await page.getByRole('button', { name: 'Suggest moves' }).click();
  await expect(page.getByText(/pieces an hour at the slowest step/)).toBeVisible();
  await page.getByRole('button', { name: 'Seat them this way' }).click();
  await expect(page.getByText('The new seats are saved.')).toBeVisible();
});

test('a breakdown is put on a machine, and service is recorded', async ({ page }) => {
  await enter(page, 'Line supervisor');
  await page.goto('/lines/2');
  await page.getByRole('button', { name: 'Stop the line' }).click();
  await page.getByRole('button', { name: 'Machine breakdown' }).click();
  await page.locator('.choices.three button').first().click();
  await expect(page.locator('.head').getByText(/Machine breakdown M\d+/)).toBeVisible();
  await page.getByRole('button', { name: 'Start the line again' }).click();
  await page.goto('/machines');
  const row = page.getByRole('row').filter({ hasText: 'Keeps failing' });
  const code = await row.locator('b').first().innerText();
  await row.getByRole('button', { name: 'Record service' }).click();
  await page.getByLabel('What was done?').fill('New hook, timing set');
  await page.getByRole('dialog').getByRole('button', { name: 'Record service' }).click();
  await expect(page.getByRole('row').filter({ hasText: code }).getByText('Good')).toBeVisible();
});

test('a buyer sees their own orders and is kept out of the factory', async ({ page }) => {
  await enter(page, 'Buyer');
  await expect(page.getByRole('link', { name: 'NV-4471' })).toBeVisible();
  await expect(page.getByText('LM-2093')).toHaveCount(0);
  await page.getByRole('link', { name: 'NV-4471' }).click();
  await expect(page.getByRole('heading', { name: 'Inspection reports' })).toBeVisible();
  await expect(page.getByText('found 3, accepted up to 5')).toBeVisible();
  await page.goto('/floor');
  await expect(page).toHaveURL(/portal/);
});

test('a manager adds a line, a person and a style, and the activity list names them', async ({ page }) => {
  await enter(page, 'Production manager');
  await page.goto('/settings/lines');
  await page.getByRole('button', { name: 'Add', exact: true }).click();
  await page.getByLabel('Name in English').fill('Line 4');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByRole('cell', { name: 'Line 4' })).toBeVisible();

  await page.getByRole('link', { name: 'Operators', exact: true }).click();
  await page.getByRole('button', { name: 'Add', exact: true }).click();
  await page.getByLabel('Card number').fill('Z1');
  await page.getByLabel('Name in English').fill('Zed Zaman');
  await page.getByLabel('Line', { exact: true }).selectOption({ label: 'Line 4' });
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByRole('row').filter({ hasText: 'Zed Zaman' }).getByText('Line 4')).toBeVisible();

  await page.getByRole('link', { name: 'Styles', exact: true }).click();
  await page.getByRole('button', { name: 'Add', exact: true }).click();
  await page.getByLabel('Style code').fill('zz-1');
  await page.getByLabel('Name in English').first().fill('Apron');
  await page.getByLabel('Name in English').nth(1).fill('Hem all round');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByRole('row').filter({ hasText: 'ZZ-1' }).getByText('Steps: 1, 1 min')).toBeVisible();

  await page.goto('/activity');
  await expect(page.getByRole('row').filter({ hasText: 'Added operator Z1, Zed Zaman' }).getByText('Farhana Akter')).toBeVisible();
});
