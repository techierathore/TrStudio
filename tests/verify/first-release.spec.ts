import { test, expect, Page } from '@playwright/test';
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';
import * as fs from 'fs';
import * as path from 'path';

// The first release of 1 January 2027 (Films, Models, Voice): what the app shows when the three stand together. It runs against the test host with a
// library of its own; nothing here loads a model or asks anybody outside.
const SHOTS = path.resolve('tests', '.artifacts', 'verify', 'first-release');
const PAGES = ['/realistic-people', '/cartoon-reels', '/episodes', '/image', '/video', '/voice', '/voice?version=gone--1', '/admin/models', '/admin/setup/hardware', '/avatar/characters', '/gallery', '/prompt-studio', '/chat', '/compare'];
const CHANGED: [string, string][] = [['/realistic-people', 'people-empty'], ['/cartoon-reels', 'film-steps-bar'], ['/episodes', 'film-steps-bar'], ['/voice', 'voice-studio'], ['/admin/models', 'card-techierag-models'], ['/chat', 'chat-page']];

async function signIn(page: Page, role = 'Owner') {
  guardScreenshots(page);
  const token = (await (await page.request.post(`/test/session?role=${role}&userId=first-${role.toLowerCase()}`)).json()).token;
  await page.goto('/dev/session');
  await page.waitForLoadState('networkidle');
  await expect(async () => {
    await page.locator('#devtoken').fill(token);
    await page.locator('#devtoken').press('Tab');
    await expect(page.getByTestId('dev-establish')).toBeEnabled({ timeout: 2000 });
  }).toPass({ timeout: 30000 });
  await page.getByTestId('dev-establish').click();
  await page.waitForURL((url) => !url.pathname.startsWith('/dev/session'), { timeout: 30000 });
  await page.goto('/gallery');
  await expect(page.getByRole('link', { name: 'Gallery', exact: true }).first()).toBeVisible({ timeout: 30000 });
}

test.beforeAll(() => fs.mkdirSync(SHOTS, { recursive: true }));

test('REQ-UI-213 REQ-UI-214 REQ-UI-216 the menu has Films, Realistic people, Voice, Chat and Models, and each opens its page', async ({ page }) => {
  await signIn(page);
  for (const [name, route] of [['Realistic people', '/realistic-people'], ['Films', '/cartoon-reels'], ['Voice Studio', '/voice'], ['Chat', '/chat']] as const) {
    await page.getByRole('link', { name, exact: true }).first().click();
    await page.waitForURL((url) => url.pathname === route, { timeout: 30000 });
  }

  // Models is in the studio menu, and as Model Library on the owner's other menu: the name at the top right, Switch to Management.
  await page.getByRole('link', { name: 'Models', exact: true }).first().click();
  await page.waitForURL((url) => url.pathname === '/admin/models', { timeout: 30000 });
  await page.getByTestId('btn-back-to-studio').click();
  await page.waitForURL((url) => url.pathname === '/chat', { timeout: 30000 });
  await page.getByTestId('user-chip').click();
  await page.getByTestId('link-switch-to-trstudioadmin').click();
  await page.getByRole('link', { name: 'Model Library', exact: true }).first().click();
  await page.waitForURL((url) => url.pathname === '/admin/models', { timeout: 30000 });
  await expect(page.getByTestId('card-techierag-models')).toBeVisible({ timeout: 30000 });
});

test('REQ-UI-214 from Realistic people one click opens Films, with its four steps in view', async ({ page }) => {
  await signIn(page);
  await page.goto('/realistic-people');
  await page.getByRole('button', { name: /film/i }).or(page.getByRole('link', { name: /make realistic film/i })).first().click();
  await page.waitForURL((url) => url.pathname === '/cartoon-reels', { timeout: 30000 });
  await expect(page.getByTestId('film-steps-bar')).toBeVisible({ timeout: 30000 });
  for (const step of ['Story', 'Sheets', 'Shots', 'Film']) await expect(page.getByTestId('film-steps-bar')).toContainText(step);
});

test('REQ-FN-190 a version that is gone is named on the Voice page, and none takes its place', async ({ page }) => {
  await signIn(page);
  await page.goto('/voice?version=gone--1');
  await expect(page.getByTestId('voice-version')).toContainText('not on this Mac any more', { timeout: 30000 });
  await expect(page.getByTestId('voice-version')).toContainText('Nothing was chosen for you');
  await expect(page.getByTestId('btn-say-with-version')).toHaveCount(0);
});

for (const width of [1280, 390]) {
  test(`REQ-UI-110 the pages of both releases fit and read well at ${width}, light and dark`, async ({ page }) => {
    test.setTimeout(300000);
    const errors: string[] = [];
    page.on('console', (m) => { if (m.type() === 'error' && !/favicon|404/.test(m.text())) errors.push(`${page.url()}: ${m.text()}`); });
    await page.setViewportSize({ width: 1280, height: 900 });
    await signIn(page);
    await page.setViewportSize({ width, height: width === 390 ? 844 : 900 });
    for (const route of PAGES) {
      await page.goto(route);
      await page.waitForLoadState('networkidle');
      const known = CHANGED.find(([at]) => at === route);
      if (known) await expect(page.getByTestId(known[1]).first()).toBeVisible({ timeout: 30000 });
      await expect(page.locator('#blazor-error-ui')).toBeHidden();
      for (const theme of ['light', 'dark'] as const) {
        await page.evaluate((dark) => document.documentElement.classList.toggle('dark', dark), theme === 'dark');
        await page.waitForTimeout(150);
        expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth), `${route} ${theme} ${width}: wider than the window`).toBeLessThanOrEqual(0);
        // Text that cannot be told from what is behind it: the page's main text against the nearest painted background.
        const weak = await page.evaluate(() => {
          const rgb = (value: string) => { const c = document.createElement('canvas').getContext('2d')!; c.fillStyle = value; c.fillRect(0, 0, 1, 1); return [...c.getImageData(0, 0, 1, 1).data]; };
          const light = ([r, g, b]: number[]) => { const f = [r, g, b].map((v) => { const s = v / 255; return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4; }); return 0.2126 * f[0] + 0.7152 * f[1] + 0.0722 * f[2]; };
          const out: string[] = [];
          for (const el of document.querySelectorAll<HTMLElement>('main h1, main h2, main h3, main p, main label, main button, main td, main span')) {
            const text = [...el.childNodes].filter((n) => n.nodeType === 3).map((n) => n.textContent!.trim()).join(' ').trim();
            const box = el.getBoundingClientRect();
            if (!text || box.width === 0 || getComputedStyle(el).visibility === 'hidden' || el.closest('[disabled], [aria-disabled=true]')) continue;
            let at: HTMLElement | null = el; let back = [255, 255, 255, 0]; let picture = false;
            while (at) { const s = getComputedStyle(at); if (s.backgroundImage !== 'none') { picture = true; break; } const b = rgb(s.backgroundColor); if (b[3] > 250) { back = b; break; } at = at.parentElement; }
            if (picture || back[3] <= 250) continue;
            const [a, b] = [light(rgb(getComputedStyle(el).color)), light(back)];
            const ratio = (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
            if (ratio < 3) out.push(`"${text.slice(0, 40)}" ${ratio.toFixed(1)}`);
          }
          return out;
        });
        expect(weak, `${route} ${theme} ${width}: hard to read`).toEqual([]);
        await page.screenshot({ path: path.join(SHOTS, `${route.replace(/[/?=]+/g, '-').replace(/^-/, '')}-${width}-${theme}.png`), fullPage: true });
      }
    }
    expect(errors).toEqual([]);
  });
}
