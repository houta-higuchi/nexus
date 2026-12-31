import test from 'node:test';
import assert from 'node:assert/strict';
import { createServer } from 'vite';
import { chromium } from 'playwright-core';

// 仅回归浏览器对公开 HTTP 契约的处理。真实身份和资源授权由 FileAnswerBrowserTests 验证。
const conversationId = crypto.randomUUID();
const conversation = '/api/ai/file-qa/conversations/' + conversationId;
const source = { fileId: crypto.randomUUID(), versionId: crypto.randomUUID() };
const scope = { mode: 'selectedOnly', files: [source] };
const manual = { ...source, fileName: 'sample.txt', version: 3, type: 'text/plain' };

async function open(t, view, { hasTouch = false } = {}) {
  const server = await createServer({ server: { port: 0 } });
  await server.listen();
  t.after(() => server.close());
  const browser = await chromium.launch({ channel: 'chrome' });
  t.after(() => browser.close());
  const page = await browser.newPage({ hasTouch, viewport: { width: 375, height: 800 } });
  page.setDefaultTimeout(15000);
  await page.route('**/bff/user', route => route.fulfill({ json: { username: '林舟' } }));
  await page.route('**' + conversation, route => route.fulfill({
    headers: view.actions ? { 'X-Nexus-Actions': view.actions } : {},
    json: {
      conversationId, assistantId: 'manual', temporary: false, mode: 'selectedOnly',
      launchFiles: view.launchFiles ?? [manual], turns: view.turns ?? [],
    },
  }));
  if (view.tasks) await page.route('**/api/ai/file-qa/tasks', route => route.fulfill({ json: view.tasks }));
  await page.goto(server.resolvedUrls.local[0] + '?fileConversation=' + conversationId);
  await page.getByRole('region', { name: '仅选中资料' }).getByText('sample.txt · V3').waitFor();
  return page;
}

test('文件会话只有取得提问许可才显示输入框，不能切换模型或技能', async t => {
  const view = { actions: 'FileQa.Evidence, FileQa.Ask' };
  const page = await open(t, view);
  const input = page.getByLabel('输入问题');
  assert.ok(await input.isVisible());
  assert.equal(await page.getByLabel(/模型模式|本轮技能|个人记忆/).count(), 0);
  view.actions = undefined;
  await page.reload();
  await page.getByText('sample.txt · V3').waitFor();
  assert.equal(await input.count(), 0);
});

const answer = { runId: crypto.randomUUID(), inputMessageId: crypto.randomUUID() };
const run = '/api/ai/file-qa/runs/' + answer.runId;
const text = 'E001 的温度上限是多少？';
const evidenceId = crypto.randomUUID();
const fact = { text: 'E001 的温度上限是 75℃。', kind: 'fact', evidenceIds: [evidenceId],
  citations: [{ evidenceId, number: 1 }] };
const snapshot = { ...answer, state: 'Completed', sequence: '2', segments: [fact], outputMessageId: crypto.randomUUID() };

