import { test, expect, Page, APIRequestContext } from '@playwright/test';

// REQ-UI-168 (owner brief of 30 Nov 2026): details on Gallery and run details on Projects show the call's
// record (price shown, price paid, request sent, answer received, time taken) and call the clip's length
// "Clip length", never "Duration". Black box on the test host with the gallery and projects seeds.

async function openSession(page: Page, request: APIRequestContext) {
  const response = await request.post('/test/session?role=Owner&userId=4242');
  expect(response.ok()).toBeTruthy();
  const body = await response.json();
  await page.goto('/dev/session');
  await page.waitForLoadState('networkidle');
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

test.use({ viewport: { width: 1280, height: 900 } });

function noOverlap(scope: ReturnType<Page['locator']>) {
  return scope.evaluate((root) => {
    const parts = Array.from(root.querySelectorAll('*')).filter((e) => e.children.length === 0 && (e.textContent || '').trim().length > 0)
      .map((e) => e.getBoundingClientRect()).filter((r) => r.width > 0 && r.height > 0);
    let n = 0;
    for (let i = 0; i < parts.length; i++) for (let j = i + 1; j < parts.length; j++) {
      const a = parts[i], b = parts[j];
      const ix = Math.min(a.right, b.right) - Math.max(a.left, b.left), iy = Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top);
      if (ix > 2 && iy > 2) n++;
    }
    return n;
  });
}

const FIVE = ['Price shown', 'Price paid', 'Request sent', 'Answer received', 'Time taken'];

async function closeSheet(page: Page) {
  const sheet = page.getByTestId('card-asset-details');
  await page.keyboard.press('Escape');
  if (await sheet.isVisible().catch(() => false)) {
    await sheet.getByRole('button', { name: /close/i }).first().click({ timeout: 5000 }).catch(() => undefined);
  }
  await expect(sheet).toBeHidden({ timeout: 10000 });
}

test('REQ-UI-168 Gallery details show the five of the call and name the clip length "Clip length"', async ({ page, request }) => {
  await request.post('/test/seed/gallery').catch(() => undefined);
  await openSession(page, request);
  await page.goto('/gallery');
  await expect(page.getByTestId('card-1')).toBeVisible({ timeout: 30000 });
  // the Venice run (Diya lantern still) carries a call record; the first video tile carries a length
  await page.getByTestId('card-1').locator('.asset-thumb').click();
  const sheet = page.getByTestId('card-asset-details');
  await expect(sheet).toBeVisible({ timeout: 15000 });
  await expect(sheet.getByTestId('detail-clip-length')).toBeVisible();
  await expect(sheet.locator('.kv .muted', { hasText: /^Clip length$/ })).toBeVisible();
  await expect(sheet.locator('.kv .muted', { hasText: /^Duration$/ })).toHaveCount(0);
  await page.screenshot({ path: 'tests/.artifacts/verify/p4-gallery-details.png' });
  await closeSheet(page);

  // find the tile whose details carry the call record
  const cards = page.locator('[data-testid^="card-"]').filter({ has: page.locator('.asset-thumb') });
  // the seed puts the call record on its first tiles; a host full of other specs' data must not make this scan every card
  const n = Math.min(await cards.count(), 8);
  let found = false;
  for (let i = 0; i < n && !found; i++) {
    await cards.nth(i).locator('.asset-thumb').click();
    const s = page.getByTestId('card-asset-details');
    await expect(s).toBeVisible();
    if (await s.getByTestId('call-record').count()) {
      found = true;
      for (const label of FIVE) await expect(s.locator('.kv .muted', { hasText: new RegExp(`^${label}$`) })).toBeVisible();
      for (const id of ['record-price-shown', 'record-price-paid', 'record-sent', 'record-received', 'record-taken'])
        await expect(s.getByTestId(id)).toBeVisible();
      expect(await noOverlap(s)).toBe(0);
      await page.screenshot({ path: 'tests/.artifacts/verify/p4-gallery-call-record.png' });
    } else {
      await closeSheet(page);
    }
  }
  expect(found, 'no Gallery details showed the call record (price shown, price paid, sent, received, time taken)').toBe(true);
});

test('REQ-UI-168 Projects run details show the five of the call and name the clip length "Clip length"', async ({ page, request }) => {
  await request.post('/test/seed/projects').catch(() => undefined);
  await openSession(page, request);
  await page.goto('/projects');
  await expect(page.getByTestId('table-1')).toBeVisible({ timeout: 30000 });
  const params = page.getByTestId('card-run-parameters');
  const rows = page.getByTestId('table-1').locator('tbody tr');
  const n = await rows.count();
  expect(n).toBeGreaterThan(0);
  let record = false, clip = false;
  for (let i = 0; i < n; i++) {
    await rows.nth(i).click();
    await expect(params.getByTestId('run-media')).toBeVisible();
    await expect(params.locator('.kv .muted', { hasText: /^Duration$/ })).toHaveCount(0);
    if (await params.locator('.kv .muted', { hasText: /^Clip length$/ }).count()) clip = true;
    if (await params.getByTestId('call-record').count()) {
      record = true;
      for (const label of FIVE) await expect(params.locator('.kv .muted', { hasText: new RegExp(`^${label}$`) })).toBeVisible();
      expect(await noOverlap(params)).toBe(0);
      await page.screenshot({ path: 'tests/.artifacts/verify/p4-projects-call-record.png' });
    }
  }
  expect(clip, 'no run showed "Clip length"').toBe(true);
  expect(record, 'no run showed the call record').toBe(true);
});
