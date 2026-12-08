const { test, expect } = require('@playwright/test');
const webcam = require('../../agent/PhoneBox.Agent/widgets.json').find(widget => widget.type === 'phone-webcam');

async function openPanel(page, control = true) {
  await page.addInitScript(({ control, w, h }) => {
    const config = JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [],
      pages: [{ id: 'webcam-test', title: 'Webcam', enabled: true, widgets: [
        { id: 'phone', type: 'phone-webcam', x: 0, y: 0, w, h, options: { control } },
      ] }],
    });
    localStorage.setItem('cfg', config);
    localStorage.setItem('pb-demo-config', config);
  }, { control, w: webcam.w, h: webcam.h });
  await page.goto('/panel/');
  return page.locator('[data-id="webcam-test"] .control-deck');
}

test('browser demo starts once on a double click and restores active state after reload', async ({ page }) => {
  const widget = await openPanel(page);
  const start = widget.getByRole('button', { name: 'Start webcam' });
  await expect(start).toBeEnabled();
  await page.evaluate(() => {
    const realFetch = window.fetch;
    window.fetch = (url, init) => {
      const path = String(url).split('?')[0];
      if (path === '/agent/api/phone-webcam/start') {
        localStorage.webcamStarts = String(Number(localStorage.webcamStarts || 0) + 1);
        return new Promise(resolve => setTimeout(resolve, 150)).then(() => realFetch(url, init));
      }
      return realFetch(url, init);
    };
  });
  await start.dblclick();
  await expect(widget.getByText('Phone camera active')).toBeVisible();
  expect(await page.evaluate(() => localStorage.webcamStarts)).toBe('1');
  await page.reload();
  const stop = widget.getByRole('button', { name: 'Stop webcam' });
  await expect(stop).toBeEnabled();
  await stop.click();
  await expect(start).toBeEnabled();
});

test('the desktop editor must allow the widget to start capture', async ({ page }) => {
  const widget = await openPanel(page, false);
  await expect(widget.getByText('Ready to use over USB')).toBeVisible();
  await expect(widget.getByRole('button', { name: 'Start webcam' })).toBeDisabled();
  await expect(widget.getByRole('button', { name: /Switch camera/ })).toBeDisabled();
});

test('a pending status poll keeps the webcam controls enabled and yields to a button press', async ({ page }) => {
  const widget = await openPanel(page);
  const start = widget.getByRole('button', { name: 'Start webcam' });
  const flip = widget.getByRole('button', { name: /Switch camera/ });
  await expect(start).toBeEnabled();
  await page.evaluate(() => {
    const demo = window.fetch;
    let held = false;
    window.fetch = (url, init) => {
      if (String(url).startsWith('/agent/api/phone-webcam?') && !held) {
        held = true;
        return new Promise(resolve => {
          window.webcamPoll = {
            signal: init.signal,
            complete: () => resolve(Response.json({ state: 'disabled' })),
          };
        });
      }
      return demo(url, init);
    };
  });
  await page.waitForFunction(() => window.webcamPoll);
  await expect(start).toBeEnabled({ timeout: 500 });
  await expect(flip).toBeEnabled({ timeout: 500 });
  await start.click();
  const stop = widget.getByRole('button', { name: 'Stop webcam' });
  await expect(stop).toBeEnabled();
  expect(await page.evaluate(() => window.webcamPoll.signal.aborted)).toBe(true);
  await page.evaluate(() => {
    window.webcamPoll.complete();
    return new Promise(resolve => requestAnimationFrame(resolve));
  });
  await expect(stop).toBeEnabled();
  await expect(widget.getByText('Enable Phone webcam in desktop settings')).toHaveCount(0);
  await stop.click();
  await expect(start).toBeEnabled();
});

test('the compact widget switches lenses before starting and during capture', async ({ page }) => {
  expect([webcam.w, webcam.h]).toEqual([2, 1]);
  const widget = await openPanel(page);
  const start = widget.getByRole('button', { name: 'Start webcam' });
  const flip = widget.getByRole('button', { name: /Switch camera/ });
  await expect(widget.getByRole('button')).toHaveCount(2);
  await expect(start.locator('[data-icon="video-off"]')).toBeVisible();
  await expect(flip.locator('[data-icon="camera-switch"]')).toBeVisible();
  const first = await start.boundingBox();
  const second = await flip.boundingBox();
  expect(second.x).toBeGreaterThan(first.x);
  expect(second.y).toBe(first.y);
  expect(second.width).toBeCloseTo(first.width, 0);
  expect(second.height).toBeCloseTo(first.height, 0);
  await expect(flip).toHaveAccessibleName('Switch camera · Rear');
  await flip.click();
  await expect(flip).toHaveAccessibleName('Switch camera · Front');
  await start.click();
  const stop = widget.getByRole('button', { name: 'Stop webcam' });
  await expect(stop.locator('[data-icon="video"]')).toBeVisible();
  await expect(flip).toHaveAccessibleName('Switch camera · Front');
  await flip.click();
  await expect(flip).toHaveAccessibleName('Switch camera · Rear');
  await expect(stop).toBeEnabled();
  await stop.click();
  await expect(start).toBeEnabled();
  await expect(flip).toHaveAccessibleName('Switch camera · Rear');
});

test('shows the camera error and offers a retry', async ({ page }) => {
  const widget = await openPanel(page);
  const start = widget.getByRole('button', { name: 'Start webcam' });
  await expect(start).toBeEnabled();
  await page.evaluate(() => {
    const demo = window.fetch;
    window.fetch = (url, init) => String(url).startsWith('/agent/api/phone-webcam')
      ? Promise.resolve(new Response(JSON.stringify({ state: 'error', reason: 'camera-mode-unavailable', canStart: true }), { status: 409 }))
      : demo(url, init);
  });
  await start.click();
  await expect(widget.getByText('Choose a supported lens and video mode in desktop settings')).toBeVisible();
  await expect(start).toBeEnabled();
});

test('the layout editor saves the lens for this widget', async ({ page }) => {
  await openPanel(page);
  await page.goto('/settings/#pages');
  await page.locator('#canvas .wb').first().click();
  const lens = page.locator('select').filter({ has: page.locator('option[value="desktop"]') })
    .filter({ has: page.locator('option[value="front"]') });
  await expect(lens).toHaveValue('desktop');
  await lens.selectOption('front');
  await expect.poll(() => page.evaluate(() => cfg.pages[0].widgets[0].options.facing)).toBe('front');
  await lens.selectOption('back');
  await expect.poll(() => page.evaluate(() => cfg.pages[0].widgets[0].options.facing)).toBe('back');
});

test('the widget can start when the agent reports Wi-Fi ADB', async ({ page }) => {
  const widget = await openPanel(page);
  const start = widget.getByRole('button', { name: 'Start webcam' });
  await expect(start).toBeEnabled();
  await page.evaluate(() => {
    const demo = window.fetch;
    let started = false;
    window.fetch = (url, init) => {
      const route = String(url).split('?')[0];
      if (!route.startsWith('/agent/api/phone-webcam')) return demo(url, init);
      if (route.endsWith('/start')) started = true;
      return Promise.resolve(Response.json({
        state: started ? 'streaming' : 'ready', canStart: !started, canStop: started, transport: 'wifi',
      }));
    };
  });
  await expect(widget.getByText('Ready to use over Wi-Fi ADB')).toBeVisible();
  await start.click();
  await expect(widget.getByText('Phone camera active')).toBeVisible();
});
