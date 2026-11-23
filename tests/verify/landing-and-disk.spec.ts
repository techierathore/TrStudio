import { test, expect, Page, APIRequestContext } from '@playwright/test';

// Owner run of 22 Nov 2026, points 2.2 and 2.3, on the test host's stand-in sign-in (no real account, no key):
// REQ-FN-120 sign-in opens Creator studio once a provider is connected; Hardware & Setup opens first only
//            while nothing is connected, and then says in one plain line what to do next.
// REQ-UI-126 a disk warning shows only under 20 GB free, says what it is too little for, and links to nothing
//            about cloud pods; a setup step with nothing behind it is not shown.

async function typeInto(page: Page, selector: string, value: string) {
  const field = page.locator(selector);
  await expect(async () => {
    await field.fill(value);
    await field.press('Tab');
    await expect(field).toHaveValue(value, { timeout: 2000 });
  }).toPass({ timeout: 30000 });
}

async function signIn(page: Page, request: APIRequestContext) {
  await request.post('/test/sign-in-mode?mode=fake');
  await page.goto('/login');
  await expect(page.getByTestId('card-1')).toBeVisible({ timeout: 30000 });
  // A Blazor page draws again when its live connection opens; typing before that is lost.
  await page.waitForLoadState('networkidle');
  await page.waitForTimeout(1500);
  await typeInto(page, '#email', 'verify-owner@trstudio.test');
  await typeInto(page, '#pwd', 'fake-mode-any-password');
  await expect(async () => {
    if (!(await page.locator('#email').inputValue())) await typeInto(page, '#email', 'verify-owner@trstudio.test');
    if (!(await page.locator('#pwd').inputValue())) await typeInto(page, '#pwd', 'fake-mode-any-password');
    await expect(page.getByTestId('sign-in')).toBeEnabled({ timeout: 3000 });
  }).toPass({ timeout: 30000 });
  await page.getByTestId('sign-in').click();
  await page.waitForURL((u) => !u.pathname.startsWith('/login'), { timeout: 30000 });
  await page.waitForLoadState('networkidle');
}

test('REQ-FN-120 sign-in opens Hardware & Setup with a next step while nothing is connected, Creator studio once one is', async ({ page, request }) => {
  // Nothing connected: every provider of the test host's library is disconnected first.
  expect((await request.post('/test/disconnect-all')).ok()).toBeTruthy();
  await signIn(page, request);
  await expect(page).toHaveURL(/\/admin\/setup(\/hardware)?$/, { timeout: 30000 });
  await expect(page.getByTestId('next-step-line')).toContainText('Nothing is connected yet');
  await expect(page.getByTestId('next-step-line').getByTestId('link-registry')).toHaveAttribute('href', '/admin/registry');
  await page.getByTestId('user-chip').click();
  await page.getByTestId('menu-sign-out').click();
  await page.waitForURL(/\/login/, { timeout: 15000 });

  // A provider connected (the Registry seed saves HeyGen, fal.ai, RunPod and Venice with fake test keys).
  await request.post('/test/seed/admin-registry');
  await signIn(page, request);
  await expect(page).toHaveURL(/\/avatar$/, { timeout: 30000 });
});

test('REQ-UI-126 the disk warning shows only under 20 GB, says what it is too little for, and never links to cloud pods', async ({ page, request }) => {
  await request.post('/test/seed/admin-hardware');
  await signIn(page, request);
  try {
    for (const [gb, warned] of [[113, false], [20, false], [12, true]] as const) {
      await request.post(`/test/disk-free?gb=${gb}`);
      await page.goto('/admin/setup/hardware');
      await page.waitForLoadState('networkidle');
      await expect(page.getByTestId('card-4')).toContainText(`${gb} GB`, { timeout: 30000 });
      if (warned) {
        await expect(page.getByTestId('alert-warn')).toContainText('too little to install a large local model');
        await expect(page.getByTestId('alert-warn').locator('a[href*="/admin/ops"]')).toHaveCount(0);
        await expect(page.getByTestId('alert-warn')).not.toContainText(/volume|RunPod/i);
      } else {
        await expect(page.getByTestId('alert-warn')).toHaveCount(0);
        await expect(page.getByTestId('card-4')).toContainText('ready');
      }
    }
    // A step with nothing behind it is not listed, and the count counts only what is shown.
    await expect(page.getByText('Network volume mount')).toHaveCount(0);
    await expect(page.getByText(/no backing setup step/i)).toHaveCount(0);
  } finally {
    await request.post('/test/disk-free');
  }
});
