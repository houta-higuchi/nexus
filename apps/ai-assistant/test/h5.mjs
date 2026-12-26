import { fork } from 'node:child_process';
import { once } from 'node:events';
import { chromium } from 'playwright-core';
import { createServer } from 'vite';

export async function openAssistant(t, mode = 'controlled', env = process.env) {
  const backend = fork('services/ai-api/test/demo.mjs', ['0', mode], {
    env, cwd: new URL('../../../nodejs/', import.meta.url), execArgv: [],
    stdio: ['ignore', 'pipe', 'inherit', 'ipc'],
  });
  t.after(() => backend.kill());
  const target = await Promise.race([
    once(backend.stdout, 'data').then(([data]) => data.toString().trim()),
    once(backend, 'exit').then(() => { throw Error('合成宿主启动失败'); }),
  ]);
  const server = await createServer({
    server: { host: '127.0.0.1', port: 0, proxy: { '/bff': { target }, '/api': { target } } },
  });
  await server.listen();
  t.after(() => server.close());
  const base = server.resolvedUrls.local[0];
  const browser = await chromium.launch({ channel: 'chrome' });
  t.after(() => browser.close());
  async function login({ width = 375, height = 800, url = base, account = '林舟' } = {}) {
    const page = await browser.newPage({ viewport: { width, height }, hasTouch: width <= 760 });
    await page.goto(url);
    await page.getByRole('button', { name: account }).click();
    return page;
  }
  return { base, browser, backend, login };
}
