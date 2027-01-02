import { test, expect, Page, APIRequestContext } from '@playwright/test';
import * as http from 'node:http';
import { AddressInfo } from 'node:net';
import { choose, optionsOf } from './steps';

// Phase 2 (Venice) headless checks against tests/TrStudio.TestHost, the same TrStudioUI screens and
// in-process engine as the desktop app. No Venice key is used: a stand-in Venice runs inside this
// spec on 127.0.0.1 and answers like Venice's own API (model list, an auth refusal, a generated
// picture), and its address is typed into Registry & providers exactly as an admin would type
// Venice's. The key typed here is a made-up test value, not a secret. Each title starts with its row id.

const GoodKey = 'fake-venice-key-7Qx2';
const WrongKey = 'fake-venice-key-wrong';
const OnePixelPng = 'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==';

const ImageList = {
  data: [
    {
      id: 'fake-pic', type: 'image',
      model_spec: { name: 'Fake Pic', supportsStyleReferences: true, pricing: { generation: { usd: 0.01 } }, constraints: { aspectRatios: ['1:1'] } },
    },
  ],
};
const VideoList = {
  data: [
    {
      id: 'fake-reference-to-video', type: 'video',
      model_spec: { name: 'Fake R2V', constraints: { model_type: 'image-to-video', durations: ['5s', '10s'], resolutions: ['480p'], aspect_ratios: ['16:9'] } },
    },
    {
      id: 'fake-t2v', type: 'video',
      model_spec: { name: 'Fake T2V', constraints: { model_type: 'text-to-video', durations: ['5s'], resolutions: ['480p'], aspect_ratios: ['16:9'] } },
    },
  ],
};

let objServer: http.Server;
let objBaseUrl = '';
// What the stand-in says is on the account; the app sends nothing it cannot pay for.
let objBalanceUsd = 5;
// REQ-FN-052: what Venice's /video/queue received, in order.
const objQueued: Record<string, unknown>[] = [];
// The smallest MP4 header the app accepts as a clip.
const TinyMp4 = Buffer.from([0, 0, 0, 24, 102, 116, 121, 112, 105, 115, 111, 109, 0, 0, 2, 0, 105, 115, 111, 109, 105, 115, 111, 50]);

function send(aResponse: http.ServerResponse, aStatus: number, aBody: unknown) {
  aResponse.writeHead(aStatus, { 'Content-Type': 'application/json' });
  aResponse.end(JSON.stringify(aBody));
}

test.beforeAll(async () => {
  objServer = http.createServer((aRequest, aResponse) => {
    const vUrl = new URL(aRequest.url ?? '/', 'http://127.0.0.1');
    const vAuth = aRequest.headers.authorization;
    // Venice answers a wrong key with 401 and its own text; Fill from Venice sends no key at all.
    if (vAuth && vAuth !== `Bearer ${GoodKey}`) {
      send(aResponse, 401, { error: 'Authentication failed' });
      return;
    }
    if (vUrl.pathname.endsWith('/models')) {
      const vType = vUrl.searchParams.get('type');
      send(aResponse, 200, vType === 'video' ? VideoList : vType === 'image' ? ImageList : { data: [] });
      return;
    }
    // The key check (owner run of 22 Nov 2026): Venice's model list is public, this address is not.
    if (vUrl.pathname.endsWith('/api_keys/rate_limits')) {
      if (!vAuth) { send(aResponse, 401, { error: 'Authentication failed' }); return; }
      send(aResponse, 200, { data: { balances: { USD: objBalanceUsd } } });
      return;
    }
    if (vUrl.pathname.endsWith('/image/generate')) {
      send(aResponse, 200, { id: 'fake-1', images: [OnePixelPng] });
      return;
    }
    if (vUrl.pathname.endsWith('/video/quote')) {
      send(aResponse, 200, { quote: 0.01 });
      return;
    }
    if (vUrl.pathname.endsWith('/video/queue')) {
      let vBody = '';
      aRequest.on('data', (aChunk) => { vBody += aChunk; });
      aRequest.on('end', () => {
        objQueued.push(JSON.parse(vBody || '{}'));
        send(aResponse, 200, { model: 'fake-reference-to-video', queue_id: `q-${objQueued.length}` });
      });
      return;
    }
    if (vUrl.pathname.endsWith('/video/retrieve')) {
      aResponse.writeHead(200, { 'Content-Type': 'video/mp4' });
      aResponse.end(TinyMp4);
      return;
    }
    if (vUrl.pathname.endsWith('/video/complete')) {
      send(aResponse, 200, { success: true });
      return;
    }
    send(aResponse, 404, { error: 'no fake route' });
  });
  await new Promise<void>((aResolve) => objServer.listen(0, '127.0.0.1', () => aResolve()));
  objBaseUrl = `http://127.0.0.1:${(objServer.address() as AddressInfo).port}/api/v1`;
});

