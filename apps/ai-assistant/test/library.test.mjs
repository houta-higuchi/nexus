import test from 'node:test';
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { createServer } from 'vite';
import { chromium } from 'playwright-core';

test('个人会话按标题和正文搜索，刷新后可管理、删除和验证旧链接', { timeout: 180_000 }, async t => {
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
  async function ask(tab, text) {
    await tab.getByLabel('输入问题').fill(text);
    await tab.getByRole('button', { name: '发送' }).click();
    await tab.locator('.reply:not(.running)').waitFor();
  }
  const open = tab => tab.getByRole('button', { name: '历史会话' }).click();
  const click = name => page.getByRole('button', { name, exact: true }).click();
  await ask(second, '准备会议 乙');
  await ask(page, '准备会议 甲');
  const old = page.url();
  await click('＋ 新建会话');
  await ask(page, '制定计划');
  await open(page);
  const dialog = page.getByRole('dialog', { name: '历史会话' });
  const link = name => dialog.getByRole('link', { name });
  await link('准备会议 甲').waitFor();
  await dialog.getByLabel('搜索会话').fill('负责人');
  await dialog.getByText(/散会前确认负责人/).waitFor();
  assert.doesNotMatch(await dialog.textContent(), /乙|制定计划/);
  await click('重命名');
  await dialog.getByLabel('新标题').fill('部门周会');
  await click('保存');
  await link('部门周会').waitFor();
  await click('置顶');
  await click('取消置顶');
  await click('置顶');
  await click('归档');
  await link('部门周会').waitFor({ state: 'hidden' });
  await page.reload();
  await open(page);
  await click('已归档');
  await dialog.getByLabel('搜索会话').fill('部门');
  await link('部门周会').waitFor();
  await page.getByRole('button', { name: '取消置顶' }).waitFor();
  await link('部门周会').click();
  await page.locator('.question').filter({ hasText: '准备会议 甲' }).waitFor();
  await open(second);
  await second.getByLabel('搜索会话').fill('会议');
  await second.getByRole('link', { name: '准备会议 乙' }).waitFor();
  assert.doesNotMatch(await second.locator('dialog[open]').textContent(), /部门周会|甲/);
  await second.goto(old);
  await second.getByRole('alert').filter({ hasText: '会话不存在' }).waitFor();
  await open(page);
  await click('已归档');
  await click('删除');
  await click('确认删除');
  await page.getByRole('heading', { name: '今天想聊点什么？' }).waitFor();
  await page.goto(old);
  await page.getByRole('alert').filter({ hasText: '会话不存在' }).waitFor();
  assert.equal(await page.locator('.question').count(), 0);
});
