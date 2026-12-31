import { randomUUID } from 'node:crypto';
import assert from 'node:assert/strict';
import test from 'node:test';
import * as api from '@nexus/ai-api';
import { createAssistantReleases, openReadTasks, syntheticLaunches } from '@nexus/assistant-core';
import { openFileProcessing, structuredParser, textParser, findAlarmLimit, findPageLimit, pagePreview } from '@nexus/knowledge-core';

const database = process.env.ASSISTANT_TEST_DB;
const version = { fileId: 'manual', versionId: 'v3' };
const title = '合成手册';
const files = [version];
const integration = (name, run) => test(name, { skip: !database && '需要隔离 PostgreSQL' }, async t => {
  const share = randomUUID();
  const owner = randomUUID();
  const state = {
    available: false, reads: [], model: [], revoked: new Set(),
    content: { ...version, title, type: 'text/plain', bytes: Buffer.from('手册\nE002 上限为 85℃。\nE001 上限为 75℃。') },
  };
  async function start() {
    const store = openReadTasks(database, state.assistants);
    const processing = openFileProcessing(database, state.parser ?? textParser);
    t.after(async () => { await store.close(); await processing.close(); });
    await store.migrate();
    await processing.migrate();
    const launches = syntheticLaunches((sub, file) => !state.revoked.has(sub) && !state.launchDenied
      && file.fileId === 'manual' && file.versionId === 'v3' ? title : undefined);
    const { readTasks, worker, reconcile } = api.createFileReads({
      models: state.models, store, processing, share, launches, find: state.find ?? findAlarmLimit, preview: state.preview,
      async check(task) {
        await state.beforeDecision?.(task);
        return { subject: task.userId, permissions: ['Assistant.Access'], allowed: !state.revoked.has(task.userId), remaining: 1 };
      },
      async read(task, file) {
        state.reads.push({ subject: task.userId, file });
        if (state.down) throw Error('内部错误');
        if (state.available) return state.content;
      },
      async send(request, _abort, call) {
        state.model.push(request.parts);
        if (state.send) return state.send(_abort);
        const result = JSON.parse(request.parts.find(part => part.kind === 'result').content);
        const evidence = JSON.parse(result.text);
        call.report({ inputTokens: 300, outputTokens: 32 });
        return JSON.stringify([{ kind: 'fact', text: evidence.excerpt, evidenceIds: [evidence.evidenceId] }]);
      },
    });
    const app = await api.createAssistantApp({
      feedback: state.feedback, models: state.models, assistants: state.assistants, launches, readTasks, session: async sub => ({ sub, permissions: ['Assistant.Access'] }),
    });
    await app.listen(0, '127.0.0.1');
    const url = await app.getUrl();
    t.after(() => app.close());
    async function request(path, body, sub = owner, status = body ? 202 : 200) {
      const response = await fetch(url + '/api/ai/' + path, {
        method: body ? 'POST' : 'GET', body: JSON.stringify(body),
        headers: { authorization: 'Bearer ' + sub, ...body && { 'content-type': 'application/json' } },
      });
      const text = await response.text();
      assert.equal(response.status, status, path + ' ' + text);
      return path.endsWith('/events') && status === 200 ? text : text && JSON.parse(text);
    }
    async function ask(sub = owner, text = 'E001 上限？') {
      const launchId = launches.issue({ sub, source: 'File', target: 'Assistant', files });
      const { conversationId } = await request('conversations',
        { assistantId: state.selection ? 'writer' : 'general', requestId: randomUUID(), launchId }, sub, 201);
      const { runId } = await request('conversations/' + conversationId + '/messages',
        { requestId: 'q', text, model: state.selection, intent: 'ask', scope: { mode: 'selectedOnly', files } }, sub);
      return { runId, conversationId, path: 'runs/' + runId };
    }
    return { ask, request, store, worker, reconcile, wake: id => store.reconcile(worker, id) };
  }
  await run({ owner, state, start, ...await start() });
});

