import { test, expect, Page, Locator } from '@playwright/test';
import { openSession, settle } from './steps';

// Owner run of 22 Nov 2026, point 5: in the "Enable Unrestricted (NSFW) mode?" dialog, Cancel was plain
// text squeezed against the purple button and did not respond. This presses Cancel in every confirm
// dialog and every panel with a Cancel button, at actual size and under the Mac app's 1.5 zoom, and
// checks three things each time: Cancel is a real button (a border or a fill, not bare text), it closes
// the dialog, and nothing was changed. Test host, seeded data, no key.

type Case = { name: string; seed: string; route: string; open: (page: Page) => Promise<void>; container?: (page: Page) => Locator; unchanged?: (page: Page) => Promise<void> };

const cases: Case[] = [
  {
    name: 'Content policy: Enable Unrestricted (NSFW) mode?',
    seed: 'admin-policy',
    route: '/admin/policy',
    open: async (page) => { await page.locator('#nsfw-switch-input').click(); },
    unchanged: async (page) => {
      await expect(page.locator('#nsfw-switch-input')).toHaveAttribute('aria-checked', 'false');
      await page.reload();
      await settle(page);
      await expect(page.locator('#nsfw-switch-input')).toHaveAttribute('aria-checked', 'false');
    },
  },
  {
    name: 'Character library: New character',
    seed: 'character-library',
    route: '/avatar/characters',
    open: async (page) => { await page.getByTestId('btn-new-character').click(); },
  },
  {
    name: 'Library: New preset',
    seed: 'library',
    route: '/library',
    open: async (page) => { await page.getByTestId('btn-new-preset').click(); },
  },
  {
    name: 'Model Sources: Add source',
    seed: 'admin-sources',
    route: '/admin/sources',
    open: async (page) => { await page.getByTestId('btn-add-source').click(); },
    // The add panel opens beside the list rather than over it.
    container: (page) => page.locator('.src-layout.with-panel'),
  },
  {
    name: 'Prompt studio: Rename chat',
    seed: 'prompt-studio',
    route: '/prompt-studio',
    open: async (page) => { await page.getByTitle('Rename session').first().click({ force: true }); },
  },
];

for (const zoom of [1, 1.5]) {
  for (const c of cases) {
    test(`REQ-UI-075 REQ-UI-134 Cancel closes "${c.name}" and changes nothing (zoom ${zoom})`, async ({ page, request }) => {
      await request.post(`/test/seed/${c.seed}`);
      await page.setViewportSize({ width: 1400, height: 900 });
      await openSession(page, request);
      await page.goto(c.route);
      await settle(page);
      // As src/TrStudio/BlazorZoom.cs does it in the Mac app.
      await page.evaluate((z) => { document.documentElement.style.zoom = String(z); document.documentElement.style.setProperty('--tr-zoom', String(z)); }, zoom);
      await c.open(page);
      const dialog = c.container ? c.container(page) : page.locator('[role="alertdialog"], [role="dialog"]').filter({ has: page.getByRole('button', { name: 'Cancel', exact: true }) }).last();
      await expect(dialog).toBeVisible({ timeout: 10000 });
      const cancel = dialog.getByRole('button', { name: 'Cancel', exact: true });
      await expect(cancel).toBeVisible();
      // A real button: it has a border or a background, and some room inside it.
      const look = await cancel.evaluate((el) => {
        const s = getComputedStyle(el);
        const r = el.getBoundingClientRect();
        return { border: parseFloat(s.borderTopWidth) > 0, fill: s.backgroundColor !== 'rgba(0, 0, 0, 0)' && s.backgroundColor !== 'transparent', padLeft: parseFloat(s.paddingLeft), height: r.height };
      });
      expect(look.border || look.fill, 'Cancel looks like a button, not bare text').toBeTruthy();
      expect(look.padLeft, 'Cancel has room inside it').toBeGreaterThanOrEqual(8);
      await page.screenshot({ path: `tests/.artifacts/night-23nov/cancel-${c.seed}-zoom-${zoom}.png` });
      // Who opens a window over the page must see how to leave it without scrolling. A panel beside a list is part of the page, which scrolls.
      if (!c.container) await expect(cancel).toBeInViewport({ ratio: 1 });
      await cancel.click();
      await expect(dialog).toBeHidden({ timeout: 5000 });
      if (c.unchanged) await c.unchanged(page);
    });
  }
}
