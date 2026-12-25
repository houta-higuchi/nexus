import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { createInterface } from 'node:readline';
import test from 'node:test';
import { chromium } from 'playwright-core';
import { createServer } from 'vite';

test('AI Admin 配置模型，真实会话用量、审计、回滚及停用', { timeout: 180000 }, async t => {
  const backend = spawn(process.execPath, ['services/ai-api/test/demo.mjs', '0', 'managed', '0'], {
    cwd: new URL('../../../nodejs/', import.meta.url), stdio: ['ignore', 'pipe', 'inherit'],
  });
  t.after(async () => { if (backend.kill()) await once(backend, 'exit'); });
  const lines = createInterface({ input: backend.stdout })[Symbol.asyncIterator]();
  process.env.AI_ADMIN_DEMO_PORT = new URL((await lines.next()).value).port;
  const assistant = (await lines.next()).value;
  const server = await createServer({ server: { port: 0, strictPort: false } });
  await server.listen();
  t.after(() => server.close());
  const base = server.resolvedUrls.local[0];
  const browser = await chromium.launch(process.env.CHROME_PATH
    ? { executablePath: process.env.CHROME_PATH } : { channel: 'chrome' });
  t.after(() => browser.close());
  const page = await browser.newPage({ viewport: { width: 375, height: 760 } });
  const click = name => page.getByRole('button', { name, exact: true }).click();
  await page.goto(base);
  await click('助手用户');
  await page.getByText('无权访问 AI Admin').waitFor();
  await page.goto(base + '?view=models');
  await page.getByText('无权访问 AI Admin').waitFor();
  assert.equal(await page.getByRole('button', { name: '保存草稿' }).count(), 0);
  await click('退出登录');
  await click('管理账号');
  await page.getByRole('heading', { name: '能力目录' }).waitFor();
  const link = page.getByRole('link', { name: '模型管理' });
  assert.equal(await link.count(), 1);
  const response = page.waitForResponse(r => r.url().endsWith('/api/ai-admin/models'));
  await link.click();
  assert.doesNotMatch(await (await response).text(), /PRIVATE|credential|apiKey/i);
  await page.getByLabel('自动 · 备用').selectOption('sample-fast');
  await page.getByLabel('自动 · 主用').selectOption('sample-pro');
  await page.getByLabel('shared · 并发').fill('1');
  await page.getByLabel('sample-pro · 输入单价').fill('3');
  await click('保存草稿');
  await click('测试能力');
  await page.getByText('能力测试通过').waitFor();
  await click('发布配置');
  await page.getByText('当前生效版本 2').waitFor();
  const post = async (path, data) => page.request.post(assistant + path, {
    headers: { Origin: assistant, 'X-Nexus-CSRF': '1' }, data, maxRedirects: 0,
  });
  assert.equal((await post('/bff/login', { account: 'lin', returnUrl: '/' })).status(), 303);
  const { conversationId } = await (await post('/api/ai/conversations', { requestId: 'a', assistantId: 'general' })).json();
  const { runId } = await (await post('/api/ai/conversations/' + conversationId + '/messages', {
    intent: 'ask', text: '会议', requestId: 'q', scope: { mode: 'auto' }, model: 'auto',
  })).json();
  assert.match(await (await page.request.get(assistant + '/api/ai/runs/' + runId + '/events')).text(), /Completed/);
  await page.reload();
  await page.getByText(/sample-pro · models-2 · price-2/).waitFor();
  await click('回滚至版本 1');
  await page.getByText(/admin · 回滚 · 版本 1/).waitFor();
  await page.getByText(/sample-pro · models-2 · price-2/).waitFor();
  await click('停用 sample-fast');
  await page.getByText('恢复 sample-fast').waitFor();
  assert.doesNotMatch(await page.locator('body').innerText(), /PRIVATE|credential|apiKey/i);
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 375);
});