test.afterAll(async () => {
  await new Promise<void>((aResolve) => objServer.close(() => aResolve()));
});

// A Blazor Server page re-renders when its interactive connection opens; typing before that is lost.
async function settle(aPage: Page) {
  await aPage.waitForLoadState('networkidle');
  await aPage.waitForTimeout(500);
}

async function typeInto(aPage: Page, aSelector: string, aValue: string) {
  const vField = aPage.locator(aSelector);
  await expect(async () => {
    await vField.fill(aValue);
    await vField.press('Tab');
    await expect(vField).toHaveValue(aValue, { timeout: 2000 });
  }).toPass({ timeout: 30000 });
}

async function openOwnerSession(aPage: Page, aRequest: APIRequestContext) {
  const vResponse = await aRequest.post('/test/session?role=Owner');
  expect(vResponse.ok()).toBeTruthy();
  const vBody = await vResponse.json();
  await aPage.goto('/dev/session');
  await settle(aPage);
  await typeInto(aPage, '#devtoken', vBody.token);
  await expect(aPage.getByTestId('dev-establish')).toBeEnabled({ timeout: 30000 });
  await aPage.getByTestId('dev-establish').click();
  await aPage.waitForURL((aUrl) => !aUrl.pathname.startsWith('/dev/session'), { timeout: 30000 });
}

// Owner run of 22 Nov 2026 (BRD-205): the app knows Venice's address, so the stand-in's address is set
// through the test host's own route, never typed. Venice is connected on its own provider screen.
async function openVenice(aPage: Page) {
  await aPage.goto('/admin/registry/provider/venice');
  await expect(aPage.getByTestId('card-connect')).toBeVisible({ timeout: 30000 });
  await settle(aPage);
}

async function openRegistry(aPage: Page) {
  await aPage.goto('/admin/registry');
  await expect(aPage.getByTestId('btn-add-provider')).toBeVisible({ timeout: 30000 });
  await settle(aPage);
}

// Points Venice at the stand-in, pastes a key and presses Connect (save, test, switch on when it passes).
async function saveVenice(aPage: Page, aKey: string, aRequest?: APIRequestContext) {
  if (aRequest) {
    const vSet = await aRequest.post(`/test/provider-address?provider=venice&address=${encodeURIComponent(objBaseUrl)}`);
    expect(vSet.ok()).toBeTruthy();
  }
  await openVenice(aPage);
  await typeInto(aPage, '[data-testid=field-provider-key]', aKey);
  await aPage.getByTestId('btn-connect').click();
  await expect(aPage.getByTestId('connect-result')).toBeVisible({ timeout: 30000 });
  await settle(aPage);
}

async function noCircuitCrash(aPage: Page) {
  await expect(aPage.locator('#blazor-error-ui'), 'the page crashed (Blazor "An unhandled error has occurred")').toBeHidden();
}

const Names: Record<string, string> = { 'fake-pic': 'Fake Pic', 'fake-reference-to-video': 'Fake R2V', 'fake-t2v': 'Fake T2V' };

