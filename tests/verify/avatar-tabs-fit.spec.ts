import { test, expect } from '@playwright/test';

// REQ-UI-142 (owner run of 26 Nov 2026, point 2.1): Avatar studio's Script, Multi-shot and Digital twin are
// three tabs, and on a 1920 by 1080 window each tab fits without scrolling the page. A Mac window of that
// size leaves about 1920 by 1050 for the page under its title bar. Runs on the test host's stand-in sign-in
// with the avatar-studio seed (tests/verify/seed/avatar-studio.sh), so the tabs hold their sample data.

test.use({ viewport: { width: 1920, height: 1050 } });

test('REQ-UI-142 each Avatar studio tab fits a 1920 by 1080 window without scrolling the page', async ({ page, request }) => {
  await request.post('/test/seed/avatar-studio').catch(() => undefined);
  const response = await request.post('/test/session?role=Owner');
  expect(response.ok()).toBeTruthy();
  const body = await response.json();
  await page.goto('/dev/session');
  await page.waitForLoadState('networkidle');
  const field = page.locator('#devtoken');
  // The page takes the token only once it is live; typing before that leaves the button off, so type until it is on.
  await expect(async () => {
    await field.fill('');
    await field.fill(body.token);
    await field.press('Tab');
    await expect(page.getByTestId('dev-establish')).toBeEnabled({ timeout: 2000 });
  }).toPass({ timeout: 60000 });
  await page.getByTestId('dev-establish').click();
  await page.waitForURL((url) => !url.pathname.startsWith('/dev/session'), { timeout: 30000 });
  await page.goto('/avatar');

  for (const name of ['Script', 'Multi-shot', 'Digital twin']) {
    const tab = page.getByRole('tab', { name, exact: true });
    await expect(tab).toBeVisible({ timeout: 30000 });
    await tab.click();
    await page.waitForTimeout(600);
    const { scroll, view } = await page.evaluate(() => {
      const main = document.querySelector('[data-testid="content"], main') as HTMLElement | null;
      const scroller = document.scrollingElement as HTMLElement;
      const inner = main ? Math.max(main.scrollHeight - main.clientHeight, 0) : 0;
      return { scroll: Math.max(scroller.scrollHeight - window.innerHeight, inner), view: window.innerHeight };
    });
    await page.screenshot({ path: `tests/.artifacts/verify/avatar-tab-${name.replace(/\s+/g, '-').toLowerCase()}-1920.png` });
    expect(scroll, `the "${name}" tab scrolls ${scroll} px past a ${view} px tall window`).toBeLessThanOrEqual(2);
  }
});
