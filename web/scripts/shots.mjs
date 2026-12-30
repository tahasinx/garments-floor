// Takes the landing page's pictures from the running app: node shots.mjs http://localhost:5080
import { chromium } from '@playwright/test';
const base = process.argv[2];
const browser = await chromium.launch({ executablePath: process.env.CHROME_PATH || undefined, args: ['--no-proxy-server'] });
for (const lang of ['en', 'bn']) for (const mode of ['light', 'dark']) {
  const context = await browser.newContext({ viewport: { width: 1360, height: 850 }, colorScheme: mode, deviceScaleFactor: 1.5 });
  await context.addInitScript((l) => localStorage.setItem('lang', l), lang);
  const page = await context.newPage();
  await page.goto(`${base}/login`);
  await page.locator('.jobs button').first().click();
  await page.waitForURL(/dashboard/);
  for (const name of ['floor', 'dashboard', 'planning']) {
    await page.goto(`${base}/${name}`);
    await page.locator(name === 'floor' ? '.strip' : name === 'planning' ? '.job' : '.cols').first().waitFor();
    await page.waitForTimeout(600);
    await page.screenshot({ path: `/tmp/${name}-${lang}-${mode}.png` });
  }
  await context.close();
}
await browser.close();