// Ticks one model of Venice's own list on the Venice screen (BRD-207, one searchable list since REQ-UI-147); the app fills its settings.
async function addVeniceRow(aPage: Page, aProviderModelId: string) {
  await openVenice(aPage);
  await noCircuitCrash(aPage);
  const vChosen = aPage.getByTestId(`chosen-${aProviderModelId}`);
  if (!(await vChosen.isVisible())) {
    await aPage.getByTestId('field-model-picker').click();
    await aPage.getByRole('option', { name: Names[aProviderModelId] }).first().click();
    await aPage.keyboard.press('Escape');
  }
  await expect(vChosen).toBeVisible({ timeout: 30000 });
  await settle(aPage);
}

async function registryRow(aRequest: APIRequestContext, aId: string) {
  const vResponse = await aRequest.get(`/test/registry-model?id=${aId}`);
  expect(vResponse.ok(), `registry row ${aId}`).toBeTruthy();
  return (await vResponse.json()).model;
}

test('REQ-FN-075 Venice key saved on its own screen, address never typed, key masked', async ({ page, request }) => {
  await openOwnerSession(page, request);
  await saveVenice(page, GoodKey, request);
  await noCircuitCrash(page);
  await expect(page.getByTestId('connect-result')).toContainText('Connected');
  await page.reload();
  await openVenice(page);
  await expect(page.getByTestId('field-provider-address')).toHaveCount(0);
  const vKey = page.getByTestId('field-provider-key');
  await expect(vKey).toHaveValue('');
  const vPlaceholder = (await vKey.getAttribute('placeholder')) ?? '';
  expect(vPlaceholder).toContain('7Qx2');
  expect(vPlaceholder).not.toContain(GoodKey);
  expect(await page.content()).not.toContain(GoodKey);
});

test('REQ-UI-083 REQ-FN-122 Connect says plainly why a key is refused and switches on only when it passes', async ({ page, request }) => {
  await openOwnerSession(page, request);
  await saveVenice(page, WrongKey, request);
  await expect(page.getByTestId('connect-result')).toContainText('Venice refused this key', { timeout: 30000 });
  await expect(page.getByTestId('provider-state')).toHaveText('Not connected');
  await typeInto(page, '[data-testid=field-provider-key]', GoodKey);
  await page.getByTestId('btn-connect').click();
  await expect(page.getByTestId('connect-result')).toContainText('Connected', { timeout: 30000 });
  await expect(page.getByTestId('provider-state')).toHaveText('Connected');
});

test('REQ-UI-097 REQ-UI-131 ticking a Venice model fills its task, abilities, durations and sizes from Venice', async ({ page, request }) => {
  await openOwnerSession(page, request);
  await saveVenice(page, GoodKey, request);
  await addVeniceRow(page, 'fake-reference-to-video');
  const vRow = await registryRow(request, 'venice-fake-reference-to-video');
  expect(vRow.takesReferencePicture).toBeTruthy();
  expect(vRow.keepsFixedCharacter).toBeTruthy();
  const vParams = Object.fromEntries((vRow.params as { key: string; values: string[] }[]).map((aParam) => [aParam.key, aParam.values]));
  expect(vParams['duration']).toEqual(['5s', '10s']);
  expect(vParams['resolution']).toEqual(['480p']);
  expect(vParams['aspectRatio']).toEqual(['16:9']);
  // The settings table is closed under Advanced, never open on the screen.
  expect(await page.getByTestId('advanced').getAttribute('open')).toBeNull();
});

test('REQ-UI-084 REQ-UI-128 a ticked Venice model lists under Venice on Registry & Providers', async ({ page, request }) => {
  await openOwnerSession(page, request);
  await saveVenice(page, GoodKey, request);
  await addVeniceRow(page, 'fake-reference-to-video');
  await openRegistry(page);
  await expect(page.getByTestId('provider-card-venice')).toContainText('Fake R2V', { timeout: 15000 });
});