test('文件提问按原序提交同一文件的两版，按执行回放并在事实旁显示同版原始行号', async t => {
  const older = { fileId: source.fileId, versionId: crypto.randomUUID() };
  const page = await open(t, {
    actions: 'FileQa.Ask,FileQa.Evidence',
    launchFiles: [{ ...manual, ...older, version: 2 }, manual],
  });
  await page.route('**' + conversation + '/messages', route => route.fulfill({ status: 202, json: answer }));
  await page.route('**' + run + '/events', route => route.fulfill({
    contentType: 'text/event-stream',
    body: 'id: 1\nevent: answer\ndata: ' + JSON.stringify({ state: 'Running', segment: fact }) +
      '\n\nid: 2\nevent: terminal\ndata: ' + JSON.stringify({ state: 'Completed', outputMessageId: snapshot.outputMessageId }) + '\n\n',
  }));
  await page.route('**' + run, route => route.fulfill({ json: snapshot }));
  await page.route('**' + run + '/evidence/' + evidenceId, route => route.fulfill({
    json: { source, evidenceId, excerpt: 'E001 上限为 75℃。', locator: { kind: 'lines', first: 4, last: 4 } },
  }));
  const input = page.getByLabel('输入问题');
  await input.fill(text);
  const [ask, replay, read] = await Promise.all([
    page.waitForRequest('**' + conversation + '/messages'), page.waitForRequest('**' + run + '/events'),
    page.waitForRequest('**' + run), input.press('Enter'),
  ]);
  const { requestId, ...body } = ask.postDataJSON();
  assert.ok(requestId);
  assert.deepEqual(body, { intent: 'ask', scope: { mode: 'selectedOnly', files: [older, source] }, text });
  assert.equal(ask.headers()['x-nexus-csrf'], '1');
  assert.equal(replay.headers()['last-event-id'], '0');
  assert.equal(read.method(), 'GET');
  const article = page.getByRole('article');
  await article.getByText('sample.txt · V3 · 第 4 行').waitFor();
  assert.equal(await article.getByText(/温度上限是 75℃/).count(), 1);
  assert.equal(await article.getByText('E001 上限为 75℃。', { exact: true }).count(), 1);
  assert.equal(await article.getByRole('button', { name: /核验引用|预览|下载/ }).count(), 0);
});

test('刷新后追问沿用原版，编辑追问保留原父消息，撤权后隐藏已有回答', async t => {
  const followUp = { ...snapshot, runId: crypto.randomUUID(), inputMessageId: crypto.randomUUID(),
    outputMessageId: crypto.randomUUID(), parentMessageId: snapshot.outputMessageId, scope,
    text: '事故原因呢？', segments: [{ kind: 'gap', text: '证据不足。', evidenceIds: [] }] };
  const page = await open(t, { actions: 'FileQa.Ask', turns: [{ ...snapshot, text, scope }, followUp] });
  const article = page.getByRole('article');
  assert.match(await page.locator('body').innerText(), /75℃/);
  await article.getByText(/证据不足/).waitFor();
  assert.equal(await article.getByRole('button', { name: /核验引用/ }).count(), 0);
  const input = page.getByLabel('输入问题');
  async function submit(status, question, branch) {
    await page.route('**' + conversation + '/messages', route => route.fulfill({ status }), { times: 1 });
    await input.fill(question);
    const [ask] = await Promise.all([page.waitForRequest('**' + conversation + '/messages'), input.press('Enter')]);
    const { requestId, ...body } = ask.postDataJSON();
    assert.ok(requestId);
    assert.deepEqual(body, { intent: 'ask', scope, text: question, ...branch });
  }
  await submit(409, '有现场记录吗？', { parentMessageId: followUp.outputMessageId });
  await page.getByRole('alert').waitFor();
  await article.getByRole('button', { name: '编辑提问' }).last().click();
  assert.equal(await input.inputValue(), followUp.text);
  await submit(403, 'E002 呢？', { editMessageId: followUp.inputMessageId, parentMessageId: snapshot.outputMessageId });
  await page.getByRole('alert').filter({ hasText: '重新选择' }).waitFor();
  assert.doesNotMatch(await page.locator('body').innerText(), /75℃|sample\.txt|事故原因/);
  assert.equal(await input.count(), 0);
});

test('恢复文件等待只显示获准的停止操作，并按原 Run 提交取消命令', async t => {
  const waiting = { ...answer, text, scope, state: 'WaitingForTask', stage: 'parse', sequence: '1', segments: [] };
  const view = { actions: 'FileQa.Cancel', turns: [waiting] };
  const page = await open(t, view);
  await page.route('**' + run, route => route.fulfill({ json: waiting }));
  await page.route('**' + run + '/commands', route => route.fulfill({
    status: 202, json: { commandId: crypto.randomUUID() },
  }));
  const stop = page.getByRole('button', { name: '停止任务' });
  assert.ok(await stop.isVisible());
  assert.equal(await page.getByRole('button', { name: '立即补充' }).count(), 0);
  const [command] = await Promise.all([page.waitForRequest('**' + run + '/commands'), stop.click()]);
  assert.equal(command.postDataJSON().action, 'cancel');
  assert.equal(command.headers()['x-nexus-csrf'], '1');
  view.actions = '';
  await page.reload();
  await page.getByText('正在解析资料，可关闭页面').waitFor();
  assert.equal(await stop.count(), 0);
});

