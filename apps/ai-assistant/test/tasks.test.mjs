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

test('从同版引用打开第 32 页和两种原图，文字可核验，OCR 显示复核提示', {
  skip: (!process.env.NEXUS_PAGE_READER || !process.env.ASSISTANT_TEST_DB) && '需要本地解析进程与隔离 PostgreSQL',
  timeout: 180000,
}, async t => {
  const { start, home, page } = await host(t, 'file-wait');
  for (const [i, name] of ['图文手册', '扫描条 PNG', '扫描条 JPG'].entries()) {
    await page.goto(home + 'bff/file-demo');
    await page.getByLabel(name + ' v3').check();
    await page.getByRole('button', { name: '询问 AI' }).click();
    if (!i) await page.getByRole('button', { name: '林舟' }).click();
    await page.getByRole('region', { name: '仅选中资料' }).getByText(name + ' · v3').waitFor();
    await page.getByLabel('输入问题').fill('E001 上限是多少？');
    await page.getByRole('button', { name: '发送', exact: true }).click();
    await page.getByRole('article').getByText('正在解析资料，可关闭页面').waitFor();
    assert.deepEqual(await once(start('file-wait.mjs'), 'exit'), [0, null]);
    const reply = page.getByRole('article');
    const citation = reply.getByRole('button', { name: '核验引用 1' });
    await citation.waitFor();
    assert.match(await reply.textContent(), i ? /需复核/ : /75℃/);
    assert.doesNotMatch(await reply.textContent(), /75.5 kPa/);
    await citation.click();
    const reader = page.getByRole('dialog', { name: '核验原文' });
    await reader.locator('mark').waitFor();
    assert.match(await reader.textContent(), new RegExp(name + '.*v3.*' + (i ? '原图.*OCR' : '第 32 页.*原文')));
    assert.equal(await reader.locator('mark').textContent(), i ? 'E001 75.5 kPa' : 'E001 上限为 75℃。');
    const image = reader.getByRole('img');
    await image.evaluate(img => img.decode());
    const view = await image.boundingBox();
    const region = await reader.getByLabel('引用区域').boundingBox();
    const y = view.y + view.height * (i ? 0.5 : 140 / 320);
    assert.ok(region.y < y && region.y + region.height > y && region.width < view.width);
    await reader.getByRole('button', { name: '关闭' }).click();
  }
});

test('从合成 File 答复打开 Excel 和 CSV 原行，过期与缺失公式只显示复核提示', {
  skip: !process.env.ASSISTANT_TEST_DB && '需要隔离 PostgreSQL', timeout: 180000,
}, async t => {
  const { start, home, page } = await host(t, 'file-wait');
  await page.goto(home + 'bff/file-demo');
  assert.equal(await page.getByLabel('压力表 v2').count(), 1);
  await page.getByLabel('压力表 v2').check();
  await page.getByLabel('测量明细 v7').check();
  await page.getByRole('button', { name: '询问 AI' }).click();
  await page.getByRole('button', { name: '林舟' }).click();
  await page.getByRole('region', { name: '仅选中资料' }).getByText('压力表 · v2').waitFor();
  async function ask(code) {
    await page.getByLabel('输入问题').fill(code + ' 读数？');
    await page.getByRole('button', { name: '发送', exact: true }).click();
    await page.getByRole('article').getByText('正在解析资料，可关闭页面').waitFor();
    assert.deepEqual(await once(start('file-wait.mjs'), 'exit'), [0, null]);
  }
  await ask('E001');
  async function open(number, versionId, locator, expected) {
    const response = page.waitForResponse(r => r.url().includes('/evidence/'));
    await page.getByRole('button', { name: '核验引用 ' + number }).last().click();
    const data = await (await response).json();
    assert.equal(data.source.versionId, versionId);
    assert.deepEqual(data.locator, locator);
    const reader = page.getByRole('dialog', { name: '核验原文' });
    await reader.locator('mark').waitFor();
    assert.ok((await reader.textContent()).includes(versionId + ' · ' + locator.label));
    assert.match(await reader.locator('mark').textContent(), expected);
    await reader.getByRole('button', { name: '关闭' }).click();
  }
  await open(1, 'v2', { kind:'cells', line:5, sheet:'压力', range:'A5:D5', label:'压力 · A5:D5' },
    /E001.*75.5.*kPa.*缓存过期，不参与计算/);
  await open(2, 'v7', { kind:'cells', line:4, range:'A4:C4', label:'CSV 第 4 行 · 第 1–3 列' }, /E001.*76.2.*kPa/);
  assert.doesNotMatch(await page.locator('body').textContent(), /171/);
  await ask('E003');
  await page.getByRole('article').getByText(/E003.*缓存缺失，不参与计算/).waitFor();
  await open(1, 'v2', { kind:'cells', line:6, sheet:'压力', range:'A6:D6', label:'压力 · A6:D6' }, /缓存缺失/);
});