test('REQ-FN-077 reference picture and fixed character remain after reload', async ({ page, request }) => {
  await openOwnerSession(page, request);
  await saveVenice(page, GoodKey, request);
  await addVeniceRow(page, 'fake-reference-to-video');
  await page.reload();
  await openVenice(page);
  await expect(page.getByTestId('chosen-fake-reference-to-video')).toBeVisible({ timeout: 30000 });
  const vRow = await registryRow(request, 'venice-fake-reference-to-video');
  expect(vRow.takesReferencePicture).toBeTruthy();
  expect(vRow.keepsFixedCharacter).toBeTruthy();
});

test('REQ-UI-085 Image studio lists an enabled Venice picture row badged Cloud · Venice', async ({ page, request }) => {
  await openOwnerSession(page, request);
  await saveVenice(page, GoodKey, request);
  await addVeniceRow(page, 'fake-pic');
  await page.goto('/image');
  await expect(page.getByTestId('image-studio')).toBeVisible({ timeout: 30000 });
  await settle(page);
  expect((await optionsOf(page, 'field-1')).filter((aName) => aName === 'Fake Pic — Cloud · Venice')).toHaveLength(1);
});

test('REQ-UI-096 picking a Venice model shows the sent-to-Venice notice', async ({ page, request }) => {
  await openOwnerSession(page, request);
  await saveVenice(page, GoodKey, request);
  await addVeniceRow(page, 'fake-pic');
  await page.goto('/image');
  await expect(page.getByTestId('image-studio')).toBeVisible({ timeout: 30000 });
  await settle(page);
  await choose(page, 'field-1', 'Fake Pic — Cloud · Venice');
  await expect(page.getByTestId('alert-sent-to-venice')).toContainText('Your prompt and pictures are sent to Venice.');
  await expect(page.getByTestId('badge-cloud-venice')).toBeVisible();
});

test('REQ-UI-086 generating with a Venice model shows Venice picture in a result tile', async ({ page, request }) => {
  await openOwnerSession(page, request);
  await saveVenice(page, GoodKey, request);
  await addVeniceRow(page, 'fake-pic');
  await page.goto('/image');
  await expect(page.getByTestId('image-studio')).toBeVisible({ timeout: 30000 });
  await settle(page);
  await choose(page, 'field-1', 'Fake Pic — Cloud · Venice');
  const vPrompt = page.getByTestId('field-prompt');
  await vPrompt.fill('a small red apple');
  await vPrompt.press('Tab');
  await page.getByTestId('btn-generate').click();
  const vTile = page.getByTestId('result-tile').filter({ has: page.getByTestId('badge-result-venice') });
  await expect(vTile.first()).toBeVisible({ timeout: 60000 });
  await expect(vTile.first().getByTestId('result-picture')).toBeVisible();
});

test('REQ-FN-085 with too little money on the account nothing is sent, and the page says whose money it is', async ({ page, request }) => {
  objBalanceUsd = 0;
  try {
    await openOwnerSession(page, request);
    await saveVenice(page, GoodKey, request);
    await addVeniceRow(page, 'fake-pic');
    await page.goto('/image');
    await expect(page.getByTestId('image-studio')).toBeVisible({ timeout: 30000 });
    await settle(page);
    await choose(page, 'field-1', 'Fake Pic — Cloud · Venice');
    await typeInto(page, '[data-testid=field-prompt]', 'a small red apple');
    await page.getByTestId('btn-generate').click();
    const vAlert = page.getByTestId('alert-over-cap');
    await expect(vAlert).toContainText('Not enough money with the provider', { timeout: 30000 });
    await expect(vAlert).toContainText('your Venice balance is 0.00 USD');
    await expect(vAlert).not.toContainText('Monthly spend cap');

    // Video studio says the same in its short message.
    await addVeniceRow(page, 'fake-t2v');
    await page.goto('/video');
    await expect(page.getByTestId('video-studio')).toBeVisible({ timeout: 30000 });
    await settle(page);
    await page.getByTestId('btn-text-video').click();
    await page.getByTestId('btn-paid').click();
    await choose(page, 'field-video-model', 'Fake T2V (Venice)');
    await page.getByTestId('video-studio').locator('textarea').first().fill('a small red apple rolls over a table');
    await page.keyboard.press('Tab');
    const vSentBefore = objQueued.length;
    await page.getByRole('button', { name: /^Generate/ }).first().click();
    await expect(page.getByText('Not enough money with the provider')).toBeVisible({ timeout: 30000 });
    await expect(page.getByText('your Venice balance is 0.00 USD')).toBeVisible();
    await expect(page.getByText('Over the cap')).toHaveCount(0);
    expect(objQueued.length).toBe(vSentBefore);
  } finally {
    objBalanceUsd = 5;
  }
});