test('文件任务通知按服务端许可显示，已读后仍回到原文件会话', async t => {
  const view = { actions: 'FileQa.Tasks,FileQa.Ack', turns: [{ ...snapshot, text, scope }], tasks: [
    { runId: answer.runId, conversationId, text, state: 'Completed', unread: true, retryable: false },
  ] };
  const page = await open(t, view);
  const tasks = '/api/ai/file-qa/tasks';
  await page.route('**' + tasks + '/' + answer.runId + '/ack', route => route.fulfill({ status: 204 }));
  const list = page.getByRole('button', { name: /我的任务/ });
  assert.ok(await list.isVisible());
  await list.click();
  const dialog = page.getByRole('dialog', { name: '我的任务' });
  await dialog.getByText('任务已完成').waitFor();
  const back = dialog.getByText('返回会话');
  assert.ok((await back.getAttribute('href')).startsWith('?fileConversation='));
  const [ack] = await Promise.all([page.waitForRequest('**' + tasks + '/' + answer.runId + '/ack'), back.click()]);
  assert.equal(ack.headers()['x-nexus-csrf'], '1');
});

test('重生成与重新分析单独授权，缺证提示后须确认原版本才能重新取数', async t => {
  const view = { actions: 'FileQa.Regenerate', turns: [{ ...snapshot, scope, text }] };
  const page = await open(t, view);
  const reuse = page.getByRole('button', { name: '重新生成' });
  const analyze = page.getByRole('button', { name: '重新分析' });
  assert.ok(await reuse.isVisible());
  assert.equal(await analyze.count(), 0);
  assert.equal(await page.getByLabel('输入问题').count(), 0);
  const requests = [];
  await page.route('**' + conversation + '/messages', route => {
    const { requestId, ...body } = route.request().postDataJSON();
    requests.push(body);
    return route.fulfill({ status: 409, json: { code: 'reanalyze', correlationId: requestId } });
  });
  await reuse.click();
  await page.getByRole('alert').filter({ hasText: '原依据缺失或已失效' }).waitFor();
  assert.deepEqual(requests, [{ intent: 'regenerate', parentMessageId: snapshot.outputMessageId }]);
  view.actions = 'FileQa.Reanalyze';
  await page.reload();
  await analyze.waitFor();
  assert.equal(await reuse.count(), 0);
  page.once('dialog', dialog => dialog.dismiss());
  await analyze.click();
  assert.equal(requests.length, 1);
  let prompt;
  page.once('dialog', dialog => { prompt = dialog.message(); return dialog.accept(); });
  await analyze.click();
  await page.getByRole('alert').waitFor();
  assert.match(prompt, /sample\.txt · V3/);
  assert.deepEqual(requests[1], { intent: 'reanalyze', parentMessageId: snapshot.outputMessageId });
});

test('派生时无法确认依赖授权则清除原文件与回答', async t => {
  const page = await open(t, { actions: 'FileQa.Regenerate', turns: [{ ...snapshot, scope, text }] });
  await page.route('**' + conversation + '/messages', route =>
    route.fulfill({ status: 503, json: { code: 'Unavailable', correlationId: crypto.randomUUID() } }));
  await page.getByRole('button', { name: '重新生成' }).click();
  await page.getByRole('alert').waitFor();
  assert.doesNotMatch(await page.locator('body').innerText(), /75℃|sample\.txt/);
});

