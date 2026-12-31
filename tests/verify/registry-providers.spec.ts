import { test, expect, Page, APIRequestContext } from '@playwright/test';

// Owner run of 22 Nov 2026, points 2 and 3, on the test host (admin-registry seed: HeyGen, fal.ai, RunPod
// and Venice saved with obviously fake test keys; no real key, no paid call):
// REQ-UI-128 Registry & Providers shows connected providers with their models and one button, Add provider;
// REQ-UI-129 Add provider is a screen of its own listing the known providers and, last, Custom, asking only
//            for what each one needs; REQ-UI-132 a connected provider opens the same screen, with Disconnect
//            (whose Cancel changes nothing); REQ-FN-123 a model the app knows enters the list only when
//            ticked; REQ-UI-133 one place for the text model; REQ-UI-116 REQ-UI-115 no model of an unconnected
//            provider and no test row; REQ-UI-125 the top bar names group and screen, never the app;
//            REQ-UI-127 the user menu opens inside the window at 1.5 zoom and no page scrolls sideways.

async function settle(page: Page) {
  await page.waitForLoadState('networkidle');
  await page.waitForTimeout(800);
}

async function openSession(page: Page, request: APIRequestContext) {
  const response = await request.post('/test/session?role=Owner&userId=4242');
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

async function isTicked(page: Page, testId: string) {
  const box = page.getByTestId(testId);
  const state = (await box.getAttribute('aria-checked')) ?? (await box.getAttribute('data-state'));
  return state === 'true' || state === 'checked';
}

test.beforeEach(async ({ request }) => {
  await request.post('/test/seed/admin-registry');
});

test('REQ-UI-128 REQ-UI-116 REQ-UI-115 REQ-UI-125 Registry shows connected providers with their models and one Add provider button', async ({ page, request }) => {
  await page.setViewportSize({ width: 1280, height: 900 });
  await openSession(page, request);
  await page.goto('/admin/registry');
  await settle(page);
  await expect(page.getByTestId('btn-add-provider')).toBeVisible();
  await expect(page.getByRole('button', { name: /Add model/ })).toHaveCount(0);
  await expect(page.getByTestId('switch-only-usable')).toHaveCount(0);
  await expect(page.getByTestId('provider-card-heygen')).toBeVisible();
  // 11 Dec 2026 (BRD-328): ComfyUI and RunPod are computers, not providers; their models are only shown.
  await expect(page.getByTestId('provider-card-runpod')).toHaveCount(0);
  await expect(page.getByTestId('provider-card-comfyui')).toHaveCount(0);
  await expect(page.getByTestId('card-computer-models')).toBeVisible();
  const text = await page.getByTestId('content').innerText();
  expect(text).not.toMatch(/Stub Echo|Stub Voice|provider not connected|Params schema|Only what I can use now/);
  // The top bar: group and screen, never the app's name as a step.
  await expect(page.getByTestId('topbar')).toContainText('Models');
  await expect(page.getByTestId('topbar')).toContainText('Registry & Providers');
  await expect(page.getByTestId('topbar').locator('text=TrStudio')).toHaveCount(0);
  await page.screenshot({ path: 'tests/.artifacts/night-23nov/registry-1280.png', fullPage: true });
});

test('REQ-UI-194 REQ-UI-129 Add provider lists the known providers then Custom and asks only what each needs', async ({ page, request }) => {
  await page.setViewportSize({ width: 1280, height: 900 });
  await openSession(page, request);
  await page.goto('/admin/registry');
  await settle(page);
  // The computers' models are there to look at only: the card holds nothing to press.
  await expect(page.getByTestId('card-computer-models')).toBeVisible({ timeout: 30000 });
  await expect(page.getByTestId('card-computer-models').getByRole('button')).toHaveCount(0);
  await page.getByTestId('btn-add-provider').click();
  await page.waitForURL(/\/admin\/registry\/provider\/new$/);
  await settle(page);
  const choices = await page.getByTestId('provider-list').locator('[data-testid^="choose-"]').evaluateAll((els) => els.map((e) => e.getAttribute('data-testid')));
  expect(choices.slice(0, 3)).toEqual(['choose-venice', 'choose-heygen', 'choose-fal']);
  expect(choices).not.toContain('choose-runpod');
  expect(choices).not.toContain('choose-comfyui');
  expect(choices[choices.length - 1]).toBe('choose-custom');
  await page.screenshot({ path: 'tests/.artifacts/night-23nov/add-provider-1280.png', fullPage: true });

  const expectations: [string, string[], string[]][] = [
    ['venice', ['field-provider-key'], ['field-provider-address', 'field-provider-endpoint']],
    ['custom', ['field-provider-name', 'field-provider-address', 'field-provider-key'], ['field-provider-endpoint']],
  ];
  for (const [key, shown, hidden] of expectations) {
    await page.goto(`/admin/registry/provider/${key}`);
    await expect(page.getByTestId('card-connect')).toBeVisible({ timeout: 30000 });
    for (const id of shown) await expect(page.getByTestId(id), `${key} shows ${id}`).toBeVisible();
    for (const id of hidden) await expect(page.getByTestId(id), `${key} hides ${id}`).toHaveCount(0);
    await expect(page.getByTestId('btn-connect')).toBeVisible();
  }
});

test('REQ-UI-132 REQ-FN-123 a connected provider opens the same screen; ticking adds a model, unticking takes it out', async ({ page, request }) => {
  await page.setViewportSize({ width: 1280, height: 900 });
  await openSession(page, request);
  await page.goto('/admin/registry');
  await settle(page);
  await page.getByTestId('open-provider-heygen').click();
  await page.waitForURL(/\/admin\/registry\/provider\/heygen$/);
  await settle(page);
  await expect(page.getByTestId('provider-state')).toHaveText('Connected');
  await expect(page.getByTestId('btn-disconnect')).toBeVisible();

  // Disconnect asks first; Cancel changes nothing.
  await page.getByTestId('btn-disconnect').click();
  await expect(page.getByTestId('disconnect-confirm')).toBeVisible();
  await page.getByTestId('btn-disconnect-cancel').click();
  await expect(page.getByTestId('disconnect-confirm')).toHaveCount(0);
  await expect(page.getByTestId('provider-state')).toHaveText('Connected');

  // The app's own HeyGen model is offered to tick, and is in the list only while ticked.
  await expect(page.getByTestId('tick-heygen-premium')).toBeVisible();
  if (await isTicked(page, 'tick-heygen-premium')) {
    await page.getByTestId('tick-heygen-premium').click();
    await expect.poll(() => isTicked(page, 'tick-heygen-premium'), { timeout: 15000 }).toBeFalsy();
  }
  await page.goto('/admin/registry');
  await settle(page);
  await expect(page.getByTestId('model-heygen-premium')).toHaveCount(0);

  await page.goto('/admin/registry/provider/heygen');
  await expect(page.getByTestId('tick-heygen-premium')).toBeVisible({ timeout: 30000 });
  await settle(page);
  await page.getByTestId('tick-heygen-premium').click();
  await expect.poll(() => isTicked(page, 'tick-heygen-premium'), { timeout: 15000 }).toBeTruthy();
  await page.screenshot({ path: 'tests/.artifacts/night-23nov/provider-heygen-1280.png', fullPage: true });
  await page.goto('/admin/registry');
  await settle(page);
  await expect(page.getByTestId('model-heygen-premium')).toBeVisible();
});

// Owner run of 23 Nov 2026, part 4: "Find a model…" ignored typing on the real Mac app (a component bound with
// @bind-Value:event, so the page never heard the keystrokes). Typed key by key, as a person does.
test('REQ-UI-132 typing in Find a model narrows the list to the models that match', async ({ page, request }) => {
  await page.setViewportSize({ width: 1280, height: 900 });
  await openSession(page, request);
  await page.goto('/admin/registry/provider/heygen');
  await expect(page.getByTestId('tick-heygen-premium')).toBeVisible({ timeout: 30000 });
  await settle(page);
  const filter = page.getByTestId('field-model-filter');
  await filter.click();
  await filter.pressSequentially('zzz-no-such-model', { delay: 30 });
  await expect(page.getByTestId('tick-heygen-premium')).toHaveCount(0, { timeout: 10000 });
  await filter.fill('');
  await filter.pressSequentially('premium', { delay: 30 });
  await expect(page.getByTestId('tick-heygen-premium')).toBeVisible({ timeout: 10000 });
});

test('REQ-UI-133 the text model for scripts and captions is chosen in one place', async ({ page, request }) => {
  await openSession(page, request);
  await page.goto('/admin/registry');
  await settle(page);
  await expect(page.getByTestId('card-text-model')).toBeVisible();
  await expect(page.getByTestId('card-text-model')).toContainText('Text model for scripts and captions');
});

test('REQ-UI-133 only chat models of a connected provider are listed, and none shows as chosen until one is saved', async ({ page, request }) => {
  await request.post('/test/seed/admin-registry'); // Venice connected (a made-up key) with one chat model, and picture models beside it
  await openSession(page, request);
  const box = page.locator('[data-testid="field-text-model"][role="combobox"], [data-testid="field-text-model"] button').first();
  await page.goto('/admin/registry');
  await settle(page);
  await expect(box).toContainText('Choose a text model');
  await expect(box).not.toContainText('Llama');
  await box.click();
  await expect(page.getByRole('option').first()).toBeVisible(); // the list opens a moment after the press
  const options = await page.getByRole('option').allInnerTexts();
  for (const option of options) expect(option).toContain('— Venice');
  expect(options.join('\n')).not.toMatch(/FLUX|HeyGen|Wan/i);
  await page.getByRole('option', { name: /Llama 3\.3 70B/ }).first().click();
  await settle(page);
  await page.goto('/admin/registry');
  await settle(page);
  await expect(box, 'the saved model is still chosen after coming back').toContainText('Llama 3.3 70B');
});

for (const width of [1280, 390]) {
  test(`REQ-UI-127 REQ-UI-113 the user menu opens inside the window at zoom 1.5 and no screen scrolls sideways (${width})`, async ({ page, request }) => {
    await page.setViewportSize({ width, height: 900 });
    await openSession(page, request);
    for (const route of ['/admin/setup/hardware', '/admin/registry', '/admin/registry/provider/new', '/admin/registry/provider/venice', '/admin/policy', '/image', '/video', '/gallery']) {
      await page.goto(route);
      await settle(page);
      await page.evaluate(() => { document.documentElement.style.zoom = '1.5'; });
      await page.waitForTimeout(300);
      const sideways = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
      expect(sideways, `${route} scrolls sideways by ${sideways}px`).toBeLessThanOrEqual(1);
    }
    await page.goto('/admin/setup/hardware');
    await settle(page);
    await page.evaluate(() => { document.documentElement.style.zoom = '1.5'; });
    await page.getByTestId('user-chip').click();
    const item = page.getByTestId('menu-sign-out');
    await expect(item).toBeVisible();
    const box = (await item.boundingBox())!;
    const view = page.viewportSize()!;
    expect(box.x, 'menu starts inside the window').toBeGreaterThanOrEqual(0);
    expect(box.x + box.width, 'menu ends inside the window').toBeLessThanOrEqual(view.width);
    expect(box.y + box.height, 'menu ends above the bottom').toBeLessThanOrEqual(view.height);
    const sideways = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    expect(sideways).toBeLessThanOrEqual(1);
    await page.screenshot({ path: `tests/.artifacts/night-23nov/user-menu-zoom15-${width}.png` });
    await page.keyboard.press('Escape');
  });
}
