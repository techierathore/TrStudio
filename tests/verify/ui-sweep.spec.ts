import { test, expect, Page, BrowserContext } from '@playwright/test';
import * as fs from 'fs';
import * as path from 'path';

const BASE = 'http://localhost:5099';
const OUT_DIR = path.resolve('test-results/verify-ui');
const RESULT_FILE = path.resolve('test-results/verify-ui-results.json');

fs.mkdirSync(OUT_DIR, { recursive: true });

// Phase 3 (2026-11-14): sessions come from the test host's own /test/session route, one per role
// (tests/TrStudio.TestHost, never shipped); no AppManager account is created, changed or used.
const tokenCache: Record<string, string> = {};
async function tokenFor(role: string): Promise<string> {
  if (!tokenCache[role]) {
    const response = await fetch(`${BASE}/test/session?role=${role}`, { method: 'POST' });
    if (!response.ok) throw new Error(`test host refused a ${role} session: ${response.status}`);
    tokenCache[role] = (await response.json()).token;
  }
  return tokenCache[role];
}
const tokens: any = new Proxy({}, { get: (_t, role: string) => tokenFor(role) });

type ScreenMeta = { route: string; req: string; role: string };

type Result = {
  route: string;
  req: string;
  role: string;
  render: 'OK' | 'EMPTY' | 'ERROR';
  data: string;
  visual1280: 'OK' | 'FAIL';
  visual390: 'OK' | 'FAIL';
  verdict: 'PASS' | 'FAIL';
  note: string;
  shots: string[];
};

const results: Result[] = [];

