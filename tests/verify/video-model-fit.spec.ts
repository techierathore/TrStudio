import { test, expect } from '@playwright/test';
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';
import { choose, cutWords, openSession, optionsOf, settle, typeUntilTaken } from './steps';

// Owner screen check, 17 Nov 2026: Video studio's Model box cut a long model name at 1280 px ("Veo 3.1 Fast image to video — Cloud ·
// Venice"). Every listed name is chosen in turn by clicks, and the closed box must show it whole. The boxes are the library's own
// Select since REQ-UI-150; before that they were native ones.
// Sample data: tests/verify/seed/video-studio.sh (POST /test/seed/video-studio, stand-in user 4242).

for (const vWidth of [1280, 390]) {
  test(`REQ-UI-040 Video studio Model box shows every seeded model name whole @${vWidth}`, async ({ page, request }) => {
    await page.setViewportSize({ width: vWidth, height: 900 });
    // The paid rows are listed only while their provider is connected (REQ-UI-143): the stand-in connects Venice, and nothing leaves this Mac.
    expect((await request.post('/test/seed/venice-stand-in')).ok()).toBeTruthy();
    expect((await request.post('/test/seed/video-studio')).ok()).toBeTruthy();
    await openSession(page, request, 'role=Owner');
    await page.goto('/video');
    await expect(page.getByTestId('video-studio')).toBeVisible({ timeout: 30000 });
    await settle(page);

    // Since REQ-UI-143 the list holds only the models of the place that is chosen: this Mac, then the paid ones with the long names.
    const vLocal = await optionsOf(page, 'field-video-model');
    for (const vName of vLocal) {
      await choose(page, 'field-video-model', vName);
      expect(await cutWords(page.getByTestId('field-video-model')), `"${vName}" in the Model box`).toEqual([]);
    }
    await page.getByTestId('btn-paid').click();
    const vNames = await optionsOf(page, 'field-video-model');
    expect(vLocal.length + vNames.length).toBeGreaterThanOrEqual(4);
    const vVeo = vNames.find((aName) => aName.startsWith('Veo 3.1 Fast image to video'));
    expect(vVeo, `the long seeded name is listed: ${vNames.join(' | ')}`).toBeTruthy();
    for (const vName of vNames) {
      await choose(page, 'field-video-model', vName);
      expect(await cutWords(page.getByTestId('field-video-model')), `"${vName}" in the Model box`).toEqual([]);
    }

    // The provider is still said beside the box: picking a Venice row shows its badge.
    await choose(page, 'field-video-model', vVeo!);
    await expect(page.getByTestId('badge-cloud-venice')).toBeVisible();
    await page.getByTestId('video-model-picker').screenshot({ path: `tests/.artifacts/verify/video-model-box-${vWidth}.png` });
  });
}

// Screen check of 18 Nov 2026: Comparison's Slot A and Slot B cut a long seeded asset name at 390 px.
for (const vWidth of [1280, 390]) {
  test(`REQ-UI-052 Comparison slot boxes show every seeded asset name whole @${vWidth}`, async ({ page, request }) => {
    await guardScreenshots(page);
    await page.setViewportSize({ width: vWidth, height: 900 });
    expect((await request.post('/test/seed/compare')).ok()).toBeTruthy();
    // The compare seed belongs to the stand-in AppManager's user 4242: sign in as that user through Login.
    expect((await request.post('/test/sign-in-mode?mode=fake')).ok()).toBeTruthy();
    try {
      await page.goto('/login');
      await typeUntilTaken(page, [['#email', 'owner@trstudio.test'], ['#pwd', 'made-up-pass-1']], 'sign-in');
      await page.getByTestId('sign-in').click();
      await page.waitForURL((aUrl) => !aUrl.pathname.startsWith('/login'), { timeout: 30000 });
    } finally {
      await request.post('/test/sign-in-mode?mode=file');
    }
    await page.goto('/compare');
    await expect(page.getByTestId('compare-slotbar')).toBeVisible({ timeout: 30000 });
    await settle(page);
    for (const vSlot of [1, 2]) {
      const vNames = await optionsOf(page, `field-${vSlot}`);
      expect(vNames.length).toBeGreaterThan(0);
      for (const vName of vNames) {
        await choose(page, `field-${vSlot}`, vName);
        expect(await cutWords(page.getByTestId(`slot-${vSlot}-box`)), `"${vName}" in slot ${vSlot}`).toEqual([]);
      }
    }
    await page.getByTestId('compare-slotbar').screenshot({ path: `tests/.artifacts/verify/compare-slots-${vWidth}.png` });
  });
}
