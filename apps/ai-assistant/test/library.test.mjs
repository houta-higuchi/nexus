import test from 'node:test';
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { createServer } from 'vite';
import { chromium } from 'playwright-core';

async function setup(t) {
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
    if (width <= 760) await page.getByRole('button', { name: '切换助手，通用助手' }).waitFor();
    else await page.getByLabel('选择助手').locator('option').first().waitFor({ state: 'attached' });
    assert.equal(new URL(page.url()).search, '?from=demo');
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), width);
    return page;
  }
  return login;
}

test('个人会话按标题和正文搜索，刷新后可管理、删除和验证旧链接', { timeout: 180_000 }, async t => {
  const login = await setup(t);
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
  await second.getByRole('button', { name: '打开菜单' }).click();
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

test('用户在普通会话中管理当前助手偏好，检查保存来源，临时会话隐藏入口', { timeout: 180_000 }, async t => {
  const login = await setup(t);
  const page = await login('林舟', 375);
  const button = name => page.getByRole('button', { name, exact: true });
  const click = name => button(name).click();
  const dialog = page.getByRole('dialog', { name: '个人记忆' });
  await page.getByRole('button', { name: '打开菜单' }).click();
  await page.getByLabel('临时会话').check();
  assert.equal(await button('个人记忆').count(), 0);
  await page.getByLabel('临时会话').uncheck();
  await click('个人记忆');
  await dialog.getByRole('combobox', { name: '回答格式' }).selectOption('表格');
  await click('保存回答格式');
  await dialog.getByText('已保存 · 表格').waitFor();
  const first = page.url();
  await click('关闭面板');
  await click('＋ 新建会话');
  await click('打开菜单');
  await click('个人记忆');
  await dialog.getByText('已保存 · 表格').waitFor();
  const source = dialog.getByRole('link', { name: /手动保存/ });
  assert.equal(new URL(await source.getAttribute('href'), page.url()).href, first);
  await dialog.getByRole('combobox', { name: '回答格式' }).selectOption('段落');
  await click('保存回答格式');
  await dialog.getByText('已保存 · 段落').waitFor();
  await click('关闭个人记忆');
  await button('启用个人记忆').waitFor();
  assert.ok(await dialog.getByRole('combobox', { name: '回答格式' }).isDisabled());
  await click('启用个人记忆');
  await click('删除回答格式');
  await source.waitFor({ state: 'hidden' });
  await dialog.getByRole('combobox', { name: '回答语言' }).selectOption('英文');
  await click('保存回答语言');
  await dialog.getByText('已保存 · 英文').waitFor();
  await click('清空所有助手的偏好');
  await click('确认清空');
  await source.waitFor({ state: 'hidden' });
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 375);
});

test('个人记忆面板中单独开启提取、确认、停用和删除推断偏好', { timeout: 180_000 }, async t => {
  const login = await setup(t);
  const page = await login('林舟', 375);
  const dialog = page.getByRole('dialog', { name: '个人记忆' });
  const click = name => page.getByRole('button', { name, exact: true }).click();
  await click('打开菜单');
  await click('个人记忆');
  await click('开启自动提取');
  await click('关闭面板');
  await page.getByRole('button', { name: '关闭菜单' }).click();
  await page.getByLabel('输入问题').fill('我习惯用分点回答');
  await click('发送');
  await page.locator('.reply:not(.running)').waitFor();
  await page.getByRole('button', { name: '打开菜单' }).click();
  await click('个人记忆');
  await dialog.getByText('待确认 · 分点').waitFor();
  await click('确认回答格式');
  await dialog.getByText('已确认 · 分点').waitFor();
  await dialog.getByRole('link', { name: /提取来源/ }).waitFor();
  await click('关闭自动提取');
  await click('停用回答格式');
  await dialog.getByText('已失效 · 分点').waitFor();
  await click('删除回答格式');
  await dialog.getByText('已失效 · 分点').waitFor({ state: 'hidden' });
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 375);
});
