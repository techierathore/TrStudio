import { test, expect, Page, APIRequestContext } from '@playwright/test';

// Phase 4 rows from the owner's tests of 24 and 26 Nov 2026, checked black box on the test host with the
// screens' seeds (tests/verify/seed/*.sh): the Library list view (REQ-UI-137), Image studio's prompt at the
// top with Upscale and Restore under Export (REQ-UI-145), and its results with the seed beside the picture
// and Show in Finder (REQ-UI-146). Signs in through the test host's dev session; no real account.

async function openSession(page: Page, request: APIRequestContext) {
  const response = await request.post('/test/session?role=Owner&userId=4242');
  expect(response.ok()).toBeTruthy();
  const body = await response.json();
  await page.goto('/dev/session');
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

test('REQ-UI-137 the Library list view shows one row per preset with Use and Edit, and tiles do not overlap', async ({ page, request }) => {
  await request.post('/test/seed/library').catch(() => undefined);
  await openSession(page, request);
  await page.goto('/library');
  const grid = page.getByTestId('preset-grid');
  await expect(grid).toBeVisible({ timeout: 30000 });
  // tiles: no two text blocks of one tile overlap
  const overlaps = await grid.evaluate((g) => {
    let n = 0;
    for (const card of Array.from(g.children)) {
      const parts = Array.from(card.querySelectorAll('*')).filter((e) => e.children.length === 0 && (e.textContent || '').trim().length > 0)
        .map((e) => e.getBoundingClientRect()).filter((r) => r.width > 0 && r.height > 0);
      for (let i = 0; i < parts.length; i++) for (let j = i + 1; j < parts.length; j++) {
        const a = parts[i], b = parts[j];
        const ix = Math.min(a.right, b.right) - Math.max(a.left, b.left), iy = Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top);
        if (ix > 2 && iy > 2) n++;
      }
    }
    return n;
  });
  expect(overlaps, 'text in the Library tiles overlaps').toBe(0);
  const tiles = await grid.locator(':scope > *').count();
  await page.getByTestId('btn-list').click();
  const list = page.getByTestId('preset-list');
  await expect(list).toBeVisible();
  await expect(list.getByTestId('btn-edit-list')).toBeVisible();
  expect(await list.getByRole('button', { name: /^Edit$/ }).count()).toBe(tiles);
  expect(await list.getByRole('button', { name: /^Use in / }).count()).toBeGreaterThanOrEqual(tiles);
});

test('REQ-UI-145 Image studio has the prompt at the top with Generate under it, and Upscale and Restore under Export', async ({ page, request }) => {
  await request.post('/test/seed/image-studio').catch(() => undefined);
  await openSession(page, request);
  await page.goto('/image');
  const prompt = page.getByTestId('field-prompt');
  await expect(prompt).toBeVisible({ timeout: 30000 });
  const p = (await prompt.boundingBox())!;
  const gen = (await page.getByTestId('btn-generate').boundingBox())!;
  const canvas = (await page.getByTestId('card-canvas').boundingBox())!;
  const exp = (await page.getByTestId('card-export').boundingBox())!;
  const up = (await page.getByTestId('card-upscale-restore').boundingBox())!;
  expect(p.y, 'the prompt sits above the canvas').toBeLessThan(canvas.y);
  expect(gen.y, 'Generate sits under the prompt box').toBeGreaterThanOrEqual(p.y + p.height - 2);
  expect(gen.y, 'Generate sits above the canvas').toBeLessThan(canvas.y);
  expect(up.y, 'Upscale and Restore sit under Export').toBeGreaterThanOrEqual(exp.y + exp.height - 2);
  expect(Math.abs(up.x - exp.x), 'Upscale and Restore sit in the right column with Export').toBeLessThan(8);
});

test('REQ-UI-146 an Image studio result shows its seed beside the picture, never on it, with Show in Finder and no batch word', async ({ page, request }) => {
  await request.post('/test/seed/image-studio').catch(() => undefined);
  await openSession(page, request);
  await page.goto('/image');
  const tile = page.getByTestId('result-tile').first();
  await expect(tile).toBeVisible({ timeout: 30000 });
  const pic = (await tile.getByTestId('result-picture').boundingBox())!;
  const seed = tile.getByText(/^Seed \d+/);
  await expect(seed).toBeVisible();
  const s = (await seed.boundingBox())!;
  const inside = s.x < pic.x + pic.width && s.x + s.width > pic.x && s.y < pic.y + pic.height && s.y + s.height > pic.y;
  expect(inside, 'the seed is drawn beside the picture, not on it').toBe(false);
  await expect(tile.getByTestId('btn-show-in-finder')).toBeVisible();
  await expect(page.getByTestId('card-results')).not.toContainText(/\bbatch\b/i);
});