integration('只在 Worker 就绪后续答，重启 API 和 Worker 仍能核验固定版本源行', async ({
  ask, state, wake, request, start,
}) => {
  const { runId, path, conversationId } = await ask();
  await wake(runId);
  await wake(runId);
  assert.equal((await request(path)).stage, 'parse');
  assert.match(await request(path + '/events'), /WaitingForTask/);
  assert.deepEqual(state.model, []);
  state.available = true;
  const restarted = await start();
  await restarted.wake(runId);
  const turn = await restarted.request(path);
  assert.equal(turn.state, 'Completed');
  assert.equal(turn.segments[0].text, 'E001 上限为 75℃。');
  assert.equal(state.model.length, 1);
  assert.doesNotMatch(JSON.stringify(state.model), /85℃/);
  assert.deepEqual(state.reads.map(r => r.file), [version, version, version]);
  const evidenceId = turn.segments[0].citations[0].evidenceId;
  const another = await start();
  const ref = await another.request(path + '/evidence/' + evidenceId);
  assert.deepEqual(ref.source, version);
  assert.equal(ref.locator.line, 3);
  assert.equal(ref.excerpt, 'E001 上限为 75℃。');
  assert.deepEqual((await another.request('conversations/' + conversationId)).launchFiles, [{ ...version, title }]);
});

integration('共享同一版本，独立取消，重启后重复通知只完成一次，缓存不跨授权', async ({
  owner, state, ask, start, request, reconcile,
}) => {
  const second = randomUUID();
  const a = await ask();
  const b = await ask(second);
  await reconcile();
  assert.equal((await request(a.path)).state, 'WaitingForTask');
  assert.equal((await request(b.path, undefined, second)).state, 'WaitingForTask');
  await request(a.path + '/commands', { action: 'cancel', requestId: 'cancel' });
  state.available = true;
  state.reads = [];
  const restarted = await start();
  await Promise.all([restarted.reconcile(), restarted.reconcile()]);
  await restarted.reconcile();
  assert.deepEqual(state.reads, [{ subject: second, file: version }]);
  assert.equal(state.model.length, 1);
  assert.equal((await request(a.path)).state, 'Cancelled');
  assert.equal((await request('tasks', undefined, owner))[0].unread, false);
  const tasks = await request('tasks', undefined, second);
  assert.equal(tasks.length, 1);
  assert.equal(tasks[0].unread, true);
  assert.equal(tasks[0].result, 'E001 上限为 75℃。');
  await request('tasks/' + b.runId + '/ack', {}, second, 204);
  await restarted.reconcile();
  assert.equal((await request('tasks', undefined, second))[0].unread, false);
  const c = await ask();
  await restarted.reconcile();
  assert.equal((await request(c.path)).state, 'Completed');
  assert.equal(state.reads.length, 1);
});

integration('等待时撤权，即使其他用户完成也不得复用、送出或回放', async ({
  state, owner, ask, request, reconcile, store,
}) => {
  const a = await ask();
  const b = randomUUID();
  const other = await ask(b);
  await reconcile();
  state.revoked.add(owner);
  state.available = true;
  state.reads = [];
  await reconcile();
  assert.equal((await store.list(owner))[0].reason, 'revoked');
  assert.deepEqual(state.reads, [{ subject: b, file: version }]);
  assert.equal(state.model.length, 1);
  assert.deepEqual(await request('tasks'), []);
  for (const path of [a.path, a.path + '/events', 'conversations/' + a.conversationId]) {
    assert.deepEqual(await request(path, undefined, owner, 403), { statusCode: 403 });
  }
  const evidence = (await request(other.path, undefined, b)).segments[0].evidenceIds[0];
  state.revoked.add(b);
  await request(other.path + '/evidence/' + evidence, undefined, b, 403);
  assert.deepEqual(await request('tasks', undefined, b), []);
});

for (const reason of ['noMatch', 'version', 'processing', 'unavailable']) {
  integration('已登记读取按原因返回 ' + reason, async ({ state, ask, request, reconcile }) => {
    state.available = true;
    if (reason === 'processing') state.content.bytes = Buffer.from([255]);
    if (reason === 'version') state.content.versionId = 'v2';
    if (reason === 'unavailable') state.down = true;
    const { path } = await ask(undefined, reason === 'noMatch' ? 'E007 上限？' : 'E001 上限？');
    await reconcile();
    const result = await request(path);
    assert.equal(result.state, 'Failed');
    assert.equal(result.reason, reason);
    assert.equal(result.retryable, reason === 'unavailable');
    assert.deepEqual(result.segments, []);
    assert.deepEqual(state.model, []);
  });
}

