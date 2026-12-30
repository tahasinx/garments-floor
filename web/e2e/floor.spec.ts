import { expect, test, type Page } from '@playwright/test';

const enter = async (page: Page, role: string) => {
  await page.goto('/login');
  await page.getByRole('button', { name: role, exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Dashboard' })).toBeVisible();
};

test('a wrong password is explained', async ({ page }) => {
  await page.goto('/');
  await page.getByRole('link', { name: 'Open the demo' }).first().click();
  await page.getByLabel('Email').fill('manager@garments.demo');
  await page.getByLabel('Password').fill('wrong');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByText('The email or password is not right.')).toBeVisible();
});

test('a new order is planned, cut, and ticketed', async ({ page }) => {
  await enter(page, 'Production manager');
  await page.goto('/orders/new');
  await page.getByLabel('Order number').fill('T-1');
  await page.getByLabel('Buyer').fill('Test buyer');
  await page.getByLabel('Ship date').fill('2099-01-01');
  await page.getByLabel('Colour in English').fill('Red');
  await page.getByLabel('M', { exact: true }).fill('60');
  await page.getByLabel('L', { exact: true }).fill('30');
  await page.getByRole('button', { name: 'Create order' }).click();
  await expect(page.getByRole('heading', { name: 'T-1' })).toBeVisible();

  await page.getByLabel('Most plies in a lay').fill('30');
  await page.getByRole('button', { name: 'Plan the lays' }).click();
  await expect(page.getByText('30 plies, 90 pieces')).toBeVisible();
  await page.getByRole('button', { name: 'Cut this lay' }).click();
  await page.getByLabel('Roll', { exact: true }).fill('R77');
  await page.getByLabel('Plies', { exact: true }).fill('29');
  await page.getByRole('button', { name: 'Cut and make tickets' }).click();
  await expect(page.getByText('The lay has 30 plies, but the rolls add up to 29.')).toBeVisible();
  await page.getByLabel('Plies', { exact: true }).fill('30');
  await page.getByRole('button', { name: 'Cut and make tickets' }).click();
  await page.getByRole('link', { name: 'Tickets: 6' }).click();
  await expect(page.locator('.tickets img')).toHaveCount(6);

  // Its line is sewing something else, so the first scan must be turned away.
  await page.locator('.tickets a').first().click();
  await page.getByLabel('Operator card').fill('E101');
  await page.getByRole('button', { name: 'Save scan' }).click();
  await expect(page.getByText(/belongs to order T-1/)).toBeVisible();
});

test('a scan and a stop on one screen appear on another without reloading', async ({ browser }) => {
  const wall = await (await browser.newContext()).newPage();
  const desk = await (await browser.newContext()).newPage();
  await enter(wall, 'Accounts');
  await wall.getByRole('link', { name: 'Sewing floor' }).click();
  await expect(wall.getByText('Live')).toBeVisible();
  await enter(desk, 'Line supervisor');

  // Any bundle that is on line 1 and still has a step to go.
  const code = await desk.evaluate(async () => {
    for (let i = 230; i < 340; i++) {
      const b = await (await fetch(`/api/bundles/B${String(i).padStart(6, '0')}`)).json();
      if (b.line?.en === 'Line 1' && !b.complete) return b.code as string;
    }
    return '';
  });
  await desk.goto(`/scan/${code}`);
  const strip = wall.locator('.line').first().locator('.strip');
  const before = await strip.innerText();
  await desk.getByLabel('Operator card').fill('E105');
  await desk.getByRole('button', { name: 'Save scan' }).click();
  await expect(desk.getByText(/Scan saved/)).toBeVisible();
  await expect.poll(() => strip.innerText()).not.toBe(before);

  await desk.goto('/lines/1');
  await desk.getByRole('button', { name: 'Stop the line' }).click();
  await desk.getByRole('button', { name: 'Power cut' }).click();
  await expect(wall.getByText(/Power cut, Stopped/)).toBeVisible();
  await desk.getByRole('button', { name: 'Start the line again' }).click();
  await expect(wall.getByText(/Power cut, Stopped/)).toBeHidden();
});

test('a fault is recorded against whoever sewed it and then repaired', async ({ page }) => {
  await enter(page, 'Quality inspector');
  await page.goto('/quality');
  await page.getByLabel('Bundle ticket').fill('b000003');
  await page.getByRole('button', { name: 'Open bundle' }).click();
  await page.getByRole('button', { name: 'Record fault' }).click();
  await expect(page.getByText(/Recorded against \w+ \w+\./)).toBeVisible();
  const row = page.getByRole('listitem').filter({ hasText: 'B000003' });
  await row.getByRole('button', { name: 'Repaired' }).click();
  await expect(row).toHaveCount(0);
});

test('pay is hidden from the floor, and Bangla uses Bangla digits', async ({ page }) => {
  await enter(page, 'Line supervisor');
  await expect(page.getByRole('link', { name: 'Pay' })).toHaveCount(0);
  await page.goto('/pay');
  await expect(page).toHaveURL(/dashboard/);
  await page.goto('/floor');
  await page.getByRole('button', { name: 'বাংলা' }).click();
  await expect(page.getByRole('heading', { name: 'সেলাই ফ্লোর' })).toBeVisible();
  await expect(page.locator('.made b').first()).toHaveText(/^[০-৯,]+$/);
});

test('search opens a bundle from the keyboard', async ({ page }) => {
  await enter(page, 'Quality inspector');
  await page.keyboard.press('Control+k');
  await page.getByRole('textbox', { name: 'Search' }).fill('b000200');
  await expect(page.locator('.hits').getByText('B000200')).toBeVisible();
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(/scan\/B000200/);
});
