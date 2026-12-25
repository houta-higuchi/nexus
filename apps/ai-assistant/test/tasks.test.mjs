import test from 'node:test';
import assert from 'node:assert/strict';
import { fork } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { once } from 'node:events';
import { createServer } from 'vite';
import { chromium } from 'playwright-core';

async function host(t, mode) {
  const env = { ...process.env, ASSISTANT_TASK_SCOPE: randomUUID() };
  function start(script, ...args) {
    const child = fork('services/ai-api/test/' + script, args, {
      cwd: new URL('../../../nodejs/', import.meta.url), env, stdio: ['ignore','pipe','inherit','ipc'],
    });
    t.after(() => child.kill());
    return child;
  }
  const backend = start('demo.mjs', '0', mode);
  const [url] = await once(backend.stdout, 'data');
  const demo = { target: url.toString().trim(), changeOrigin: false };
  const server = await createServer({ server: { host: '127.0.0.1', port: 0, proxy: { '/bff': demo, '/api': demo } } });
  await server.listen();
  t.after(() => server.close());
  const browser = await chromium.launch({ channel: 'chrome' });
  t.after(() => browser.close());
  const context = await browser.newContext({ viewport: { width: 375, height: 800 } });
  context.setDefaultTimeout(20000);
  const page = await context.newPage();
  const home = server.resolvedUrls.local[0];
  return { start, context, home, page };
}

test('等待时离开并重启独立 Worker，从唯一通知返回原会话', {
  skip: !process.env.ASSISTANT_TEST_DB && '需要隔离 PostgreSQL', timeout: 180000,
}, async t => {
  const { start, context, home, page } = await host(t, 'tasks');
  await page.goto(home);
  await page.getByRole('button', { name: '林舟' }).click();
  await page.getByLabel('选择助手').locator('option').first().waitFor({ state: 'attached' });
  await page.getByLabel('输入问题').fill('等待读取 A 和 B');
  await page.getByRole('button', { name: '发送', exact: true }).click();
  await page.getByRole('article').getByText('正在解析资料，可关闭页面').waitFor();
  const first = start('task-worker.mjs', 'pause');
  const [waiting] = await once(first, 'message');
  assert.equal(waiting, 'waiting');
  const conversation = new URL(page.url()).searchParams.get('conversation');
  await page.close();
  first.kill('SIGKILL');
  await once(first, 'exit');
  const second = start('task-worker.mjs', 'ready');
  const [completed] = await once(second, 'message');
  assert.equal(completed, 'completed');
  const next = await context.newPage();
  await next.goto(home);
  await next.getByRole('button', { name: /我的任务.*1/ }).click();
  const unread = next.getByText('任务已完成', { exact: true });
  await unread.waitFor();
  assert.equal(await unread.count(), 1);
  await next.getByRole('link', { name: '返回会话' }).click();
  await next.locator('.reply').filter({ hasText: '合成会议清单' }).waitFor();
  assert.equal(new URL(next.url()).searchParams.get('conversation'), conversation);
  assert.equal(await next.locator('.reply').count(), 1);
  await next.getByRole('button', { name: '我的任务', exact: true }).click();
  await next.getByRole('link', { name: '返回会话' }).waitFor();
  assert.equal(await unread.count(), 0);
  assert.equal(await next.evaluate(() => document.documentElement.scrollWidth), 375);
});

test('从合成 File 选择手册并等待，重启 Worker 后打开同版原文', {
  skip: !process.env.ASSISTANT_TEST_DB && '需要隔离 PostgreSQL', timeout: 180000,
}, async t => {
  const { start, home, page } = await host(t, 'file-wait');
  assert.equal((await page.goto(home + 'bff/file-demo')).status(), 200);
  await page.getByLabel('设备手册 v3').check();
  await page.getByRole('button', { name: '询问 AI' }).click();
  await page.getByRole('button', { name: '林舟' }).click();
  await page.getByRole('region', { name: '仅选中资料' }).getByText('设备手册 · v3').waitFor();
  await page.getByLabel('输入问题').fill('E001 上限是多少？');
  await page.getByRole('button', { name: '发送', exact: true }).click();
  await page.getByRole('article').getByText('正在解析资料，可关闭页面').waitFor();
  const first = start('file-wait.mjs', 'pending');
  assert.deepEqual(await once(first, 'exit'), [0, null]);
  await page.reload();
  await page.getByRole('article').getByText('正在解析资料，可关闭页面').waitFor();
  const second = start('file-wait.mjs');
  assert.deepEqual(await once(second, 'exit'), [0, null]);
  await page.getByRole('button', { name: '核验引用 1' }).click();
  const reader = page.getByRole('dialog', { name: '核验原文' });
  await reader.locator('mark').waitFor();
  assert.match(await reader.textContent(), /设备手册.*v3.*第 3 行/);
  assert.equal(await reader.locator('mark').textContent(), 'E001 上限为 75℃。');
});
