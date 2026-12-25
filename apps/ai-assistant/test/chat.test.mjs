import test from 'node:test';
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { createServer } from 'vite';
import { chromium } from 'playwright-core';

test('两个隔离浏览器通过 BFF 登录、选择助手并流式回答，双标签重试与刷新无重复', { timeout: 180_000 }, async t => {
  const backend = spawn(process.execPath, ['services/ai-api/test/demo.mjs', '0'], {
    cwd: new URL('../../../nodejs/', import.meta.url), stdio: ['ignore', 'pipe', 'inherit'],
  });
  t.after(() => backend.kill());
  const api = await Promise.race([
    once(backend.stdout, 'data').then(([data]) => data.toString().trim()),
    once(backend, 'exit').then(() => { throw Error('合成宿主启动失败'); }),
  ]);
  const demo = { target: api, changeOrigin: false };
  const server = await createServer({
    server: { host: '127.0.0.1', port: 0, strictPort: false, proxy: { '/bff': demo, '/api': demo } },
  });
  await server.listen();
  t.after(() => server.close());
  const base = server.resolvedUrls.local[0];
  const browser = await chromium.launch({ channel: 'chrome' });
  t.after(() => browser.close());
  async function login(name, width) {
    const context = await browser.newContext({ viewport: { width, height: 800 } });
    const page = await context.newPage();
    page.setDefaultTimeout(25000);
    await page.goto(base + '?from=demo');
    await page.getByRole('button', { name }).click();
    await page.getByLabel('选择助手').locator('option').first().waitFor({ state: 'attached' });
    assert.equal(new URL(page.url()).search, '?from=demo');
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), width);
    return page;
  }
  const page = await login('林舟', 1280);
  const second = await login('陈晨', 375);
  await page.getByLabel('选择助手').selectOption({ label: '写作助手' });
  await page.getByLabel('模型模式').selectOption({ label: '深度' });
  await page.getByLabel('输入问题').fill('准备会议');
  const next = page.waitForResponse(r => r.url().endsWith('/messages'));
  await page.getByRole('button', { name: '发送' }).click();
  const response = await next;
  const ref = await response.json();
  const path = new URL(response.url()).pathname;
  const tab = await page.context().newPage();
  await tab.goto(page.url());
  const post = data => tab.evaluate(async ({ path, data }) => {
    const response = await fetch(path, { method: 'POST',
      headers: { 'X-Nexus-CSRF': '1', 'Content-Type': 'application/json' },
      body: JSON.stringify(data) });
    return [response.status, await response.json()];
  }, { path, data });
  const body = response.request().postDataJSON();
  assert.equal(body.model, 'deep');
  assert.deepEqual(await post(body), [202, ref]);
  assert.equal((await post({ ...body, text: '不同问题' }))[0], 409);
  await page.locator('.reply:not(.running)').filter({ hasText: '散会前确认' }).waitFor();
  assert.ok(await page.locator('[data-segment]').count() > 1);
  const posted = [];
  page.on('request', r => { if (r.method() === 'POST') posted.push(r.url()); });
  await page.reload();
  await page.locator('.reply:not(.running)').filter({ hasText: '散会前确认' }).waitFor();
  assert.deepEqual(posted, []);
  assert.equal(await page.getByLabel('选择助手').inputValue(), 'writer');
  for (const url of [path.replace('/messages', ''), '/api/ai/runs/' + ref.runId + '/events']) {
    assert.equal(await second.evaluate(async path => (await fetch(path)).status, url), 404);
  }
  await second.getByLabel('临时会话').check();
  await second.getByLabel('输入问题').fill('制定计划');
  await second.getByRole('button', { name: '发送' }).click();
  await second.locator('.reply').filter({ hasText: '可验证' }).waitFor();
  assert.equal(await second.getByLabel('临时会话').isChecked(), true);
});