test('从结构化文档回答打开同版段落、表格、幻灯片对象及长文的原始行', {
  skip: !process.env.ASSISTANT_TEST_DB && '需要隔离 PostgreSQL', timeout: 240000,
}, async t => {
  const { start, home, page } = await host(t, 'file-wait');
  async function select(name, version, login = false) {
    await page.goto(home + 'bff/file-demo');
    const option = page.getByLabel(name + ' ' + version);
    assert.equal(await option.count(), 1);
    await option.check();
    await page.getByRole('button', { name: '询问 AI' }).click();
    if (login) await page.getByRole('button', { name: '林舟' }).click();
    await page.getByRole('region', { name: '仅选中资料' }).getByText(name + ' · ' + version).waitFor();
  }
  async function verify(code, fileId, versionId, limit, locator) {
    await page.getByLabel('输入问题').fill(code + ' 上限？');
    await page.getByRole('button', { name: '发送', exact: true }).click();
    await page.getByRole('article').getByText('正在解析资料，可关闭页面').waitFor();
    assert.deepEqual(await once(start('file-wait.mjs'), 'exit'), [0, null]);
    const excerpt = code + ' 上限为 ' + limit + '℃。';
    const answer = page.locator('.reply').filter({ hasText: excerpt }).last();
    await answer.waitFor();
    const response = page.waitForResponse(r => r.url().includes('/evidence/'));
    await answer.getByRole('button', { name: '核验引用 1' }).click();
    const data = await (await response).json();
    assert.deepEqual(data.source, { fileId, versionId });
    assert.deepEqual(data.locator, locator);
    const reader = page.getByRole('dialog', { name: '核验原文' });
    await reader.locator('mark').waitFor();
    assert.ok((await reader.textContent()).includes(versionId + ' · ' + locator.label));
    assert.equal(await reader.locator('mark').textContent(), excerpt);
    await reader.getByRole('button', { name: '关闭' }).click();
  }

  await select('温控 Word', 'v4', true);
  await verify('E001', 'word', 'v4', 75, { kind: 'section', headings: ['设备', '温控'],
    paragraph: 4, label: '设备 / 温控 · 第 4 段' });
  await verify('E002', 'word', 'v4', 68, { kind: 'section', headings: ['设备', '温控'],
    table: 1, row: 2, column: 2, paragraph: 1, label: '设备 / 温控 · 表 1 第 2 行第 2 列 · 第 1 段' });
  await select('温控 PPTX', 'v6');
  await verify('E001', 'slides', 'v6', 72, { kind: 'slide', page: 2, objectId: 2, objectName: '阈值框',
    label: '第 2 张幻灯片 · 对象 2 阈值框' });
  await select('温控 Markdown', 'v8');
  await verify('E001', 'markdown', 'v8', 79, { kind: 'lines', headings: ['设备', '温控'],
    line: 505, label: '设备 / 温控 · 第 505 行' });
  await select('设备手册', 'v3');
  await verify('E001', 'manual', 'v3', 75, { kind: 'lines', headings: [], line: 3, label: '第 3 行' });
});