test('小屏按获准范围阅读，关闭时清空，重开不接受带原件的响应', async t => {
  const view = { actions: 'FileQa.Evidence,FileQa.Preview', turns: [] };
  const page = await open(t, view);
  const citation = '**' + run + '/evidence/' + evidenceId;
  await page.route(citation, route => route.fulfill({ json: {
    source, evidenceId, locator: { kind: 'lines', first: 4, last: 4 },
  } }));
  let reply = { first: 4, lines: ['E001 上限为 75℃。'] };
  await page.route(citation + '/preview', route => route.fulfill({ json: reply }));
  view.turns = [{ ...snapshot, text, scope }];
  await page.reload();
  const button = page.getByRole('button', { name: 'sample.txt · V3 · 第 4 行' });
  await button.click();
  const panel = page.getByRole('dialog', { name: '原文预览' });
  await panel.getByText('E001 上限为 75℃。').waitFor();
  assert.ok((await panel.boundingBox()).width <= 375);
  await page.keyboard.press('Escape');
  await page.locator('mark').waitFor({ state: 'detached' });
  reply = { ...reply, content: '原件' };
  await button.click();
  await panel.getByRole('status').filter({ hasText: '正在读取' }).waitFor({ state: 'hidden' });
  assert.match(await panel.innerText(), /无法预览原文/);
  assert.equal(await panel.locator('mark').count(), 0);
});

test('同名手册比较按原版逐项定位，差异说明复用编号且不重复请求引用', async t => {
  const older = { fileId: source.fileId, versionId: crypto.randomUUID() };
  const id = crypto.randomUUID();
  const second = { ...fact, text: 'E001 的温度上限是 65℃。', evidenceIds: [id], citations: [{ evidenceId: id, number: 2 }] };
  const inference = { kind: 'inference', text: '数值不同。', evidenceIds: [evidenceId, id],
    citations: [...fact.citations, ...second.citations] };
  const view = { actions: 'FileQa.Evidence', launchFiles: [manual, { ...manual, ...older, version: 2 }], turns: [] };
  const page = await open(t, view);
  let calls = 0;
  await page.route('**' + run + '/evidence/*', route => {
    calls++;
    const first = route.request().url().endsWith(evidenceId);
    return route.fulfill({ json: { evidenceId: first ? evidenceId : id, source: first ? source : older,
      locator: { kind: 'lines', first: 2, last: 2 } } });
  });
  view.turns = [{ ...snapshot, sequence: '4', text, scope: { ...scope, files: [source, older] },
    segments: [fact, second, inference] }];
  await page.reload();
  const segments = page.locator('[data-segment]');
  await segments.nth(0).getByText('sample.txt · V3 · 第 2 行').waitFor();
  await segments.nth(1).getByText('sample.txt · V2 · 第 2 行').waitFor();
  assert.match(await segments.nth(2).innerText(), /\[1\].*\[2\]/);
});

test('小屏 PDF 只能按同一引用取单页，页级证据不虚构高亮，关闭即清理', async t => {
  const view = { actions: 'FileQa.Evidence,FileQa.Preview', turns: [] };
  const page = await open(t, view);
  const citation = '**' + run + '/evidence/' + evidenceId;
  await page.route(citation, route => route.fulfill({ json: {
    source, evidenceId, locator: { kind: 'page', page: 32, precision: 'page' },
  } }));
  let calls = 0;
  await page.route(citation + '/preview', route => ++calls === 1 ? route.fulfill({
    contentType: 'image/png',
    body: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/a6kAAAAASUVORK5CYII=', 'base64'),
  }) : route.fulfill({ contentType: 'application/pdf', body: '%PDF-' }));
  view.turns = [{ ...snapshot, text, scope }];
  await page.reload();
  const button = page.getByRole('button', { name: /V3 · 第 32 页/ });
  await button.click({ timeout: 5000 });
  const panel = page.getByRole('dialog', { name: '原文预览' });
  await panel.locator('img').waitFor();
  assert.equal(await panel.getByRole('region').count(), 0);
  assert.match(await panel.innerText(), /仅定位到页/);
  assert.ok((await panel.boundingBox()).width <= 375);
  await page.keyboard.press('Escape');
  await page.locator('dialog img').waitFor({ state: 'detached' });
  await button.click();
  await panel.getByText('无法预览原文').waitFor();
  assert.equal(await panel.locator('img').count(), 0);
  assert.equal(calls, 2);
});

