import test from 'node:test';
import assert from 'node:assert/strict';
import { createServer } from 'vite';
import { chromium } from 'playwright-core';

const root = '/api/ai/private-attachments';
const id = crypto.randomUUID();
const conversation = root + '/conversations/' + id;
const text = 'E001 上限为 75℃。';
const sample = { name: '校验.txt', mimeType: 'text/plain', buffer: Buffer.from('合成\n' + text) };
const version = { fileName: sample.name, version: 1, fileId: crypto.randomUUID(), versionId: crypto.randomUUID(),
  expiresAt: Date.now() + 86400000 };

// 浏览器仅使用公开的 HTTP 契约样例。IAM 和 File 的执行由真实站点联调验证。
async function open(t, width = 375) {
  const server = await createServer({ server: { port: 0, host: '127.0.0.1' } });
  await server.listen();
  t.after(() => server.close());
  const browser = await chromium.launch({ channel: 'chrome' });
  t.after(() => browser.close());
  const page = await browser.newPage({ viewport: { width, height: 800 } });
  page.setDefaultTimeout(30000);
  const user = { username: '林舟', permissions: ['Assistant.Access', 'Attachment.Upload'] };
  await page.route('**/bff/user', route => route.fulfill({ json: user }));
  await page.route('**/api/ai/assistants', route => route.fulfill({ status: 404 }));
  await page.route('**' + root, route => route.fulfill({ json: { ...version, conversationId: id } }));
  const view = { ...version, turns: [] };
  const headers = { 'X-Nexus-Actions': 'Ask,Reuse,Result,Replay,Cancel,Preview,Download' };
  await page.route('**' + conversation, route => route.fulfill({ json: view, headers }));
  return { page, base: server.resolvedUrls.local[0], view, headers, user };
}

test('无个人会话权限时可单独上传一个 TXT，页面只在服务端允许时提供选择器', async t => {
  const { page, base, user } = await open(t);
  await page.goto(base);
  const input = page.getByLabel('私有附件');
  await page.locator('footer').waitFor();
  assert.equal(await input.count(), 1);
  const [upload] = await Promise.all([page.waitForRequest('**' + root), input.setInputFiles(sample)]);
  const { requestId, ...body } = upload.postDataJSON();
  assert.ok(requestId);
  assert.equal(upload.headers()['x-nexus-csrf'], '1');
  assert.deepEqual(body, { fileName: sample.name, content: sample.buffer.toString('base64') });
  await page.getByRole('region', { name: '仅选中资料' }).getByText('校验.txt · V1').waitFor();
  assert.equal(new URL(page.url()).search, '?attachment=' + id);
  assert.equal(await input.count(), 0);
  user.permissions = ['Assistant.Access'];
  await page.goto(base);
  await page.getByText('附件上传暂未开放').waitFor();
  assert.equal(await input.count(), 0);

  // 已从 File 启动时，即使用户可上传也不能混入一个附件。
  user.permissions.push('Attachment.Upload');
  await page.route('**/api/ai/file-qa/conversations/' + id, route => route.fulfill({
    headers: { 'X-Nexus-Actions': 'FileQa.Ask' },
    json: { conversationId: id, assistantId: 'manual', temporary: false, mode: 'selectedOnly',
      launchFiles: [{ ...version, fileName: '企业手册.txt' }], turns: [] },
  }));
  await page.goto(base + '?fileConversation=' + id);
  await page.getByText('企业手册.txt · V1').waitFor();
  const requests = [];
  page.on('request', req => requests.push(req.url()));
  assert.equal(await input.count(), 0);
  for (const type of ['drop', 'paste']) assert.ok(await transfer(page, type));
  assert.equal(await page.getByLabel('输入问题').inputValue(), '');
  assert.ok(!requests.some(path => path.includes(root)));
});

function transfer(page, type) {
  return page.evaluate(type => {
    const files = new DataTransfer();
    files.setData('text/plain', '不能夹带为问题');
    files.items.add(new File(['合成\nE001 上限为 75℃。'], '校验.txt', { type: 'text/plain' }));
    if (type === 'multiple') files.items.add(new File(['2'], 'b.txt'));
    const options = { bubbles: true, cancelable: true };
    const event = type === 'paste' ? new ClipboardEvent(type, { ...options, clipboardData: files }) :
      new DragEvent('drop', { ...options, dataTransfer: files });
    return !document.dispatchEvent(event);
  }, type);
}

