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
      cwd: new URL('../../../nodejs/', import.meta.url), env, execArgv: [], stdio: ['ignore','pipe','inherit','ipc'],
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
  return { start, context, home, page, backend };
}

test('等待时离开并重启独立 Worker，从唯一通知返回原会话', {
  skip: !process.env.ASSISTANT_TEST_DB && '需要隔离 PostgreSQL', timeout: 180000,
}, async t => {
  const { start, context, home, page } = await host(t, 'tasks');
  await page.goto(home);
  await page.getByRole('button', { name: '林舟' }).click();
  await page.getByRole('button', { name: '切换助手，通用助手' }).waitFor();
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
  await next.getByRole('button', { name: '打开菜单' }).click();
  await next.getByRole('button', { name: /我的任务.*1/ }).click();
  const unread = next.getByText('任务已完成', { exact: true });
  await unread.waitFor();
  assert.equal(await unread.count(), 1);
  await next.getByRole('link', { name: '返回会话' }).click();
  await next.locator('.reply').filter({ hasText: '合成会议清单' }).waitFor();
  assert.equal(new URL(next.url()).searchParams.get('conversation'), conversation);
  assert.equal(await next.locator('.reply').count(), 1);
  await next.getByRole('button', { name: '打开菜单' }).click();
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
    assert.deepEqual(await reader.boundingBox(), { x: 0, y: 0, width: 375, height: 800 });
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
    assert.deepEqual(await reader.boundingBox(), { x: 0, y: 0, width: 375, height: 800 });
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
    assert.deepEqual(await reader.boundingBox(), { x: 0, y: 0, width: 375, height: 800 });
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

async function step(child, action) {
  const message = once(child, 'message', { signal: AbortSignal.timeout(60000) });
  child.send(action);
  const [result] = await message;
  return result;
}

test('T16 仅选 V3，断开 SSE、重启 Worker 并发布 V4 后，仍只交付一次同版第 32 页', {
  skip: (!process.env.NEXUS_PAGE_READER || !process.env.ASSISTANT_TEST_DB) && '需要本地解析进程与隔离 PostgreSQL',
  timeout: 180000,
}, async t => {
  const { start, context, home, page, backend } = await host(t, 'milestone');
  const url = path => home + 'api/ai/' + path;
  async function get(path) {
    const response = await page.request.get(url(path));
    assert.equal(response.status(), 200, path);
    return response.json();
  }
  async function ask(text) {
    const submitted = page.waitForResponse(r => r.url().endsWith('/messages'));
    await page.getByLabel('输入问题').fill(text);
    await page.getByRole('button', { name: '发送', exact: true }).click();
    const response = await submitted;
    assert.equal(response.status(), 202);
    assert.deepEqual(response.request().postDataJSON().scope, { mode: 'selectedOnly', files: [version] });
    const { runId } = await response.json();
    await page.getByRole('article').getByText('正在解析资料，可关闭页面').waitFor();
    return runId;
  }
  const version = { fileId: 'pdf', versionId: 'v3' };
  assert.equal((await page.goto(home + 'bff/file-demo')).status(), 200);
  assert.equal(await page.getByLabel('图文手册 v2').count(), 1);
  assert.equal(await page.getByLabel('受限手册 v3').count(), 0);
  await page.getByLabel('图文手册 v3').check();
  await page.getByRole('button', { name: '询问 AI' }).click();
  await page.getByRole('button', { name: '林舟' }).click();
  await page.getByRole('region', { name: '仅选中资料' }).getByText('图文手册 · v3').waitFor();

  // 丢弃服务端真实的首帧，让浏览器从重新鉴权的快照恢复。
  let stream;
  await page.route('**/runs/*/events', async route => {
    const result = await route.fetch();
    stream = { url: result.url(), body: await result.text() };
    await route.abort('connectionreset');
  }, { times: 1 });
  const runId = await ask('E001 上限是多少？');
  const path = 'runs/' + runId;
  assert.equal(stream.url, url(path + '/events'));
  assert.match(stream.body, /event: resync\ndata: .*WaitingForTask/);
  const conversation = new URL(page.url()).searchParams.get('conversation');
  const first = start('milestone.mjs');
  const pending = await step(first, 'scan');
  assert.deepEqual(pending.reads, [{ runId, ...version }]);
  assert.deepEqual(pending.sent, []);
  await page.goto('about:blank');
  first.kill('SIGKILL');
  await once(first, 'exit');
  await step(backend, 'publish');
  const worker = start('milestone.mjs');
  await step(worker, 'publish');
  assert.equal((await get(path)).state, 'WaitingForTask');
  const resumed = await step(worker, 'complete-v3');
  assert.deepEqual(resumed.reads, [{ runId, ...version }]);
  assert.equal(resumed.sent.length, 1);
  const turn = await get(path);
  assert.equal(turn.runId, runId);
  assert.equal(turn.state, 'Completed', turn.reason);
  assert.deepEqual(turn.segments.map(s => s.text), ['E001 上限为 75℃。']);
  const [evidenceId] = turn.segments[0].evidenceIds;
  const model = JSON.stringify(resumed.sent);
  assert.ok(model.includes(evidenceId));
  assert.match(model, /E001 上限为 75℃。/);
  assert.doesNotMatch(model, /E002|60℃|80℃|85℃|95℃|private|v2|v4/);
  assert.deepEqual(await step(worker, 'scan'), { reads: [], sent: [] });
  assert.deepEqual(await get(path), turn);
  await page.goto(home + '?conversation=' + conversation);
  const citation = page.getByRole('button', { name: '核验引用 1' });
  await citation.waitFor();
  assert.equal(await page.locator('.reply [data-segment]').count(), 1);
  assert.match(await page.locator('.reply').textContent(), /75℃/);
  const opened = page.waitForResponse(url(path + '/evidence/' + evidenceId));
  await citation.click();
  const ref = await (await opened).json();
  assert.deepEqual(ref.source, version);
  assert.equal(ref.locator.page, 32);
  const reader = page.getByRole('dialog', { name: '核验原文' });
  assert.equal(await reader.locator('mark').textContent(), 'E001 上限为 75℃。');
  assert.match(await reader.textContent(), /图文手册.*v3.*第 32 页/);
  await reader.getByRole('img').evaluate(img => img.decode());
  await reader.getByLabel('引用区域').waitFor();
  await reader.getByRole('button', { name: '关闭' }).click();

  const reconnect = async cursor => {
    const response = await page.request.get(url(path + '/events'), { headers: { 'Last-Event-ID': cursor } });
    assert.equal(response.status(), 200);
    return response.text();
  };
  const frames = await reconnect(/^id: (\d+)/.exec(stream.body)[1]);
  assert.equal(frames, 'id: ' + turn.sequence + '\nevent: resync\ndata: {"state":"Completed"}\n\n');
  assert.equal(await reconnect(turn.sequence), '');
  assert.deepEqual((await get('tasks')).filter(task => task.runId === runId).map(task => task.unread), [true]);
  const gap = await ask('事故原因是什么？');
  assert.deepEqual(await step(worker, 'scan'), { reads: [], sent: [] });
  assert.equal((await get('runs/' + gap)).reason, 'noMatch');
  const status = page.getByRole('article').getByRole('status');
  await status.filter({ hasText: '正在解析资料' }).waitFor({ state: 'hidden' });
  assert.match(await status.textContent(), /证据不足.*现场记录/);

  async function post(target, data, expected = 202) {
    const response = await page.request.post(url(target), {
      data, headers: { origin: new URL(home).origin, 'x-nexus-csrf': '1' },
    });
    assert.equal(response.status(), expected, target);
    return response.json();
  }
  // 最新版通过公开契约显式指定，不能改变 File 已锁定的分支。
  const latest = { mode: 'knowledgeBases', knowledgeBaseIds: ['line'], latestFileId: 'pdf' };
  async function requestLatest() {
    const chat = await post('conversations', { assistantId: 'general', requestId: randomUUID() }, 201);
    const ref = await post('conversations/' + chat.conversationId + '/messages',
      { requestId: 'latest', text: '最新 E001 上限？', scope: latest, intent: 'ask' });
    return 'runs/' + ref.runId;
  }
  const choose = page.getByRole('button', { name: '另询图文手册最新版' });
  assert.equal(await choose.count(), 1);
  await choose.click();
  await page.getByLabel('输入问题').fill('最新 E001 上限？');
  const submitted = page.waitForResponse(r => r.url().endsWith('/messages'));
  await page.getByRole('button', { name: '发送', exact: true }).click();
  const response = await submitted;
  assert.deepEqual(response.request().postDataJSON().scope, latest);
  const active = 'runs/' + (await response.json()).runId;
  assert.notEqual(new URL(page.url()).searchParams.get('conversation'), conversation);
  await page.getByRole('article').getByText('正在解析资料，可关闭页面').waitFor();
  const cancelled = await requestLatest();
  const cancel = { requestId: 'cancel', action: 'cancel' };
  const receipt = await post(cancelled + '/commands', cancel);
  assert.deepEqual(await post(cancelled + '/commands', cancel), receipt);
  const steer = { requestId: 'add', action: 'steer', text: '仅列出条款' };
  const added = await post(active + '/commands', steer);
  assert.deepEqual(await post(active + '/commands', steer), added);
  const waiting = await get(active);
  assert.equal(waiting.state, 'WaitingForTask');
  assert.deepEqual(await step(worker, 'scan'), {
    reads: [{ runId: waiting.runId, fileId: 'pdf', versionId: 'v4' }], sent: [],
  });
  assert.equal((await get(active)).state, 'WaitingForTask');
  const missed = await step(worker, 'ready-v4');
  assert.deepEqual(missed, { reads: [], sent: [] });
  assert.equal((await get(active)).state, 'WaitingForTask');
  const recovered = await step(worker, 'scan');
  assert.deepEqual(recovered.reads, [{ runId: waiting.runId, fileId: 'pdf', versionId: 'v4' }]);
  assert.equal(recovered.sent.length, 1);
  assert.match(JSON.stringify(recovered.sent), /仅列出条款/);
  assert.doesNotMatch(JSON.stringify(recovered.sent), /75℃|85℃|95℃/);
  const current = await get(active);
  assert.deepEqual(current.additions, ['仅列出条款']);
  assert.deepEqual(current.segments.map(s => s.text), ['E001 上限为 80℃。']);
  await page.locator('.reply').filter({ hasText: '80℃' }).waitFor();
  assert.equal((await get(path)).segments[0].text, 'E001 上限为 75℃。');
  const openedLatest = await get(active + '/evidence/' + current.segments[0].evidenceIds[0]);
  assert.deepEqual(openedLatest.source, { fileId: 'pdf', versionId: 'v4' });
  assert.equal((await get(cancelled)).state, 'Cancelled');
  assert.deepEqual(await step(worker, 'scan'), { reads: [], sent: [] });
  assert.deepEqual(await get(active), current);
  assert.equal((await get(cancelled)).state, 'Cancelled');

  const history = 'conversations?q=' + encodeURIComponent('75℃');
  assert.ok((await get(history)).some(entry => entry.conversationId === conversation && entry.snippet.includes('75℃')));
  await page.goto(home + 'bff/file-demo');
  await page.getByLabel('图文手册 v3').check();
  await page.getByRole('button', { name: '询问 AI' }).click();
  await page.getByRole('region', { name: '仅选中资料' }).getByText('图文手册 · v3').waitFor();
  // 另一页在已发布 V4 后重新核验，撤权时仍停在 V3 的原文上。
  const other = await context.newPage();
  await other.goto(home + '?conversation=' + conversation + '&branch=' + runId);
  const cite = other.getByRole('button', { name: '核验引用 1' });
  await cite.click();
  const original = other.getByRole('dialog', { name: '核验原文' });
  await original.getByText(/图文手册.*v3.*第 32 页/).waitFor();
  assert.deepEqual(await original.boundingBox(), { x: 0, y: 0, width: 375, height: 800 });
  await original.getByLabel('引用区域').waitFor();
  const blocked = await ask('E001 上限是多少？');
  await step(backend, 'revoke');
  await step(worker, 'revoke');
  await original.getByRole('button', { name: '关闭' }).click();
  await cite.click();
  await other.getByRole('alert').filter({ hasText: '无法核验' }).waitFor();
  assert.doesNotMatch(await other.locator('body').textContent(), /75℃|80℃|图文手册|事故原因|下载/);
  assert.equal(await other.getByRole('img').count(), 0);
  assert.deepEqual(await step(worker, 'scan'), { reads: [], sent: [] });
  for (const target of [path, path + '/events', path + '/evidence/' + evidenceId, 'conversations/' + conversation,
    'runs/' + blocked, 'runs/' + blocked + '/events']) {
    const denied = await page.request.get(url(target));
    assert.equal(denied.status(), 403, target);
    assert.deepEqual(await denied.json(), { statusCode: 403 });
  }
  assert.deepEqual(await get(history), []);
  const visible = JSON.stringify([await get('conversations'), await get('tasks')]);
  for (const marker of [runId, blocked, conversation, evidenceId, '75℃', '图文手册']) {
    assert.ok(!visible.includes(marker), marker);
  }
  await page.goto(home + '?conversation=' + conversation);
  await page.getByRole('alert').filter({ hasText: '重新选择' }).waitFor();
  assert.doesNotMatch(await page.locator('body').textContent(), /75℃|图文手册|事故原因/);
  assert.deepEqual(await get(active), current);
});

test('首批 PDF 的文字结论、图纸和扫描页覆盖提示与纯扫描拒绝', {
  skip: (!process.env.NEXUS_PAGE_READER || !process.env.ASSISTANT_TEST_DB) && '需要本地解析进程与隔离 PostgreSQL',
  timeout: 180000,
}, async t => {
  const { start, home, page } = await host(t, 'file-wait');
  const cases = [
    ['标志手册', /第 32 页.*图片或图纸未分析/],
    ['设备照片手册', /第 32 页.*图片或图纸未分析/],
    ['接线图手册', /第 32 页.*图纸未分析/],
    ['部分扫描手册', /第 33 页.*扫描.*未分析/],
    ['纯扫描手册', /纯扫描.*无法分析/],
  ];
  for (const [i, [name, notice]] of cases.entries()) {
    await page.goto(home + 'bff/file-demo');
    const file = page.getByLabel(name + ' v3');
    assert.equal(await file.count(), 1, name);
    await file.check();
    await page.getByRole('button', { name: '询问 AI' }).click();
    if (!i) await page.getByRole('button', { name: '林舟' }).click();
    await page.getByRole('region', { name: '仅选中资料' }).getByText(name + ' · v3').waitFor();
    await page.getByLabel('输入问题').fill('E001 温度上限是多少？');
    await page.getByRole('button', { name: '发送', exact: true }).click();
    const reply = page.getByRole('article');
    await reply.getByText('正在解析资料，可关闭页面').waitFor();
    assert.deepEqual(await once(start('file-wait.mjs'), 'exit'), [0, null]);
    await reply.getByText(notice).waitFor();
    assert.doesNotMatch(await reply.textContent(), /85℃|95 C/);
    const citation = reply.getByRole('button', { name: '核验引用 1' });
    if (name === '纯扫描手册') {
      assert.equal(await citation.count(), 0);
      assert.doesNotMatch(await reply.textContent(), /75℃/);
      continue;
    }
    assert.match(await reply.textContent(), /E001 上限为 75℃/);
    await citation.click();
    const reader = page.getByRole('dialog', { name: '核验原文' });
    await reader.locator('mark').waitFor();
    assert.match(await reader.textContent(), /v3.*第 32 页.*区域.*75℃/);
    assert.equal(await reader.getByRole('img').count(), 0);
    await reader.getByRole('button', { name: '关闭' }).click();
  }
});