test('REQ-UI-089 Text to video lists Venice text-to-video rows badged', async ({ page, request }) => {
  await openOwnerSession(page, request);
  await saveVenice(page, GoodKey, request);
  await addVeniceRow(page, 'fake-t2v');
  await page.goto('/video');
  await expect(page.getByTestId('video-studio')).toBeVisible({ timeout: 30000 });
  await settle(page);
  await page.getByTestId('btn-text-video').click();
  await page.getByTestId('btn-paid').click();
  const vModels = await optionsOf(page, 'field-video-model');
  expect(vModels.filter((aName) => aName === 'Fake T2V (Venice)')).toHaveLength(1);
  expect(vModels.filter((aName) => aName.includes('Fake R2V'))).toHaveLength(0);
});

test('REQ-UI-091 Image to video lists only image-to-video rows', async ({ page, request }) => {
  await openOwnerSession(page, request);
  await saveVenice(page, GoodKey, request);
  await addVeniceRow(page, 'fake-reference-to-video');
  await addVeniceRow(page, 'fake-t2v');
  await page.goto('/video');
  await expect(page.getByTestId('video-studio')).toBeVisible({ timeout: 30000 });
  await settle(page);
  await page.getByTestId('btn-text-video').click();
  await page.getByTestId('btn-image-video').click();
  await page.getByTestId('btn-paid').click();
  const vModels = await optionsOf(page, 'field-video-model');
  expect(vModels.filter((aName) => aName === 'Fake R2V (Venice)')).toHaveLength(1);
  expect(vModels.filter((aName) => aName.includes('Fake T2V'))).toHaveLength(0);
});

// REQ-FN-052 (owner run of 17 Nov 2026): the frames pinned on Video studio reach the model. Before, only
// their file names were sent and Venice got no picture at all.
const RedPng = 'iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAIAAAD91JpzAAAAFklEQVR4nGP8z8DAwMDAxMDAwMDAAAANHQEDasKb6QAAAABJRU5ErkJggg==';
test('REQ-FN-052 pinned first and last frames reach Venice as the start and end pictures', async ({ page, request }) => {
  await openOwnerSession(page, request);
  await saveVenice(page, GoodKey, request);
  await addVeniceRow(page, 'fake-reference-to-video');
  await page.goto('/video');
  await expect(page.getByTestId('video-studio')).toBeVisible({ timeout: 30000 });
  await settle(page);
  const vFrames = page.getByTestId('card-conditioning-frames').locator('input[type=file]');
  await vFrames.nth(0).setInputFiles({ name: 'start.png', mimeType: 'image/png', buffer: Buffer.from(OnePixelPng, 'base64') });
  await vFrames.nth(1).setInputFiles({ name: 'end.png', mimeType: 'image/png', buffer: Buffer.from(RedPng, 'base64') });
  await expect(page.getByTestId('card-conditioning-frames')).toContainText('start.png');
  await expect(page.getByTestId('card-conditioning-frames')).toContainText('end.png');
  await page.getByTestId('btn-paid').click();
  await choose(page, 'field-video-model', 'Fake R2V (Venice)');
  const vBefore = objQueued.length;
  await page.getByRole('button', { name: 'Generate from frame' }).click();
  await expect.poll(() => objQueued.length, { timeout: 30000 }).toBeGreaterThan(vBefore);
  const vSent = objQueued[objQueued.length - 1];
  expect(String(vSent['image_url'])).toBe(`data:image/png;base64,${OnePixelPng}`);
  expect(String(vSent['end_image_url'])).toBe(`data:image/png;base64,${RedPng}`);
});
