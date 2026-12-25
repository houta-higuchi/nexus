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
  const picker = page.getByLabel('合成资料范围');
  assert.equal(await picker.locator('option', { hasText: '全局（获准知识库）' }).count(), 1);
  await picker.selectOption({ label: '全局（获准知识库）' });
  assert.equal(await page.getByRole('checkbox', { name: '设备手册' }).isChecked(), true);
  await page.getByRole('checkbox', { name: '检修档案' }).uncheck();
  assert.equal(await picker.locator('option:checked').textContent(), '指定知识库');
  await page.getByLabel('输入问题').fill('会议');
  const submitted = page.waitForRequest(req => req.url().endsWith('/messages'));
  await page.getByRole('button', { name: '发送' }).click();
  assert.deepEqual((await submitted).postDataJSON().scope, { mode: 'knowledgeBases', knowledgeBaseIds: ['manuals', 'notes'] });
  await page.locator('.reply:not(.running)').waitFor();
  await page.reload();
  await page.getByRole('checkbox', { name: '设备手册' }).waitFor();
  assert.equal(await page.getByRole('checkbox', { name: '检修档案' }).isChecked(), false);
  await page.getByRole('button', { name: '新建会话' }).click();
  await second.getByLabel('合成资料范围').selectOption({ label: '全局（获准知识库）' });
  assert.equal(await second.getByRole('checkbox', { name: '检修档案' }).count(), 0);
  assert.equal(await second.getByRole('checkbox', { name: '设备手册' }).isChecked(), true);
  assert.equal(await second.evaluate(() => document.documentElement.scrollWidth), 375);
  await second.getByLabel('合成资料范围').selectOption({ label: '自动' });
  await page.getByLabel('选择助手').selectOption({ label: '写作助手' });
  await page.getByLabel('模型模式').selectOption({ label: '深度' });
  assert.equal(await page.getByLabel('合成资料范围').count(), 1);
  await page.getByLabel('合成资料范围').selectOption({ label: '仅 A、B' });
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
  assert.deepEqual(body.scope.files.map(file => file.fileId), ['A', 'B']);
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
  assert.equal(await page.getByRole('button', { name: '编辑提问' }).count(), 1);
  const feedback = page.getByRole('button', { name: '反馈问题' });
  assert.equal(await feedback.count(), 1);
  await feedback.click();
  await page.getByLabel('错误类别').selectOption('incomplete');
  await page.getByLabel('修正建议').fill('请说明主持人。');
  const postedFeedback = page.waitForResponse(r => r.url().endsWith('/runs/' + ref.runId + '/feedback'));
  await page.getByRole('button', { name: '提交反馈' }).click();
  const receipt = await postedFeedback;
  assert.equal(receipt.status(), 201);
  assert.equal(receipt.request().postDataJSON().category, 'incomplete');
  assert.equal(receipt.request().postDataJSON().correction, '请说明主持人。');
  await page.getByRole('status').filter({ hasText: (await receipt.json()).feedbackId }).waitFor();
  await page.getByRole('button', { name: '编辑提问' }).click();
  assert.equal(await page.getByLabel('输入问题').inputValue(), '准备会议');
  await page.getByLabel('合成资料范围').selectOption({ label: '仅 A' });
  await page.getByLabel('输入问题').fill('修改计划');
  await page.getByRole('button', { name: '发送' }).click();
  await page.locator('.reply:not(.running)').filter({ hasText: '可验证' }).waitFor();
  assert.equal(await page.locator('.reply').count(), 1);
  await page.getByLabel('会话分支').selectOption({ index: 0 });
  await page.reload();
  await page.locator('.reply').filter({ hasText: '散会前确认' }).waitFor();
  assert.equal(await page.locator('.question').textContent(), '准备会议');
  assert.equal(await page.getByLabel('合成资料范围').locator('option:checked').textContent(), '仅 A、B');
  await page.getByLabel('输入问题').fill('继续会议');
  await page.getByRole('button', { name: '发送' }).click();
  await page.locator('.reply:not(.running)').nth(1).waitFor();
  assert.deepEqual(await page.locator('.question').allTextContents(), ['准备会议', '继续会议']);
  await second.getByLabel('临时会话').check();
  await second.getByLabel('输入问题').fill('制定计划');
  await second.getByRole('button', { name: '发送' }).click();
  await second.locator('.reply').filter({ hasText: '可验证' }).waitFor();
  assert.equal(await second.getByLabel('临时会话').isChecked(), true);
  await second.getByLabel('输入问题').fill('E001 近期上报是否异常？');
  await second.getByRole('button', { name: '发送' }).click();
  const measurements = second.locator('.reply:not(.running)').nth(1);
  await measurements.waitFor();
  assert.match(await measurements.textContent(), /76℃（超限）[\s\S]*缺失 2 条/);
  assert.doesNotMatch(await measurements.textContent(), /手册/);
  await second.getByLabel('输入问题').fill('请对照手册');
  await second.getByRole('button', { name: '发送' }).click();
  const comparison = second.locator('.reply:not(.running)').nth(2);
  await comparison.waitFor();
  assert.match(await comparison.textContent(), /设备固定规则[\s\S]*手册 V3 第 32 页/);
  const manual = '仅合成设备手册 V3';
  const scope = second.getByLabel('合成资料范围');
  assert.ok((await scope.locator('option').allTextContents()).includes(manual));
  await scope.selectOption({ label: manual });
  await second.getByLabel('输入问题').fill('E001 上限是多少？');
  await second.getByRole('button', { name: '发送' }).click();
  const answer = second.locator('.reply:not(.running)').last();
  await answer.filter({ hasText: 'E001 上限为 75℃。' }).waitFor();
  assert.match(await answer.textContent(), /事实.*75℃.*推断.*现场记录/);
  const citations = answer.getByRole('button', { name: '核验引用 1' });
  assert.equal(await citations.count(), 2);
  await second.reload();
  await citations.last().click();
  const reader = second.getByRole('dialog', { name: '核验原文' });
  await reader.locator('mark').waitFor();
  assert.match(await reader.textContent(), /合成设备手册.*v3.*第 3 行/);
  assert.equal(await reader.locator('mark').textContent(), 'E001 上限为 75℃。');
  assert.equal(await reader.locator('a').count(), 0);
  await reader.getByRole('button', { name: '关闭' }).click();
  await second.getByLabel('输入问题').fill('事故原因是什么？');
  await second.getByRole('button', { name: '发送' }).click();
  await answer.filter({ hasText: '证据不足' }).waitFor();
  assert.equal(await answer.getByRole('button').count(), 0);
  await second.getByLabel('输入问题').fill('长'.repeat(7000));
  await second.getByRole('button', { name: '发送' }).click();
  await second.getByRole('alert').filter({ hasText: '缩小问题范围' }).waitFor();
});
