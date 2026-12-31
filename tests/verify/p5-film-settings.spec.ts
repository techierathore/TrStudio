import { test, expect } from '@playwright/test';

test('REQ-UI-204 Admin tables validate and persist; new creators inherit the default', async ({page}) => {
  const session = await page.request.post(`/test/session?role=Owner&userId=film-admin-${Date.now()}`);
  const {token} = await session.json();
  await page.goto('/dev/session');
  await page.waitForLoadState('networkidle');
  await page.locator('#devtoken').fill(token);
  await page.locator('#devtoken').press('Tab');
  await page.getByTestId('dev-establish').click();
  await page.waitForURL(url => !url.pathname.startsWith('/dev/session'));
  const hardware = async () => {
    await page.goto('/admin/setup/hardware');
    await page.waitForLoadState('networkidle');
    await page.getByTestId('film-settings').locator('summary').click();
  };
  await hardware();
  const cameras = page.locator('#film-Cameras');
  const initial = await cameras.inputValue();
  const save = page.getByTestId('film-save');
  try {
    await cameras.fill('Studio = portrait\nStudio = duplicate');
    await save.click();
    await expect(page.getByTestId('film-settings')).toContainText('unique name');
    await cameras.fill('Studio = portrait');
    await page.getByTestId('film-look').selectOption('cartoon');
    await save.click();
    await expect(page.getByTestId('film-settings')).toContainText('Film settings saved.');
    await page.goto('/cartoon-reels');
    await expect(page.getByTestId('film-look')).toHaveValue('cartoon');
    await page.getByTestId('film-look').selectOption('live');
    await hardware();
    await expect(cameras).toHaveValue('Studio = portrait');
    await expect(page.getByTestId('film-look')).toHaveValue('cartoon');
  } finally {
    await hardware();
    await cameras.fill(initial);
    await page.getByTestId('film-look').selectOption('live');
    await save.click();
    await expect(page.getByTestId('film-settings')).toContainText('Film settings saved.');
  }
});