test('引用下载只按下载操作展示，撤权拒绝后不再保留下载能力', async t => {
  const view = { actions: 'FileQa.Evidence,FileQa.Preview', turns: [] };
  const page = await open(t, view);
  const citation = '**' + run + '/evidence/' + evidenceId;
  await page.route(citation, route => route.fulfill({ json: {
    source, evidenceId, locator: { kind: 'lines', first: 4, last: 4 },
  } }));
  view.turns = [{ ...snapshot, text, scope }];
  await page.reload();
  const label = page.getByText('sample.txt · V3 · 第 4 行').first();
  await label.waitFor();
  const button = page.getByRole('button', { name: '下载原件' });
  assert.equal(await button.count(), 0);
  view.actions = 'FileQa.Evidence,FileQa.Download';
  await page.reload();
  await label.waitFor();
  assert.equal(await button.count(), 1);
  let allowed = true;
  await page.route(citation + '/download', route => allowed ? route.fulfill({
    contentType: 'application/octet-stream', headers: { 'content-disposition': "attachment; filename*=UTF-8''sample.txt" },
    body: 'manual 3',
  }) : route.fulfill({ status: 403, json: { code: 'Operation', correlationId: crypto.randomUUID() } }));
  const [download] = await Promise.all([page.waitForEvent('download'), button.click()]);
  assert.equal(download.suggestedFilename(), 'sample.txt');
  allowed = false;
  await button.click();
  await page.getByText('无法下载原件').waitFor();
  assert.equal(await button.count(), 0);
  assert.ok(await label.isVisible());
});

test('只为有另询许可的文件提交单个文件 ID，不沿用旧版或知识库', async t => {
  const page = await open(t, { actions: 'FileQa.Latest' });
  const button = page.getByRole('button', { name: '另询最新版本' });
  assert.ok(await button.isVisible());
  const next = crypto.randomUUID();
  await page.route('**' + conversation + '/latest', route => route.fulfill({ json: { conversationId: next } }));
  await page.route('**/api/ai/file-qa/conversations/' + next, route => route.fulfill({ json: {
    conversationId: next, assistantId: 'manual', temporary: false, mode: 'selectedOnly', turns: [],
    launchFiles: [{ ...manual, versionId: crypto.randomUUID(), version: 4 }],
  } }));
  const [latest] = await Promise.all([page.waitForRequest('**' + conversation + '/latest'), button.click()]);
  const { requestId, ...body } = latest.postDataJSON();
  assert.ok(requestId);
  assert.deepEqual(body, { fileId: source.fileId });
  await page.getByText('sample.txt · V4').waitFor();
  assert.equal(await button.count(), 0);
  await page.goBack();
  await page.getByText('sample.txt · V3').waitFor();
});

test('文件换版停止轮询并提示重查，不展示过期回答', async t => {
  const page = await open(t, { actions: 'FileQa.Latest,FileQa.Ask', turns: [
    { ...answer, text, scope, state: 'WaitingForTask', stage: 'parse', sequence: '1', segments: [] },
  ] });
  await page.route('**' + run, route => route.fulfill({ status: 409, json: { code: 'Recheck', correlationId: 'test' } }));
  await page.getByText(/请重新查询/).waitFor({ timeout: 6000 });
  assert.doesNotMatch(await page.locator('body').innerText(), /75℃|正在解析资料/);
});

