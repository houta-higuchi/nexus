import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { once } from 'node:events';
import test from 'node:test';
import { chromium } from 'playwright-core';
import { createServer } from 'vite';

const path = '/api/ai-admin/tools';

test('AI Admin 独立登录，普通用户被拒绝，管理员可测试、审核绑定、发布、回滚和停用', { timeout: 180_000 }, async t => {
  const dir = mkdtempSync(join(tmpdir(), 'admin-release-'));
  const backend = spawn(process.execPath, ['services/ai-api/test/admin-demo.mjs', '0'], {
    env: { ...process.env, AI_TOOL_DEMO_DB: join(dir, 'tools.sqlite') },
    cwd: new URL('../../../nodejs/', import.meta.url), stdio: ['ignore', 'pipe', 'inherit'],
  });
  t.after(async () => {
    if (backend.kill()) await once(backend, 'exit');
    rmSync(dir, { force: true, recursive: true });
  });
  const api = await Promise.race([
    once(backend.stdout, 'data').then(([data]) => data.toString().trim()),
    once(backend, 'exit').then(() => { throw Error('管理宿主启动失败'); }),
  ]);
  process.env.AI_ADMIN_DEMO_PORT = new URL(api).port;
  const server = await createServer({
    server: { port: 0, strictPort: false },
  });
  await server.listen();
  t.after(() => server.close());
  const base = server.resolvedUrls.local[0];
  const browser = await chromium.launch(process.env.CHROME_PATH
    ? { executablePath: process.env.CHROME_PATH } : { channel: 'chrome' });
  t.after(() => browser.close());

  const page = await browser.newPage();
  page.setDefaultTimeout(30_000);
  await page.goto(base);
  await page.getByRole('button', { name: '助手用户' }).click();
  await page.getByText('无权访问 AI Admin').waitFor();
  assert.doesNotMatch(await page.locator('body').innerText(), /device_query|合成设备/);
  assert.equal((await page.request.get(new URL(path, base).href, {
    headers: { Authorization: 'Bearer admin', 'X-User': 'admin' },
  })).status(), 403);
  await page.goto(base + '?view=assistants');
  await page.getByText('无权访问 AI Admin').waitFor();
  assert.equal(await page.getByRole('button', { name: '新建助手' }).count(), 0);
  assert.equal((await page.request.post(new URL('/api/ai-admin/assistants', base).href, {
    headers: { Origin: new URL(base).origin, 'X-Nexus-CSRF': '1' },
    data: { assistantId: 'general', revision: 0, action: 'disable' },
  })).status(), 403);
  await page.getByRole('button', { name: '退出登录' }).click();
  await page.getByRole('button', { name: '管理账号' }).waitFor();
  assert.equal((await page.request.get(new URL(path, base).href)).status(), 401);
  const snapshot = page.waitForResponse(res => res.url().endsWith(path));
  await page.getByRole('button', { name: '管理账号' }).click();
  await page.getByRole('heading', { name: '能力目录' }).waitFor();
  const items = await (await snapshot).json();
  assert.equal(items.length, 3);
  assert.doesNotMatch(JSON.stringify(items), /PRIVATE|subjectId|permission|token/i);
  assert.equal(await page.evaluate(() => document.cookie), '');
  const rows = page.getByRole('article');
  assert.equal(await rows.count(), 3);
  const current = rows.filter({ hasText: 'device_query' }).filter({ hasText: 'device_query · 修订 1' });
  const text = await current.innerText();
  for (const label of ['合成设备温度查询', 'synthetic', 'L1', 'repair', '已开放', '可调用', '健康实例', '最近登记']) {
    assert.ok(text.includes(label), text);
  }
  assert.equal(await current.locator('time').getAttribute('datetime'), items[0].registeredAt);
  assert.match(await rows.filter({ hasText: '修订 2' }).innerText(), /待启用/);
  const offline = await rows.filter({ hasText: 'device_backup' }).innerText();
  assert.match(offline, /已开放/);
  assert.match(offline, /实例失联/);
  await page.getByRole('button', { name: /已开放/ }).click();
  assert.equal(await rows.count(), 2);
  await page.getByRole('button', { name: /可调用/ }).click();
  assert.equal(await rows.count(), 1);
  await page.getByRole('button', { name: /已登记/ }).click();
  const next = rows.filter({ hasText: 'device_query · 修订 2' });
  const click = async (row, name) => {
    const response = page.waitForResponse(res => res.url().endsWith(path + '/releases') && res.request().method() === 'POST');
    await row.getByRole('button', { name }).click();
    assert.equal((await response).status(), 200);
  };
  await click(current, '测试样本');
  await click(current, /审核绑定.*维修助手/);
  await click(current, '发布启用');
  await current.getByText(/admin · 发布启用/).waitFor();
  await click(next, '测试样本');
  await click(next, /审核绑定.*维修助手/);
  await click(next, '发布启用');
  await next.getByText('可调用').waitFor();
  await click(current, /审核绑定.*维修助手/);
  await click(current, '回滚启用');
  await current.getByText('可调用').waitFor();
  await page.setViewportSize({ width: 375, height: 760 });
  const open = page.getByRole('button', { name: '导入 HTTP 工具' });
  assert.equal(await open.count(), 1);
  await open.click();
  await page.getByLabel('受信服务').selectOption('factory');
  await page.getByLabel('只读操作').selectOption('readings');
  await page.getByLabel('版本号').fill('1');
  await page.getByLabel('默认条数').fill('3');
  await page.getByLabel('凭据引用').selectOption('reader');
  await page.getByLabel('temperature').check();
  assert.equal(await page.getByLabel('note').count(), 0);
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 375);
  await page.getByRole('button', { name: '登记所选操作' }).click();
  const http = rows.filter({ hasText: 'http_readings · 修订 1' });
  await http.getByText('待启用').waitFor();
  await click(http, '测试样本');
  await click(http, /审核绑定.*维修助手/);
  await click(http, '发布启用');
  await http.getByText('可调用').waitFor();
  await (await import('./skills.mjs')).publishSkill(page);
  await click(current, '紧急停用');
  await current.getByText(/已停用，无有效授权/).waitFor();
  await page.reload();
  await current.getByText(/已停用，无有效授权/).waitFor();
  await page.setViewportSize({ width: 375, height: 760 });
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 375);
  assert.doesNotMatch(await page.locator('body').innerText(), /PRIVATE/);
  await (await import('./assistants.mjs')).exerciseEditor(page);
});
