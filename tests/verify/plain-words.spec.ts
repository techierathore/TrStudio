import { test, expect, Page, APIRequestContext } from '@playwright/test';

// REQ-UI-118 (owner run of 21 Nov 2026, point 3.3): every page's title line and helper text say what the
// page is for in plain words. Each screen's title (h1 / .page-title) and the line under it (.page-sub)
// are read on the test host; a developer word in them fails the screen.

const DEV_WORDS = /\b(API|endpoint|schema|params?|node|spine|stub|declarative|provision(ing|ed)?|JSON|DTO|auto-renders?)\b/i;

const SIGNED_OUT = ['/login', '/register', '/forgot-password', '/setup-required'];
const SIGNED_IN = ['/avatar', '/avatar/characters', '/image', '/voice', '/video', '/prompt-studio', '/gallery', '/projects',
  '/compare', '/library', '/account', '/admin/setup/hardware', '/admin/ops', '/admin/sources', '/admin/models',
  '/admin/registry', '/admin/comfy/import', '/admin/policy', '/realistic-people', '/cartoon-reels', '/chat'];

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

async function check(page: Page, route: string) {
  await page.goto(route);
  await settle(page);
  const lines = await page.locator('h1, .page-title, .page-sub, h1 + p, h2 + p, h1 ~ p, .seg-hint').allInnerTexts();
  const texts = lines.map((t) => t.trim()).filter(Boolean);
  expect(texts.length, `${route} shows no title line`).toBeGreaterThan(0);
  const bad = texts.filter((t) => DEV_WORDS.test(t));
  expect(bad, `${route}: developer words in the title or helper text: ${bad.map((t) => `"${t.slice(0, 90)}"`).join('; ')}`).toHaveLength(0);
}

test('REQ-UI-118 every page title line and helper text is in plain words', async ({ page, request }) => {
  test.setTimeout(300000);
  await page.setViewportSize({ width: 1280, height: 900 });
  for (const route of SIGNED_OUT) await check(page, route);
  await openSession(page, request);
  for (const route of SIGNED_IN) await check(page, route);
});