test('搜索仅显示当前允许的文件分支，重开后丢弃缓存，换分支先核验', async t => {
  const original = { ...snapshot, text, scope };
  const derived = { ...original, runId: crypto.randomUUID(), outputMessageId: crypto.randomUUID() };
  const page = await open(t, { actions: 'FileQa.Search', turns: [original, derived] });
  const history = page.getByRole('button', { name: '历史会话' });
  assert.equal(await history.count(), 1);
  const dialog = page.getByRole('dialog', { name: '历史会话' });
  let rows = [{ conversationId, branch: derived.runId, title: text, snippet: fact.text, updatedAt: Date.now(),
    pinned: false, archived: false }];
  await page.route('**/api/ai/file-qa/conversations?*', route => {
    assert.equal(new URL(route.request().url()).searchParams.size, 1);
    return route.fulfill({ json: rows });
  });
  await history.click();
  const link = dialog.getByRole('link');
  assert.equal(await link.getAttribute('href'), '?fileConversation=' + conversationId + '&branch=' + derived.runId);
  assert.equal(await dialog.getByText('重命名').count(), 0);
  rows = [];
  await dialog.getByLabel('搜索会话').fill('其他');
  await dialog.getByText('没有找到相关会话').waitFor();
  assert.doesNotMatch(await dialog.innerText(), /75℃/);
  await dialog.getByText('关闭').click();
  await page.route('**' + conversation, route => route.fulfill({ status: 404, json: { code: 'NotFound' } }));
  await page.getByLabel('会话分支').selectOption(original.runId);
  await page.getByRole('alert').waitFor();
  assert.doesNotMatch(await page.locator('body').innerText(), /sample\.txt|75℃|E001/);
});

test('文件回放要求重新同步时先清除旧帧，快照拒绝后清空资料', async t => {
  const page = await open(t, { actions: 'FileQa.Ask' });
  await page.route('**' + conversation + '/messages', route => route.fulfill({ status: 202, json: answer }));
  await page.route('**' + run + '/events', route => route.fulfill({
    contentType: 'text/event-stream',
    body: 'id: 1\nevent: answer\ndata: ' + JSON.stringify({ state: 'Running', segment: fact }) +
      '\n\nevent: resync\ndata: {}\n\n',
  }));
  let release;
  const gate = new Promise(resolve => { release = resolve; });
  await page.route('**' + run, async route => {
    await gate;
    await route.fulfill({ status: 403, json: { code: 'Operation' } });
  });
  const input = page.getByLabel('输入问题');
  await input.fill(text);
  await Promise.all([page.waitForRequest('**' + run), input.press('Enter')]);
  try {
    assert.doesNotMatch(await page.locator('body').innerText(), /75℃/);
  } finally {
    release();
  }
  await page.getByRole('alert').waitFor();
  assert.doesNotMatch(await page.locator('body').innerText(), /sample\.txt|75℃|E001/);
});

test('从浏览器页面缓存返回时不能复用离开前的回答和搜索结果', async t => {
  const page = await open(t, { actions: 'FileQa.Search', turns: [{ ...snapshot, text, scope }] });
  await page.route('**/api/ai/file-qa/conversations?*', route => route.fulfill({
    json: [{ conversationId, title: text, snippet: fact.text, updatedAt: Date.now(), pinned: false, archived: false }],
  }));
  await page.getByRole('button', { name: '历史会话' }).click();
  await page.getByRole('link', { name: text }).waitFor();
  await page.route('**' + conversation, route => route.fulfill({ status: 404, json: { code: 'NotFound' } }));
  await page.evaluate(() => window.dispatchEvent(new PageTransitionEvent('pagehide', { persisted: true })));
  assert.doesNotMatch(await page.locator('body').innerText(), /sample\.txt|75℃|E001/);
  await page.evaluate(() => window.dispatchEvent(new PageTransitionEvent('pageshow', { persisted: true })));
  await page.getByRole('alert').waitFor();
  assert.doesNotMatch(await page.locator('body').innerText(), /sample\.txt|75℃|E001/);
});