integration('受管理的文件续答保留原助手指令和证据要求', async ({ state, start }) => {
  state.assistants = createAssistantReleases();
  const managed = await start();
  const { runId, path } = await managed.ask();
  state.available = true;
  await managed.wake(runId);
  assert.equal((await managed.request(path)).state, 'Completed');
  const system = state.model[0].find(part => part.kind === 'system').content;
  assert.match(system, /请回答通用问题/);
  assert.match(system, /带证据/);
});

for (const text of ['EOO1 上限为 75℃。', 'E001 上限为 7.5℃。', 'E001 上限为 75℉。']) {
  integration('OCR 偏差只出现在可复核的同版摘录，区域失准降级到整页 ' + text, async ({
    owner, state, start,
  }) => {
    const preview = 'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M/wHwAF/gL+Xv1xiQAAAABJRU5ErkJggg==';
    state.available = true;
    state.parser = {
      revision: 'ocr-error',
      parse: () => ({ ...version, title, parser: 'ocr-error', parseId: 'scan3', kind: 'page',
        pages: [{ preview, blocks: [{ method: 'ocr', text, rect: [-1, 1, 0, 0] }] }] }),
    };
    state.find = findPageLimit;
    state.preview = pagePreview;
    const { ask, wake, request } = await start();
    const { runId, path } = await ask();
    await wake(runId);
    const turn = await request(path);
    assert.equal(turn.segments[0].kind, 'gap');
    assert.match(turn.segments[0].text, /需复核/);
    assert.ok(!JSON.stringify([turn, state.model, await request(path + '/events')]).includes(text));
    const route = path + '/evidence/' + turn.segments[0].citations[0].evidenceId;
    const restarted = await start();
    const evidence = await restarted.request(route);
    assert.equal(evidence.excerpt, text);
    assert.deepEqual(evidence.source, version);
    assert.equal(evidence.locator.precision, 'page');
    assert.equal(evidence.locator.rect, undefined);
    assert.match(evidence.locator.label, /仅整页/);
    assert.equal(evidence.preview, preview);
    state.revoked.add(owner);
    await restarted.request(route, undefined, owner, 403);
  });
}

for (const [type, reason] of [
  ['application/msword', 'unsupported'],
  ['application/vnd.openxmlformats-officedocument.wordprocessingml.document', 'processing'],
]) {
  integration('损坏与不支持的 Word 分别返回稳定状态 ' + reason, async ({ state, start }) => {
    state.available = true;
    state.content.type = type;
    state.content.bytes = Buffer.from('损坏文件');
    state.parser = structuredParser;
    for (let attempt = 0; attempt < 2; attempt++) {
      const { ask, wake, request } = await start();
      const { path, runId } = await ask();
      await wake(runId);
      const result = await request(path);
      assert.equal(result.state, 'Failed');
      assert.equal(result.reason, reason);
      assert.equal(result.retryable, false);
      assert.deepEqual(result.segments, []);
    }
    assert.equal(state.reads.length, 1);
    assert.deepEqual(state.model, []);
  });
}

integration('File 原答案重生成不唤醒 Worker，重启后引用仍可核验，重新分析重新等待读取', async ({
  ask, state, wake, request, start, owner,
}) => {
  state.available = true;
  const { runId, path, conversationId } = await ask();
  await wake(runId);
  const original = await request(path);
  const messages = 'conversations/' + conversationId + '/messages';
  const derive = intent => ({ requestId: randomUUID(), intent, parentMessageId: original.outputMessageId });
  const body = derive('regenerate');
  const ref = await request(messages, body);
  assert.equal(ref.inputMessageId, original.inputMessageId);
  const copy = 'runs/' + ref.runId;
  assert.match(await request(copy + '/events'), /75℃/);
  assert.equal(state.reads.length, 1);
  assert.equal(state.model.length, 1);
  const next = await start();
  assert.deepEqual(await next.request(messages, body), ref);
  const result = await next.request(copy);
  const id = result.segments[0].evidenceIds[0];
  assert.notEqual(id, original.segments[0].evidenceIds[0]);
  assert.deepEqual((await next.request(copy + '/evidence/' + id)).source, version);
  const fresh = await next.request(messages, derive('reanalyze'));
  assert.equal((await next.request('runs/' + fresh.runId)).state, 'WaitingForTask');
  await next.wake(fresh.runId);
  assert.equal((await next.request('runs/' + fresh.runId)).state, 'Completed');
  assert.equal(state.model.length, 2);
  state.revoked.add(owner);
  await next.request(messages, derive('regenerate'), owner, 403);
  await next.request(copy + '/evidence/' + id, undefined, owner, 403);
});

