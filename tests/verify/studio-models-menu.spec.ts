import { test, expect, type Page } from '@playwright/test';
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';
import * as fs from 'fs';
import * as path from 'path';
import { cutWords, openSession, settle } from './steps';

// REQ-UI-213 (the owner's test of 1 January 2027): the page with the models could only be found behind the name at the top right. "Models" in the studio
// menu opens the same page, one click leads back, and the second menu keeps its own entry.
const SHOTS = path.resolve('tests', '.artifacts', 'verify', 'studio-models-menu');
test.beforeAll(() => fs.mkdirSync(SHOTS, { recursive: true }));

async function look(page: Page, width: number, theme: string) {
  await guardScreenshots(page);
  await page.setViewportSize({ width, height: 800 });
  await page.emulateMedia({ colorScheme: theme as 'light' | 'dark' });
  await page.addInitScript((dark) => document.addEventListener('DOMContentLoaded', () => document.documentElement.classList.toggle('dark', dark)), theme === 'dark');
}

/** The menu; on a narrow window it is opened first. */
async function menu(page: Page, entry: string) {
  if ((page.viewportSize()?.width ?? 0) < 768) await page.getByRole('button', { name: /toggle sidebar/i }).first().click();
  await expect(page.getByTestId(entry)).toBeVisible({ timeout: 30000 });
}

const at = (page: Page, route: string) => page.waitForURL((url) => url.pathname === route, { timeout: 30000 });

for (const width of [1280, 390]) {
  for (const theme of ['light', 'dark']) {
    test(`REQ-UI-213 Models in the studio menu opens the models, and one click leads back, at ${width}, ${theme}`, async ({ page, request }) => {
      await look(page, width, theme);
      await openSession(page, request, `role=Owner&userId=menu-${width}-${theme}`);
      await page.goto('/chat');
      await settle(page);
      await menu(page, 'nav-cartoon-reels');
      const entry = page.getByRole('link', { name: 'Models', exact: true });
      await expect(entry).toHaveCount(1);
      await entry.scrollIntoViewIfNeeded();
      await page.screenshot({ path: path.join(SHOTS, `menu-${width}-${theme}.png`) });
      await entry.click();
      await at(page, '/admin/models');
      await expect(page.getByTestId('card-techierag-models')).toBeVisible({ timeout: 30000 });

      // The studio menu is still the one that is shown, and the way back is in view.
      await expect(page.getByTestId('crumb-screen')).toHaveText('Models');
      const back = page.getByTestId('btn-back-to-studio');
      await expect(back).toBeInViewport();
      expect(await cutWords(back)).toEqual([]);
      expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
      await page.screenshot({ path: path.join(SHOTS, `models-${width}-${theme}.png`) });
      await back.click();
      await at(page, '/chat');
      await expect(page.getByTestId('chat-page')).toBeVisible();

      // The second menu has kept its entry, and the way back leads to the studio and its menu from there too.
      await page.getByTestId('user-chip').click();
      await page.getByTestId('link-switch-to-trstudioadmin').click();
      await at(page, '/admin/setup/hardware');
      await settle(page);
      await menu(page, 'nav-admin-sources');
      await expect(page.getByRole('link', { name: 'Model Library', exact: true }).first()).toBeVisible();
      await page.getByTestId('nav-admin-models').click();
      await at(page, '/admin/models');
      await expect(page.getByTestId('crumb-screen')).toHaveText('Model Library');
      await page.getByTestId('btn-back-to-studio').click();
      await at(page, '/chat');
      await settle(page);
      await menu(page, 'nav-cartoon-reels');
    });
  }
}

test('REQ-UI-213 the entry and the way back are only there for a role that may use them', async ({ page, request }) => {
  await openSession(page, request, 'role=Creator&userId=menu-creator');
  await page.goto('/chat');
  await settle(page);
  await menu(page, 'nav-cartoon-reels');
  await expect(page.getByRole('link', { name: 'Models', exact: true })).toHaveCount(0);
  await page.goto('/admin/models');
  await settle(page);
  await expect(page.getByTestId('card-techierag-models')).toHaveCount(0);
  await expect(page.getByTestId('btn-back-to-studio')).toHaveCount(0);
});

test('REQ-UI-213 someone who only manages has Model Library in their own menu and no way to a studio they may not open', async ({ page, request }) => {
  await openSession(page, request, 'role=Operator&userId=menu-operator');
  await page.goto('/admin/models');
  await settle(page);
  await expect(page.getByTestId('card-techierag-models')).toBeVisible({ timeout: 30000 });
  await expect(page.getByTestId('nav-admin-models')).toBeVisible();
  await expect(page.getByTestId('btn-back-to-studio')).toHaveCount(0);
});