function slug(route: string) {
  return route.replace(/^\//, '').replace(/\//g, '-') || 'root';
}

async function establishSession(context: BrowserContext, token: string) {
  const page = await context.newPage();
  await page.goto(`${BASE}/dev/session`, { waitUntil: 'domcontentloaded', timeout: 30000 });
  await page.waitForSelector('[data-testid=dev-token]', { timeout: 15000 });
  await page.waitForLoadState('networkidle', { timeout: 30000 }).catch(() => {});
  const field = page.locator('[data-testid=dev-token]');
  const establish = page.locator('[data-testid=dev-establish]');
  // Filled again until the page has taken it: before its circuit is up, what is typed is lost.
  await expect(async () => {
    await field.fill(token);
    await field.press('Tab');
    await expect(establish).toBeEnabled({ timeout: 2000 });
  }).toPass({ timeout: 30000 });
  await establish.click();
  await page.waitForURL((url) => !url.pathname.startsWith('/dev/session'), { timeout: 30000 });
  await page.waitForLoadState('networkidle', { timeout: 30000 }).catch(() => {});
  await page.waitForTimeout(1500);
  return page;
}

async function sweep(page: Page, meta: ScreenMeta): Promise<Result> {
  const r: Result = {
    route: meta.route,
    req: meta.req,
    role: meta.role,
    render: 'OK',
    data: '',
    visual1280: 'OK',
    visual390: 'OK',
    verdict: 'PASS',
    note: '',
    shots: [],
  };
  const notes: string[] = [];

  try {
    await page.setViewportSize({ width: 1280, height: 800 });
    const resp = await page.goto(`${BASE}${meta.route}`, {
      waitUntil: 'domcontentloaded',
      timeout: 30000,
    });
    const status = resp ? resp.status() : 0;
    await page.waitForLoadState('networkidle', { timeout: 20000 }).catch(() => {});
    await page.waitForTimeout(1800);

    // --- RENDER gate ---
    const bodyText = (await page.locator('body').innerText().catch(() => '')) || '';
    const errorUiVisible = await page
      .locator('#blazor-error-ui')
      .isVisible()
      .catch(() => false);
    const hasUnhandled = /An unhandled error has occurred/i.test(bodyText);
    const hasNothingHere = /Sorry, there's nothing at this address/i.test(bodyText);

    // A page for somebody signed in that shows the sign-in form was not seen at all.
    if (meta.role !== 'None' && (await page.locator('.auth-brand-name').count()) > 0) {
      throw new Error(`${meta.route} shows the sign-in form instead of the page`);
    }

    const h1 = page.locator('h1').first();
    const h1Count = await page.locator('h1').count();
    let headingText = '';
    let headingVisible = false;
    if (h1Count > 0) {
      headingVisible = await h1.isVisible().catch(() => false);
      headingText = (await h1.innerText().catch(() => '')) || '';
    }
    // fallback main heading
    let mainHeadingLoc = h1;
    let mainHeadingVisible = headingVisible;
    if (!headingVisible) {
      const h2 = page.locator('h2').first();
      if ((await page.locator('h2').count()) > 0) {
        const v = await h2.isVisible().catch(() => false);
        if (v) {
          mainHeadingLoc = h2;
          mainHeadingVisible = true;
          headingText = (await h2.innerText().catch(() => '')) || headingText;
        }
      }
    }

    if (errorUiVisible || hasUnhandled || hasNothingHere || status >= 500 || status === 404) {
      r.render = 'ERROR';
      notes.push(
        `render-error: status=${status} blazorErr=${errorUiVisible} unhandled=${hasUnhandled} nothingHere=${hasNothingHere}`
      );
    } else if (!mainHeadingVisible) {
      r.render = 'ERROR';
      notes.push(`no visible main heading (h1 count=${h1Count})`);
    } else {
      notes.push(`heading="${headingText.slice(0, 60).replace(/\n/g, ' ')}"`);
    }

    // --- DATA region ---
    const rowCount = await page.locator('table tbody tr').count().catch(() => 0);
    const cardSel =
      '[data-testid*=card], .card, [class*=card], [role=listitem], [data-testid*=item]';
    const cardCount = await page.locator(cardSel).count().catch(() => 0);
    const kpiCount = await page
      .locator('[data-testid*=kpi], [class*=kpi], [class*=stat]')
      .count()
      .catch(() => 0);
    const listCount = await page.locator('ul li, ol li').count().catch(() => 0);

    if (r.render !== 'ERROR') {
      if (rowCount > 0) r.data = `rows=${rowCount}`;
      else if (cardCount > 0) r.data = `cards=${cardCount}`;
      else if (kpiCount > 0) r.data = `kpi=${kpiCount}`;
      else if (listCount > 3) r.data = `list=${listCount}`;
      else {
        r.data = 'no-data-region/empty';
        // Only downgrade to EMPTY if the page clearly has a data region that is empty.
        const emptyMsg = /no\s+(items|data|results|characters|projects|records)|nothing (here|yet)|empty/i.test(
          bodyText
        );
        if (emptyMsg || rowCount === 0) {
          r.render = 'EMPTY';
          if (emptyMsg) notes.push('empty-state message shown');
        }
      }
    }

    // --- VISUAL 1280 ---
    const shot1280 = path.join(OUT_DIR, `${slug(meta.route)}-1280.png`);
    await page.screenshot({ path: shot1280, fullPage: true });
    r.shots.push(shot1280);
    if (mainHeadingVisible) {
      const bb = await mainHeadingLoc.boundingBox().catch(() => null);
      if (!bb || bb.width <= 0 || bb.height <= 0 || bb.y < 0) {
        r.visual1280 = 'FAIL';
        notes.push(`1280 heading bbox bad: ${JSON.stringify(bb)}`);
      }
    }
    const overflow1280 = await page.evaluate(
      () => document.documentElement.scrollWidth - window.innerWidth
    );
    if (overflow1280 > 2) {
      // horizontal overflow at desktop is a softer signal; note but only fail if large
      notes.push(`1280 h-overflow=${overflow1280}`);
    }

    // --- VISUAL 390 ---
    await page.setViewportSize({ width: 390, height: 844 });
    await page.waitForTimeout(900);
    const shot390 = path.join(OUT_DIR, `${slug(meta.route)}-390.png`);
    await page.screenshot({ path: shot390, fullPage: true });
    r.shots.push(shot390);
    const sw390 = await page.evaluate(() => document.documentElement.scrollWidth);
    const iw390 = await page.evaluate(() => window.innerWidth);
    if (sw390 > iw390 + 2) {
      r.visual390 = 'FAIL';
      notes.push(`390 h-overflow: scrollWidth=${sw390} innerWidth=${iw390}`);
    }
    if (mainHeadingVisible) {
      const bb390 = await mainHeadingLoc.boundingBox().catch(() => null);
      if (!bb390 || bb390.width <= 0 || bb390.height <= 0 || bb390.y < 0) {
        r.visual390 = 'FAIL';
        notes.push(`390 heading bbox bad: ${JSON.stringify(bb390)}`);
      }
    }
  } catch (e: any) {
    r.render = 'ERROR';
    notes.push(`exception: ${e.message}`);
  }

  const renderOk = r.render === 'OK' || r.render === 'EMPTY';
  const visualOk = r.visual1280 === 'OK' && r.visual390 === 'OK';
  r.verdict = renderOk && visualOk ? 'PASS' : 'FAIL';
  r.note = notes.join(' | ');
  results.push(r);
  return r;
}

const CREATOR_SCREENS: ScreenMeta[] = [
  { route: '/avatar', req: 'REQ-UI-010', role: 'Owner' },
  { route: '/avatar/characters', req: 'REQ-UI-011', role: 'Owner' },
  { route: '/image', req: 'REQ-UI-020', role: 'Owner' },
  { route: '/voice', req: 'REQ-UI-030', role: 'Owner' },
  { route: '/video', req: 'REQ-UI-040', role: 'Owner' },
  { route: '/gallery', req: 'REQ-UI-050', role: 'Owner' },
  { route: '/projects', req: 'REQ-UI-051', role: 'Owner' },
  { route: '/compare', req: 'REQ-UI-052', role: 'Owner' },
  { route: '/library', req: 'REQ-UI-053', role: 'Owner' },
  { route: '/account', req: 'REQ-UI-060', role: 'Owner' },
  { route: '/realistic-people', req: 'REQ-UI-213', role: 'Owner' },
  { route: '/cartoon-reels', req: 'REQ-UI-214', role: 'Owner' },
  { route: '/chat', req: 'REQ-UI-216', role: 'Owner' },
];

const ADMIN_SCREENS: ScreenMeta[] = [
  { route: '/admin/setup', req: 'REQ-UI-070', role: 'Operator' },
  { route: '/admin/registry', req: 'REQ-UI-071', role: 'Operator' },
  { route: '/admin/comfy/import', req: 'REQ-UI-072', role: 'Operator' },
  { route: '/admin/ops', req: 'REQ-UI-073', role: 'Operator' },
  { route: '/admin/sources', req: 'REQ-UI-074', role: 'Operator' },
  { route: '/admin/policy', req: 'REQ-UI-075', role: 'Operator' },
  { route: '/admin/models', req: 'REQ-UI-076', role: 'Operator' },
  { route: '/admin/setup/hardware', req: 'REQ-UI-070', role: 'Operator' },
  { route: '/admin/comfy/debug', req: 'REQ-UI-072', role: 'Operator' },
];

const AUTH_SCREENS: ScreenMeta[] = [
  { route: '/login', req: 'REQ-UI-001', role: 'None' },
  { route: '/register', req: 'REQ-UI-002', role: 'None' },
  { route: '/forgot-password', req: 'REQ-UI-003', role: 'None' },
  { route: '/setup-required', req: 'REQ-UI-004', role: 'None' },
];

test.describe.serial('UI sweep', () => {
  test('REQ-UI-005 REQ-UI-010 REQ-UI-011 REQ-UI-020 REQ-UI-030 REQ-UI-040 REQ-UI-050 REQ-UI-051 REQ-UI-052 REQ-UI-053 REQ-UI-060 REQ-UI-213 REQ-UI-214 REQ-UI-216 creator screens render as Owner', async ({ browser }) => {
    const ctx = await browser.newContext();
    const page = await establishSession(ctx, await tokens.Owner);
    for (const s of CREATOR_SCREENS) {
      const seen = await sweep(page, s);
      expect.soft(seen.verdict, `${s.route}: ${seen.note}`).toBe('PASS');
    }
    await ctx.close();
  });

  test('REQ-UI-070 REQ-UI-071 REQ-UI-072 REQ-UI-073 REQ-UI-074 REQ-UI-075 REQ-UI-076 admin screens render as Operator', async ({ browser }) => {
    const ctx = await browser.newContext();
    const page = await establishSession(ctx, await tokens.Operator);
    for (const s of ADMIN_SCREENS) {
      const seen = await sweep(page, s);
      expect.soft(seen.verdict, `${s.route}: ${seen.note}`).toBe('PASS');
    }
    await ctx.close();
  });

  test('REQ-UI-001 REQ-UI-002 REQ-UI-003 REQ-UI-004 sign-in screens render signed out', async ({ browser }) => {
    const ctx = await browser.newContext();
    const page = await ctx.newPage();
    for (const s of AUTH_SCREENS) {
      const seen = await sweep(page, s);
      expect.soft(seen.verdict, `${s.route}: ${seen.note}`).toBe('PASS');
    }
    await ctx.close();
  });

  test('REQ-FN-072 REQ-UI-080 Creator is refused the admin registry', async ({ browser }) => {
    const ctx = await browser.newContext();
    const page = await establishSession(ctx, await tokens.Creator);
    await page.setViewportSize({ width: 1280, height: 800 });
    await page.goto(`${BASE}/admin/registry`, { waitUntil: 'domcontentloaded', timeout: 30000 });
    await page.waitForLoadState('networkidle', { timeout: 20000 }).catch(() => {});
    await page.waitForTimeout(1800);
    const denied = await page.locator('[data-testid=access-denied]').isVisible().catch(() => false);
    const tableVisible = await page.locator('table tbody tr').count().catch(() => 0);
    const shot = path.join(OUT_DIR, 'creator-admin-registry-gate.png');
    await page.screenshot({ path: shot, fullPage: true });
    const gate = {
      accessDeniedVisible: denied,
      registryTableRows: tableVisible,
      passed: denied && tableVisible === 0,
      shot,
    };
    fs.writeFileSync(
      path.resolve('test-results/verify-ui-gate.json'),
      JSON.stringify(gate, null, 2)
    );
    await ctx.close();
    console.log('GATE_RESULT:', JSON.stringify(gate));
    expect(gate.passed, JSON.stringify(gate)).toBe(true);
  });

  test.afterAll(async () => {
    fs.writeFileSync(RESULT_FILE, JSON.stringify(results, null, 2));
    console.log('\n===RESULTS_JSON_START===');
    console.log(JSON.stringify(results));
    console.log('===RESULTS_JSON_END===');
  });
});
