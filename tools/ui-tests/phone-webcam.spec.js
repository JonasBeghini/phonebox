const { test, expect } = require('@playwright/test');

async function openPanel(page, control = true) {
  await page.addInitScript(control => {
    const config = JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [],
      pages: [{ id: 'webcam-test', title: 'Webcam', enabled: true, widgets: [
        { id: 'phone', type: 'phone-webcam', x: 0, y: 0, w: 12, h: 6, options: { control } },
      ] }],
    });
    localStorage.setItem('cfg', config);
    localStorage.setItem('pb-demo-config', config);
  }, control);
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
