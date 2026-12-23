import { after, before } from 'node:test';

import { chromium } from 'playwright-core';
import { createServer } from 'vite';

let browser;
let server;

before(async () => {
  server = await createServer({
    logLevel: 'error',
    server: { host: '127.0.0.1', port: 0, open: false, hmr: false },
  });
  await server.listen();
  browser = await chromium.launch(
    process.env.CHROME_PATH
      ? { executablePath: process.env.CHROME_PATH }
      : { channel: 'chrome' },
  );
});

after(async () => {
  await Promise.all([browser?.close(), server?.close()]);
});

export async function openPage(t) {
  const page = await browser.newPage({ baseURL: server.resolvedUrls.local[0] });
  page.setDefaultNavigationTimeout(240_000);
  const errors = [];
  page.on('pageerror', (error) => errors.push(error));
  t.after(async () => {
    await page.close();
    if (errors.length) throw errors[0];
  });
  return page;
}
