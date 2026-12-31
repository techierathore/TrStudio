import { expect, type Page } from '@playwright/test';

// REQ-UI-192: Hardware & Setup keeps a list of ComfyUI servers. A test that used to type into the one address box now
// opens the server form (Edit on the first server, else Add a server), types the address and presses Save and test.
// The address is whatever the test passes in (a fake ComfyUI the test started); nothing here is a fixed address.
export async function openServerForm(page: Page) {
  await page.goto('/admin/setup/hardware');
  await expect(page.getByTestId('card-comfyui-address')).toBeVisible({ timeout: 30000 });
  await page.waitForLoadState('networkidle');
  const edit = page.locator('[data-testid^="btn-edit-server-"]').first();
  if (await edit.count() > 0) {
    await edit.click();
  } else {
    if (!(await page.getByTestId('form-server').isVisible())) {
      await page.getByTestId('btn-add-server').click();
    }
    await page.getByTestId('input-server-name').fill('Test server');
  }
  await expect(page.getByTestId('form-server')).toBeVisible({ timeout: 10000 });
}

/** Types the address into the server form and saves; the result line then shows the test's answer. */
export async function saveServerAddress(page: Page, address: string) {
  await openServerForm(page);
  await page.getByTestId('input-comfyui-address').fill(address);
  await page.getByTestId('btn-connect-comfyui').click();
}

/** Saves the address and waits for "<name> answers (ComfyUI <version>)". */
export async function connectServer(page: Page, address: string, version = '0.3.99') {
  await saveServerAddress(page, address);
  await expect(page.getByTestId('text-comfyui-result')).toContainText(`answers (ComfyUI ${version})`, { timeout: 20000 });
}
