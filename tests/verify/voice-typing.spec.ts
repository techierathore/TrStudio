import { test, expect, type APIRequestContext } from '@playwright/test';
import { openSession, settle } from './steps';

// REQ-FN-193: a person clicks into "Text to speak", types a Hindi line with the keyboard and presses Generate voice. The very words typed reach the
// voice, once; an empty box sends nothing. The voice is the test host's stand-in (ENGINES=stand-in): it keeps no clip, so the player is not checked here.

const LINE = 'नमस्ते। आज गाँव में रोशनी है।';

/** The lines the stand-in voice was asked to say so far. */
const spoken = async (request: APIRequestContext) => ((await (await request.get('/test/stand-in')).json()) as { spoken: { text: string }[] }).spoken.map((line) => line.text);

test.beforeAll(async ({ request }) => {
  test.skip((await request.get('/test/stand-in')).status() !== 200, 'This host has no stand-in voice.');
});

for (const width of [1280, 390]) {
  test(`REQ-FN-193 a Hindi line typed by keyboard in Voice Studio is the line that is spoken, at ${width}`, async ({ page, request }) => {
    await page.setViewportSize({ width, height: 900 });
    await openSession(page, request, `role=Owner&userId=voice-typing-${width}-${Date.now()}`);
    await page.goto('/voice');
    await settle(page);

    const before = (await spoken(request)).length;
    await page.getByTestId('btn-generate-voice').click();
    await expect(page.getByText('Enter some text to speak.')).toBeVisible();
    expect((await spoken(request)).length).toBe(before);

    const box = page.getByTestId('field-3');
    await box.click();
    await page.keyboard.type(LINE, { delay: 30 });
    await expect(box).toHaveValue(LINE);
    await expect(page.getByText(`${LINE.length} / 5000 characters`)).toBeVisible();

    await page.getByTestId('btn-generate-voice').click();
    await expect.poll(async () => (await spoken(request)).slice(before), { timeout: 30000 }).toEqual([LINE]);
  });
}