test('拒绝多份、非 TXT、空文件、无效 UTF-8 和超限内容，允许恰好 1 MiB、拖放和文件粘贴', async t => {
  const { page, base } = await open(t, 1280);
  const writes = [];
  page.on('request', req => { if (req.method() === 'POST') writes.push(req); });
  await page.goto(base);
  const input = page.getByLabel('私有附件');
  const alert = page.getByRole('alert');
  await input.waitFor();
  assert.ok(await transfer(page, 'multiple'));
  await alert.waitFor();
  for (const bad of [{ name: 'test.csv' }, { buffer: Buffer.alloc(0) }, { buffer: Buffer.from([255]) },
    { buffer: Buffer.alloc(1048577, 'A') }]) {
    await input.setInputFiles({ ...sample, ...bad });
    await alert.waitFor({ timeout: 3000 });
    assert.equal(writes.length, 0);
  }
  await input.setInputFiles({ ...sample, buffer: Buffer.alloc(1048576, 'A') });
  await page.getByText('校验.txt · V1').waitFor();
  assert.equal(Buffer.from(writes[0].postDataJSON().content, 'base64').length, 1048576);
  for (const type of ['drop', 'paste']) {
    await page.goto(base);
    await input.waitFor();
    assert.ok(await transfer(page, type));
    await page.getByText('校验.txt · V1').waitFor();
    assert.equal(writes.at(-1).postDataJSON().content, sample.buffer.toString('base64'));
  }
  assert.equal(writes.length, 3);
});

const question = 'E001 的上限是多少？';
const runId = crypto.randomUUID();
const run = root + '/runs/' + runId;
const evidenceId = 'ev_' + crypto.randomUUID();
const source = run + '/evidence/' + evidenceId;
const answer = { status: 'completed', answer: '合成设备上限是 75℃。', evidence: [{ evidenceId, first: 2, last: 2, excerpt: text }] };

test('仅提交本人问题，回放等待任务，查看同版回答、原行并独立下载，在新会话复用', async t => {
  const { page, base, view } = await open(t);
  const reused = crypto.randomUUID();
  await page.route('**' + conversation + '/messages', route => {
    view.turns.push({ runId, text: question });
    return route.fulfill({ json: { runId } });
  });
  await page.route('**' + run + '/events', route => route.fulfill({
    contentType: 'text/event-stream', body: 'id: 1\nevent: result\ndata: {"status":"waiting"}\n\n',
  }));
  await page.route('**' + run, route => route.fulfill({ json: answer }));
  await page.route('**' + source + '/preview', route => route.fulfill({ json: { lines: [text] } }));
  await page.route('**' + source + '/download', route => route.fulfill({
    contentType: 'application/octet-stream', body: sample.buffer,
    headers: { 'Content-Disposition': "attachment; filename*=UTF-8''" + encodeURIComponent(sample.name) },
  }));
  await page.route('**' + conversation + '/reuse', route => route.fulfill({ json: { conversationId: reused } }));
  await page.route('**' + root + '/conversations/' + reused, route => route.fulfill({ json: { ...version, turns: [] } }));
  await page.goto(base + '?attachment=' + id);
  const input = page.getByLabel('输入问题');
  await page.getByText('校验.txt · V1').waitFor();
  assert.ok(await input.isVisible());
  await input.fill(question);
  const [ask] = await Promise.all([
    page.waitForRequest('**' + conversation + '/messages'), page.waitForRequest('**' + run + '/events'),
    input.press('Enter'),
  ]);
  assert.deepEqual(ask.postDataJSON(), { requestId: ask.postDataJSON().requestId, text: question });
  await page.locator('.reply').getByText(answer.answer).waitFor();
  await page.getByText('第 2 行').waitFor();
  await page.getByRole('button', { name: '预览原文' }).click();
  await page.getByLabel('原文预览').getByText(text).waitFor();
  const [download] = await Promise.all([page.waitForEvent('download'), page.getByText('下载原件').click()]);
  assert.equal(download.suggestedFilename(), sample.name);
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 375);
  await page.getByText('在新会话复用').click();
  await page.waitForURL(base + '?attachment=' + reused);
  await page.getByText('校验.txt · V1').waitFor();
  assert.equal(await page.locator('.reply').count(), 0);
  assert.equal(await page.getByLabel('输入问题').count(), 0);
  assert.equal(await page.getByText('在新会话复用').count(), 0);
});

