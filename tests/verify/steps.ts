import { expect, type APIRequestContext, type Locator, type Page } from '@playwright/test';
import { guardScreenshots } from '../../.tfcore/utils/tf-secret-mask.mjs';

// The steps many checks share, as the pages are today (1 January 2027).

/**
 * Types into fields until the page has taken the words. On the test host a page is drawn before it is connected, and what is typed
 * before that is lost: the words stand in the field and the button stays grey. The Mac app has no such moment.
 */
export async function typeUntilTaken(page: Page, fields: [selector: string, value: string][], button: string) {
  await page.waitForLoadState('networkidle');
  await expect(async () => {
    for (const [selector, value] of fields) {
      const field = page.locator(selector);
      await field.fill('');
      await field.fill(value);
      await field.press('Tab');
      await expect(field).toHaveValue(value, { timeout: 2000 });
    }
    await expect(page.getByTestId(button)).toBeEnabled({ timeout: 2000 });
  }).toPass({ timeout: 30000 });
}

/** Opens a session of the test host. No real account is used. */
export async function openSession(page: Page, request: APIRequestContext, query = 'role=Owner&userId=4242') {
  await guardScreenshots(page);
  const response = await request.post(`/test/session?${query}`);
  expect(response.ok()).toBeTruthy();
  const { token } = await response.json();
  await page.goto('/dev/session');
  await typeUntilTaken(page, [['#devtoken', token]], 'dev-establish');
  await page.getByTestId('dev-establish').click();
  await page.waitForURL((url) => !url.pathname.startsWith('/dev/session'), { timeout: 30000 });
}

/** Waits until a page is drawn and connected. */
export async function settle(page: Page) {
  await page.waitForLoadState('networkidle');
  await page.waitForTimeout(500);
}

/** What an open list of the app shows. A plain HTML list on the same page has options too, but not this mark. */
const offered = (page: Page) => page.locator('[role=option]');

/** Opens one of the app's lists. */
async function openList(page: Page, testId: string): Promise<Locator> {
  const field = page.getByTestId(testId);
  const box = (await field.getAttribute('role')) === 'combobox' ? field : field.getByRole('combobox').first();
  await expect(box).toBeEnabled({ timeout: 30000 });
  await expect(async () => {
    if ((await offered(page).count()) === 0) await box.click();
    await expect(offered(page).first()).toBeVisible({ timeout: 2000 });
  }).toPass({ timeout: 20000 });
  return box;
}

/** What a list offers, in its order. The list is closed again. */
export async function optionsOf(page: Page, testId: string): Promise<string[]> {
  await openList(page, testId);
  const names = (await offered(page).allInnerTexts()).map((name) => name.trim());
  await page.keyboard.press('Escape');
  await expect(offered(page)).toHaveCount(0);
  return names;
}

/** Chooses from a list by clicks, and waits until the closed box shows the choice. */
export async function choose(page: Page, testId: string, name: string) {
  const box = await openList(page, testId);
  await offered(page).and(page.getByRole('option', { name, exact: true })).first().click();
  await expect(offered(page)).toHaveCount(0);
  await expect(box).toContainText(name);
}

/** The parts of an element whose words do not fit: cut off by the element, or drawn over its edge. Empty when everything can be read. */
export async function cutWords(element: Locator): Promise<string[]> {
  return element.evaluate((root) => {
    const edge = root.getBoundingClientRect();
    const cut: string[] = [];
    for (const part of [root, ...Array.from(root.querySelectorAll('*'))] as HTMLElement[]) {
      if (part.tagName === 'STYLE' || part.tagName === 'SCRIPT') continue;
      const own = Array.from(part.childNodes).filter((node) => node.nodeType === Node.TEXT_NODE && (node.textContent ?? '').trim());
      if (own.length === 0) continue;
      const style = getComputedStyle(part);
      const hides = style.overflowX !== 'visible' || style.overflowY !== 'visible';
      if (hides && (part.scrollWidth > part.clientWidth + 1 || part.scrollHeight > part.clientHeight + 1)) cut.push(`cut: ${part.textContent}`);
      const range = document.createRange();
      range.selectNodeContents(part);
      const drawn = range.getBoundingClientRect();
      if (drawn.right > edge.right + 1 || drawn.left < edge.left - 1 || drawn.bottom > edge.bottom + 1 || drawn.top < edge.top - 1) cut.push(`over the edge: ${part.textContent}`);
    }
    return cut;
  });
}
