import test from 'node:test';
import assert from 'node:assert/strict';
import { fork } from 'node:child_process';
import { once } from 'node:events';
import { createServer } from 'vite';
import { chromium } from 'playwright-core';

async function open(t) {
  const backend = fork('services/ai-api/test/demo.mjs', ['0', 'controlled'], {
    cwd: new URL('../../../nodejs/', import.meta.url), stdio: ['ignore', 'pipe', 'inherit', 'ipc'],
  });
  t.after(() => backend.kill());
  const [url] = await once(backend.stdout, 'data');
  const demo = { target: url.toString().trim(), changeOrigin: false };
  const server = await createServer({
    server: { host: '127.0.0.1', port: 0, proxy: { '/bff': demo, '/api': demo } },
  });
  await server.listen();
  t.after(() => server.close());
  const browser = await chromium.launch({ channel: 'chrome' });
  t.after(() => browser.close());
  const page = await browser.newPage({ viewport: { width: 375, height: 800 } });
  page.setDefaultTimeout(25000);
  await page.goto(server.resolvedUrls.local[0]);
  await page.getByRole('button', { name: '林舟' }).click();
  await page.getByRole('button', { name: '切换助手，通用助手' }).waitFor();
  const submit = async (name, text) => {
    if (text) await page.getByLabel('输入问题').fill(text);
    const [received] = await Promise.all([
      page.waitForResponse(r => r.url().endsWith(name === '发送' ? '/messages' : '/commands')),
      page.getByRole('button', { name, exact: true }).click(),
    ]);
    assert.equal(received.status(), 202);
  };
  return { page, submit, backend };
}

test('补充后只显示新的回答，两条追问按序启动，受理和停止状态分别可见', { timeout: 180000 }, async t => {
  const { page, submit, backend } = await open(t);
  const started = once(backend, 'message');
  await page.getByRole('button', { name: '打开菜单' }).click();
  await page.getByLabel('合成资料范围').selectOption({ label: '仅 A' });
  await page.getByRole('button', { name: '关闭菜单' }).click();
  await submit('发送', '等待会议');
  await started;
  await submit('立即补充', '改为计划');
  await submit('完成后发送', '第二问');
  await submit('完成后发送', '等待第三问');
  const last = once(backend, 'message');
  backend.send('继续');
  await page.getByText('等待第三问', { exact: true }).waitFor();
  await last;
  await page.getByRole('button', { name: '打开菜单' }).click();
  assert.equal(await page.getByLabel('合成资料范围').locator('option:checked').innerText(), '仅 A');
  await page.getByRole('button', { name: '关闭菜单' }).click();
  assert.deepEqual(await page.locator('.question').allTextContents(), ['等待会议', '第二问', '等待第三问']);
  assert.match(await page.locator('.reply').first().innerText(), /可验证/);
  assert.doesNotMatch(await page.locator('.reply').first().innerText(), /散会前/);
  assert.match(await page.locator('.reply').nth(1).innerText(), /散会前/);
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 375);
  await submit('停止任务');
  await page.getByText('停止请求已受理').waitFor();
  await page.getByText('任务已停止').waitFor();
  backend.send('继续');
  await page.reload();
  await page.getByText('任务已停止').waitFor();
  assert.equal(await page.locator('.reply').last().innerText(), '');
});

test('断线后用当前快照清除旧片段，忽略重复帧，410 后从新水位续订', { timeout: 180000 }, async t => {
  const { page, submit, backend } = await open(t);
  const cursors = [];
  let reads = 0;
  const release = Promise.withResolvers();
  const resumed = Promise.withResolvers();
  t.after(release.resolve);
  await page.route('**/api/ai/conversations/*', async route => {
    if (++reads === 1) await release.promise;
    await route.continue();
  });
  await page.route('**/events', async route => {
    cursors.push(route.request().headers()['last-event-id']);
    if (cursors.length === 1) {
      const frame = 'id: 9\nevent: answer\ndata: {"state":"Running","segment":{"text":"旧内容","evidenceIds":[]}}\n\n';
      await route.fulfill({ contentType: 'text/event-stream', body: frame.repeat(2) });
    } else if (cursors.length === 2) {
      await route.fulfill({ status: 410 });
    } else {
      resumed.resolve();
      await route.continue();
    }
  });
  const started = once(backend, 'message');
  await submit('发送', '等待计划');
  await started;
  await page.locator('[data-segment]').first().waitFor();
  assert.equal(await page.locator('.reply').innerText(), '旧内容');
  release.resolve();
  await resumed.promise;
  assert.deepEqual(cursors.slice(1), ['1', '1']);
  assert.equal(reads, 2);
  assert.equal(await page.locator('.reply').innerText(), '');
  backend.send('继续');
  await page.locator('.reply:not(.running)').filter({ hasText: '可验证' }).waitFor();
  assert.doesNotMatch(await page.locator('.reply').innerText(), /旧内容/);
});