test('恢复本人任务后仅可停止，撤销回放权限时不订阅，停止结果不再轮询', async t => {
  const { page, base, view, headers } = await open(t);
  view.turns.push({ runId, text: question });
  headers['X-Nexus-Actions'] = 'Result,Cancel';
  let cancelled = false;
  const paths = [];
  page.on('request', req => paths.push(new URL(req.url()).pathname));
  await page.route('**' + run, route => route.fulfill({ json: { status: cancelled ? 'cancelled' : 'waiting' } }));
  await page.route('**' + run + '/cancel', route => {
    cancelled = true;
    return route.fulfill({ json: { status: 'cancelled' } });
  });
  await page.goto(base + '?attachment=' + id);
  await page.getByText('正在等待回答').waitFor();
  assert.equal(await page.getByLabel('输入问题').count(), 0);
  assert.equal(await page.getByText('在新会话复用').count(), 0);
  assert.equal(await page.getByText('停止任务').count(), 1);
  await page.getByText('停止任务').click();
  await page.getByText('任务已停止').waitFor();
  assert.ok(!paths.includes(run + '/events'));
});

test('独立下载被拒或到期时清空问题、回答、预览和选择，晚到响应无法恢复正文', async t => {
  const { page, base, view, headers } = await open(t);
  const url = base + '?attachment=' + id;
  view.turns.push({ runId, text: question });
  headers['X-Nexus-Actions'] = 'Result,Download';
  await page.route('**' + run, route => route.fulfill({ json: answer }));
  await page.route('**' + source + '/download', route => route.fulfill({ status: 403 }));
  await page.clock.install({ time: new Date(version.expiresAt - 86400000) });
  await page.goto(url);
  await page.getByText(answer.answer).waitFor();
  assert.equal(await page.getByText('预览原文').count(), 0);
  const closed = async () => {
    await page.getByRole('alert').waitFor({ timeout: 5000 });
    assert.doesNotMatch(await page.locator('main').innerText(), /校验|E001|75℃/);
  };
  await page.getByText('下载原件').click();
  await closed();
  headers['X-Nexus-Actions'] = 'Result,Preview';
  await page.goto(url);
  await page.getByText(answer.answer).waitFor();
  assert.equal(await page.getByText('下载原件').count(), 0);
  const preview = page.waitForRequest('**' + source + '/preview');
  const response = Promise.withResolvers();
  await page.route('**' + source + '/preview', async route => {
    await response.promise;
    await route.fulfill({ json: { lines: [text] } });
  });
  await page.getByText('预览原文').click();
  await preview;
  await page.clock.fastForward(86400000);
  await closed();
  response.resolve();
  await closed();
  await page.reload();
  await closed();
});

test('同时具备上传权限和普通助手时，手机对话只接收文本，切换到桌面后可选附件', async t => {
  const { page, base, user } = await open(t);
  user.userId = crypto.randomUUID();
  await page.route('**/api/ai/assistants', route => route.fulfill({
    json: [{ assistantId: 'general', name: '通用助手', models: ['auto'] }],
  }));
  const writes = [];
  page.on('request', req => {
    if (req.url().endsWith(root)) writes.push(req.method());
  });
  await page.goto(base);
  await page.getByRole('button', { name: /通用助手/ }).waitFor();
  assert.equal(await page.locator('input[type=file]').count(), 0);
  for (const type of ['drop', 'paste']) assert.ok(await transfer(page, type));
  assert.equal(await page.getByLabel('输入问题').inputValue(), '');
  await page.setViewportSize({ width: 1280, height: 800 });
  await page.getByLabel('私有附件').waitFor();
  await page.setViewportSize({ width: 375, height: 800 });
  await page.getByLabel('私有附件').waitFor({ state: 'detached' });
  assert.deepEqual(writes, []);
});