integration('预热后换用户，任务授权等待期间丢失版本许可，缓存不能进入模型', async ({
  ask, state, wake, start,
}) => {
  state.available = true;
  await wake((await ask()).runId);
  assert.equal(state.model.length, 1);
  const narrow = randomUUID();
  state.find = (...args) => {
    // 合成资料已定位，下一项操作是发送给模型。任务准入仍然有效，单独撤销指定版本。
    state.beforeDecision = async task => { if (task.userId === narrow) state.launchDenied = true; };
    return findAlarmLimit(...args);
  };
  const next = await start();
  const { runId, path } = await next.ask(narrow);
  await next.wake(runId);
  assert.equal(state.launchDenied, true);
  assert.equal(state.reads.length, 1);
  assert.equal(state.model.length, 1);
  await next.request(path, undefined, narrow, 403);
  assert.deepEqual(await next.request('tasks', undefined, narrow), []);
});

integration('持久续答绑定指定模型和原发布修订，通过共享账本计量，等待期间停用则禁止发送', async ({ state, start }) => {
  const models = state.models = api.createManagedModels();
  const admin = { sub: 'operator', permissions: ['AiAdmin.Access', 'AiAdmin.Models.Manage'] };
  const { ask, request, wake } = await start();
  state.selection = { model: 'sample-pro' };
  const first = await ask();
  const { config } = models.directory(admin);
  await models.change(admin, { revision: 0, action: 'save', config });
  await models.change(admin, { revision: 1, action: 'test' });
  await models.change(admin, { revision: 2, action: 'publish' });
  state.available = true;
  await wake(first.runId);
  assert.equal((await request(first.path)).state, 'Completed');
  const [attempt] = models.ledger.records(first.runId);
  assert.equal(attempt?.model, 'sample-pro');
  assert.equal(attempt.revision, 'models-1');
  const second = await ask();
  await models.change(admin, { revision: 3, action: 'disable', deployment: 'sample-pro' });
  await wake(second.runId);
  assert.equal((await request(second.path)).state, 'Failed');
  assert.equal(state.model.length, 1);
});

integration('模型返回超长续答时拒绝交付', async ({ state, ask, request, wake }) => {
  state.send = () => '字'.repeat(8193);
  state.available = true;
  const { runId, path } = await ask();
  await wake(runId);
  assert.equal((await request(path)).state, 'Failed');
});

integration('其他实例取消后旧 Worker 不得再发出续答请求', async ({ state, ask, wake, start }) => {
  const other = await start();
  const { runId, path } = await ask();
  state.available = true;
  state.beforeDecision = async task => {
    if (!task.results?.length || !('verifyAssistant' in task)) return;
    state.beforeDecision = undefined;
    await other.request(path + '/commands', { requestId: 'cancel', action: 'cancel' });
  };
  await wake(runId);
  assert.equal((await other.request(path)).state, 'Cancelled');
  assert.deepEqual(state.model, []);
});

integration('跨实例取消中断在途模型信号', async ({ state, ask, wake, start }) => {
  const other = await start();
  const { runId, path } = await ask();
  state.available = true;
  const entered = Promise.withResolvers();
  const release = Promise.withResolvers();
  state.send = signal => {
    entered.resolve(signal);
    return release.promise;
  };
  const running = wake(runId);
  const signal = await entered.promise;
  try {
    await other.request(path + '/commands', { requestId: 'cancel', action: 'cancel' });
    if (!signal.aborted) await Promise.race([
      new Promise(resolve => signal.addEventListener('abort', resolve, { once: true })),
      new Promise(resolve => setTimeout(resolve, 1500)),
    ]);
    assert.equal(signal.aborted, true);
  } finally { release.resolve('[]'); await running; }
  assert.equal((await other.request(path)).state, 'Cancelled');
});

