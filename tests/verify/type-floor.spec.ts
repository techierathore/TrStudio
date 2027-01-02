import { test, expect, Page, APIRequestContext } from '@playwright/test';

// REQ-UI-110 (owner run of 21 Nov 2026, point 1.1): at actual size no text in the app is smaller than
// 13 px, body text is 15 px or more, and the left menu's entries are body text. Every screen of the app
// is opened on the test host at zoom 1 and the computed font size of every visible text run is read.
// The real Mac screen is checked by tests/verify/mac-text-zoom.mjs (REQ-NFR-025); this one names the
// element when a size slips under the floor.

const SIGNED_OUT = ['/login', '/register', '/forgot-password', '/setup-required'];
const SIGNED_IN: Array<[string, string]> = [
  ['/avatar', 'avatar-studio'], ['/avatar/characters', 'character-library'], ['/image', 'image-studio'],
  ['/voice', 'voice-studio'], ['/video', 'video-studio'], ['/prompt-studio', 'prompt-studio'], ['/gallery', 'gallery'],
  ['/projects', 'projects'], ['/compare', 'compare'], ['/library', 'library'], ['/account', 'account'],
  ['/admin/setup/hardware', 'admin-hardware'], ['/admin/ops', 'admin-ops'], ['/admin/sources', 'admin-sources'],
  ['/admin/models', 'admin-models'], ['/admin/registry', 'admin-registry'], ['/admin/comfy/import', 'admin-comfy'],
  ['/admin/policy', 'admin-policy'], ['/realistic-people', 'realistic-people'], ['/cartoon-reels', 'cartoon-reels'], ['/chat', 'chat'],
];

async function settle(page: Page) {
  await page.waitForLoadState('networkidle');
  await page.waitForTimeout(800);
}

async function openSession(page: Page, request: APIRequestContext) {
  const response = await request.post('/test/session?role=Owner');
  expect(response.ok()).toBeTruthy();
  const body = await response.json();
  await page.goto('/dev/session');
  await settle(page);
  const field = page.locator('#devtoken');
  await expect(async () => {
    await field.fill(body.token);
    await field.press('Tab');
    await expect(field).toHaveValue(body.token, { timeout: 2000 });
  }).toPass({ timeout: 30000 });
  await expect(page.getByTestId('dev-establish')).toBeEnabled({ timeout: 30000 });
  await page.getByTestId('dev-establish').click();
  await page.waitForURL((url) => !url.pathname.startsWith('/dev/session'), { timeout: 30000 });
}

// Every visible text run: its words, its computed font size, and whether it sits in the sidebar menu.
async function sizes(page: Page) {
  return page.evaluate(() => {
    const out: Array<{ text: string; px: number; menu: boolean; where: string }> = [];
    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
    let node: Node | null;
    while ((node = walker.nextNode())) {
      const text = (node.textContent || '').trim();
      const el = node.parentElement;
      if (!text || !el) continue;
      const cs = getComputedStyle(el);
      if (cs.visibility === 'hidden' || cs.display === 'none') continue;
      const r = el.getBoundingClientRect();
      if (r.width < 1 || r.height < 1) continue;
      if (el.closest('[aria-hidden="true"], .sr-only, #blazor-error-ui, script, style')) continue;
      const menu = !!el.closest('[data-sidebar="menu-button"], [data-sidebar="menu"] a, nav a');
      const where = `${el.tagName.toLowerCase()}${el.className && typeof el.className === 'string' ? '.' + el.className.split(/\s+/).slice(0, 2).join('.') : ''}`;
      out.push({ text: text.slice(0, 40), px: parseFloat(cs.fontSize), menu, where });
    }
    return out;
  });
}

function judge(route: string, runs: Array<{ text: string; px: number; menu: boolean; where: string }>) {
  expect(runs.length, `${route} shows no text`).toBeGreaterThan(0);
  const small = runs.filter((r) => r.px < 13);
  expect(small, `${route}: text under 13 px: ${small.slice(0, 5).map((r) => `"${r.text}" ${r.px}px ${r.where}`).join('; ')}`).toHaveLength(0);
  const menu = runs.filter((r) => r.menu && r.px < 15);
  expect(menu, `${route}: menu entries under 15 px: ${menu.slice(0, 5).map((r) => `"${r.text}" ${r.px}px`).join('; ')}`).toHaveLength(0);
}

for (const route of SIGNED_OUT) {
  test(`REQ-UI-110 type floor on ${route}`, async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 800 });
    await page.goto(route);
    await settle(page);
    judge(route, await sizes(page));
  });
}

for (const [route, seed] of SIGNED_IN) {
  test(`REQ-UI-110 type floor on ${route}`, async ({ page, request }) => {
    test.setTimeout(120000);
    await request.post(`/test/seed/${seed}`).catch(() => null);
    await page.setViewportSize({ width: 1280, height: 800 });
    await openSession(page, request);
    await page.goto(route);
    await settle(page);
    await expect(page.locator('.auth-brand-name'), `${route} shows the sign-in form instead of the page`).toHaveCount(0);
    judge(route, await sizes(page));
  });
}