test('仅授权立即补充时可更正等待中的问题，断线重试提交同一命令并刷新原 Run', async t => {
  const waiting = { ...answer, state: 'WaitingForTask', stage: 'parse', sequence: '1', segments: [] };
  const turn = { ...waiting, text, scope };
  const page = await open(t, { actions: 'FileQa.Steer', turns: [turn] });
  await page.route('**' + run, route => route.fulfill({ json: waiting }));
  assert.equal(await page.getByRole('button', { name: /停止任务|完成后发送/ }).count(), 0);
  const steer = page.getByRole('button', { name: '立即补充' });
  assert.ok(await steer.isVisible());
  const input = page.getByLabel('输入问题');
  await input.fill('更正为 E002');
  const attempts = [];
  const commandId = crypto.randomUUID();
  await page.route('**' + run + '/commands', route => {
    attempts.push(route.request().postDataJSON());
    turn.text = '温度上限是多少？\n更正为 E002';
    return attempts.length === 1 ? route.abort() : route.fulfill({ status: 202, json: { commandId } });
  });
  await steer.click();
  await page.getByRole('alert').waitFor();
  await steer.click();
  await page.getByText('补充已受理').waitFor();
  await page.getByRole('article').getByText(/更正为 E002/).waitFor();
  assert.equal(await input.inputValue(), '');
  const { requestId } = attempts[0];
  assert.ok(requestId);
  assert.deepEqual(attempts, Array(2).fill({ requestId, text: '更正为 E002', action: 'steer' }));
});

test('双等待任务回到较早分支后只轮询、补充和停止该分支', async t => {
  const first = { ...answer, text, scope, state: 'WaitingForTask', stage: 'parse', sequence: '1', segments: [] };
  const second = { ...first, runId: crypto.randomUUID(), inputMessageId: crypto.randomUUID(), text: 'E002 上限' };
  const view = { actions: 'FileQa.Tasks,FileQa.Cancel,FileQa.Steer', turns: [first, second],
    tasks: [first, second].map(turn => ({ ...turn, conversationId, unread: false, retryable: false })) };
  const page = await open(t, view);
  // 首次打开默认观察较晚的分支。按实际 Run 返回快照，不让首次轮询误触发跨分支拒绝。
  for (const turn of [first, second]) {
    await page.route('**/api/ai/file-qa/runs/' + turn.runId, route => route.fulfill({ json: turn }));
  }
  await page.route('**/api/ai/file-qa/runs/*/commands', route =>
    route.fulfill({ status: 202, json: { commandId: crypto.randomUUID() } }));
  await page.getByRole('button', { name: /我的任务/ }).click();
  await page.getByRole('dialog').getByText('返回会话').first().click();
  await page.locator('.question', { hasText: text }).waitFor();
  const poll = await page.waitForRequest('**/api/ai/file-qa/runs/*');
  assert.equal(new URL(poll.url()).pathname, run);
  await page.getByLabel('输入问题').fill('仅列出条款');
  for (const name of ['立即补充', '停止任务']) {
    const [command] = await Promise.all([page.waitForRequest('**/api/ai/file-qa/runs/*/commands'),
      page.getByRole('button', { name }).click()]);
    assert.equal(new URL(command.url()).pathname, run + '/commands');
  }
});

test('另询最新在事件首帧前换版时提示重查', async t => {
  const page = await open(t, { actions: 'FileQa.Latest,FileQa.Ask' });
  await page.route('**' + conversation + '/messages', route => route.fulfill({ status: 202, json: answer }));
  await page.route('**' + run + '/events', route =>
    route.fulfill({ status: 409, json: { code: 'Recheck', correlationId: 'test' } }));
  await page.getByLabel('输入问题').fill(text);
  await page.getByLabel('发送').click();
  assert.match(await page.getByRole('alert').innerText(), /请重新查询/);
  assert.doesNotMatch(await page.locator('body').innerText(), /重新选择|75℃/);
});

test('触屏文件会话回车只换行，点击发送才提交一次原版提问', async t => {
  const page = await open(t, { actions: 'FileQa.Ask' }, { hasTouch: true });
  const writes = [];
  await page.route('**' + conversation + '/messages', route => {
    writes.push(route.request().postDataJSON());
    return route.fulfill({ status: 409 });
  });
  const input = page.getByLabel('输入问题');
  await input.fill(text);
  await input.press('Enter');
  assert.equal(await input.inputValue(), text + '\n');
  assert.equal(writes.length, 0);
  await page.getByRole('button', { name: '发送', exact: true }).click();
  await page.getByRole('alert').waitFor();
  assert.equal(writes.length, 1);
  assert.equal(writes[0].text, text);
  assert.deepEqual(writes[0].scope, scope);
});