integration('重启后按父消息追溯文件编号，不读取另一分支', async ({ ask, wake, request, state, start }) => {
  state.available = true;
  const first = await ask();
  await wake(first.runId);
  const parentMessageId = (await request(first.path)).outputMessageId;
  const messages = 'conversations/' + first.conversationId + '/messages';
  const submit = text => request(messages, {
    requestId: randomUUID(), text, parentMessageId, intent: 'ask', scope: { mode: 'selectedOnly', files },
  });
  await wake((await submit('E002 上限？')).runId);
  const { runId } = await submit('它的阈值呢？');
  const restarted = await start();
  await restarted.wake(runId);
  const turn = await restarted.request('runs/' + runId);
  assert.equal(turn.segments[0]?.text, 'E001 上限为 75℃。');
  assert.doesNotMatch(JSON.stringify(state.model.at(-1)), /E002/);
});

integration('重启后反馈仍含独立 Worker 的模型尝试，不保存模型正文', async ({ state, ask, wake, start, owner }) => {
  const { createFeedbackStore } = await import('@nexus/evaluation-core');
  state.available = true;
  const { runId, path } = await ask();
  await wake(runId);
  state.feedback = createFeedbackStore();
  const { request } = await start();
  const { feedbackId } = await request(path + '/feedback', { requestId: 'feedback', category: 'other' }, owner, 201);
  const trace = state.feedback.diagnose({ sub: 'admin', permissions: ['AiAdmin.Access', 'AiAdmin.Feedback.Read'] }, feedbackId);
  assert.equal(trace.models[0]?.deployment, 'sample-fast');
  assert.doesNotMatch(JSON.stringify(trace.models), /75℃|E001/);
});

if (process.env.NEXUS_PAGE_READER) {
  integration('隔离 PDF 中仅使用文字层核对 E001，附未分析的页码，引用不交付混合原页', async ({ state, start, owner }) => {
    const { pageParser } = await import('./page-demo.mjs');
    const { execFileSync } = await import('node:child_process');
    const root = process.env.NEXUS_PAGE_READER;
    state.available = true;
    state.parser = pageParser;
    state.find = findPageLimit;
    state.preview = pagePreview;
    state.content.type = 'application/pdf';
    state.content.bytes = execFileSync(root + '/.venv/bin/python', ['-I', root + '/sample.py', 'partial']);
    const { ask, wake, request } = await start();
    const { runId, path } = await ask();
    await wake(runId);
    const turn = await request(path);
    assert.equal(turn.state, 'Completed');
    assert.equal(turn.segments[0].text, 'E001 上限为 75℃。');
    assert.equal(turn.segments[1]?.kind, 'gap');
    assert.match(turn.segments[1].text, /第 33 页.*扫描.*未分析/);
    assert.doesNotMatch(JSON.stringify([state.model, turn, await request(path + '/events')]), /85℃|95 C|iVBOR/);
    const route = path + '/evidence/' + turn.segments[0].citations[0].evidenceId;
    const origin = await (await start()).request(route);
    assert.deepEqual(origin.source, version);
    assert.equal(origin.locator.page, 32);
    assert.equal(origin.locator.precision, 'region');
    assert.equal(origin.preview, undefined);
    state.revoked.add(owner);
    for (const target of [path, path + '/events', route]) {
      const denied = await request(target, undefined, owner, 403);
      assert.deepEqual(denied, { statusCode: 403 });
    }
    assert.deepEqual(await request('conversations?q=' + encodeURIComponent('扫描')), []);
  });

  integration('图纸问题即使提到上限也不能用文字代答或声称手册没有记载', async ({ state, start, owner }) => {
    const { pageParser } = await import('./page-demo.mjs');
    const { execFileSync } = await import('node:child_process');
    const root = process.env.NEXUS_PAGE_READER;
    state.available = true;
    state.parser = pageParser;
    state.find = findPageLimit;
    state.content.type = 'application/pdf';
    state.content.bytes = execFileSync(root + '/.venv/bin/python', ['-I', root + '/sample.py', 'drawing']);
    const { ask, wake, request } = await start();
    for (const question of ['图纸上 E001 上限开关接线方式？', '接线方式是什么？']) {
      const { runId, path } = await ask(owner, question);
      await wake(runId);
      const turn = await request(path);
      assert.deepEqual(state.model, []);
      assert.equal(turn.segments.length, 1);
      assert.equal(turn.segments[0].kind, 'gap');
      assert.match(turn.segments[0].text, /第 32 页.*图纸未分析.*无法判断/);
      assert.doesNotMatch(JSON.stringify([turn, await request(path + '/events')]), /没有记载|没有匹配|75℃/);
    }
  });
}
