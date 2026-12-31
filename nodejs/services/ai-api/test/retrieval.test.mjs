import test, { before, after } from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { createModelSession } from '@nexus/model-core';
import { createKnowledgeDirectory, parseText, migrateRetrieval, createRetrievalIndex } from '@nexus/knowledge-core';

const indexSpace = 'r2-v1:5:cosine';
const attempts = [];
function config(purpose, send) {
  return {
    revision: 'r2', purpose, selection: 'auto', notify() {}, authorized: () => true,
    routes: [{ purpose, selection: 'auto', deployments: [purpose] }],
    deployments: [{
      id: purpose, model: 'r2-v1', provider: 'local', zone: 'dedicated', capabilities: [purpose],
      levels: ['Restricted'], maxInputBytes: 32000, indexSpace,
    }],
    async send(request) {
      attempts.push(request);
      return send(request.parts.map(p => p.content));
    },
  };
}

const model = (purpose, send) => createModelSession(config(purpose, send));

// 固定语义特征，未授权条目在冷却故障查询中具有最高余弦相似度。
function embed([text]) {
  const features = [/冷却|水路/.test(text), /轴承|润滑/.test(text), /减速|齿轮/.test(text),
    /扇叶|风扇/.test(text), /检修/.test(text)].map(Number);
  return features.some(Boolean) ? features : [0, 0, 0, 0, 1];
}
const embedding = model('embedding', embed);
const corpus = [
  ['a', 'v2', 'BS-9', 'E301 冷却管堵塞，停机检修。\n作业前断电。\nE302 轴承缺油。', ['E301', 'E301', 'E302']],
  ['b', 'v2', 'BS-90', 'E301 冷却液过热，检查水路。', ['E301']],
  ['c', 'v2', 'BS-9', 'E3010 水路异常。', ['E3010']],
  ['d', 'v2', '维护', '减速机检修。', ['减速机']],
  ['e', 'v2', '维护', '扇叶变形。', ['扇叶']],
  ['a', 'v1', 'BS-9', 'E301 旧版冷却管堵塞。', ['E301']],
  ...Array.from({ length: 30 }, (_, i) =>
    ['denied-' + i, 'v2', 'BS-9', 'E301 机密冷却管堵塞。', ['E301']]),
];
const blocked = new Set();
const files = corpus.filter(([, v]) => v === 'v2').map(([fileId]) => ({
  fileId, current: 'v2', versions: ['v1', 'v2'], origin: 'file', tags: [], directories: [], type: 'txt',
}));
const bases = ['line', 'backup'].map(id => ({
  id, name: id, include: files.map(f => f.fileId), exclude: [], rules: [], policy: 'current',
}));
const knowledge = createKnowledgeDirectory(() => ({ files, bases }), {
  allowsBase: (sub, assistant) => sub === 'lin' && assistant === 'general',
  allowsVersion: (_sub, _assistant, file) => !file.startsWith('denied') && !blocked.has(file),
});
const versions = () => knowledge.resolve('lin', 'general', ['line', 'backup']);
let db, index, close;
before(async () => {
  if (process.env.NEXUS_R2_TEST_URL) {
    const { default: postgres } = await import('postgres');
    const sql = postgres(process.env.NEXUS_R2_TEST_URL, {
      max: 3, connection: { statement_timeout: 5000 }, onnotice() {},
    });
    db = { query: async (text, params = []) => ({ rows: await sql.unsafe(text, params) }) };
    close = () => sql.end();
  } else {
    const { PGlite } = await import('@electric-sql/pglite');
    const { vector } = await import('@electric-sql/pglite-pgvector');
    db = new PGlite({ extensions: { vector } });
    close = () => db.close();
  }
  await db.query('CREATE EXTENSION IF NOT EXISTS vector');
  await migrateRetrieval(db);
  index = createRetrievalIndex(db, { tenantId: randomUUID(), generation: 'one', indexSpace, dimensions: 5 });
  for (const [fileId, versionId, title, text, sections] of corpus) {
    await index.add(parseText({ fileId, versionId, title }, text), sections, embedding);
  }
  attempts.length = 0;
});
after(async () => close?.());

const samples = [
  ['BS-9 E301 冷却管堵塞', 'a:1'],
  ['BS-90 E301 水路', 'b:1'],
  ['BS-9 E3010', 'c:1'],
  ['轴承缺油', 'a:3'],
  ['齿轮箱', 'd:1'],
  ['风扇变形', 'e:1'],
  ['减速机检修', 'd:1'],
];
const key = hit => hit.fileId + ':' + hit.line;

test('R2 在两个库共用的有权版本上逐题测量召回、精确率和首个正确排名', async t => {
  const stats = {};
  for (const [text, expected] of samples) {
    const rankings = await index.compare({ text, versions, embedding });
    for (const [channel, hits] of Object.entries(rankings)) {
      for (const hit of hits) {
        assert.equal(hit.versionId, 'v2');
        assert.doesNotMatch(hit.fileId, /denied/);
      }
      const ids = hits.map(key);
      assert.equal(new Set(ids).size, ids.length);
      const counter = stats[channel] ??= { correct: 0, returned: 0, first: [] };
      counter.first.push(ids.indexOf(expected) + 1 || null);
      counter.correct += Number(ids.slice(0, 2).includes(expected));
      counter.returned += ids.slice(0, 2).length;
    }
  }
  for (const [name, stat] of Object.entries(stats)) {
    t.diagnostic(JSON.stringify({ name, recall: stat.correct / samples.length,
      precision: stat.correct / stat.returned, first: stat.first }));
  }
  assert.deepEqual(stats, {
    exact: { correct: 3, returned: 4, first: [1, 1, 1, null, null, null, null] },
    lexical: { correct: 5, returned: 8, first: [1, 1, null, 1, null, 1, 1] },
    vector: { correct: 5, returned: 11, first: [3, 1, null, 1, 1, 1, 1] },
    rrf: { correct: 7, returned: 9, first: [1, 1, 1, 1, 1, 1, 1] },
  });
});

test('追问保留原文，代词补齐型号并扩展同义词，精确编号优先于相近项', async () => {
  const text = '它的 E301 水路不通怎么办？';
  const previous = 'BS-9 的 E302 轴承缺油';
  const result = await index.search({ text, previous, versions, embedding });
  assert.equal(result.query.original, text);
  assert.match(result.query.rewritten, /BS-9/);
  assert.match(result.query.rewritten, /E301 水路不通/);
  assert.match(result.query.rewritten, /冷却管堵塞/);
  assert.doesNotMatch(result.query.rewritten, /E302/);
  assert.equal(attempts.at(-1).parts[0].content, result.query.rewritten);
  assert.deepEqual(result.hits.map(key), ['a:1']);
  assert.deepEqual(result.context.map(key), ['a:2']);
  assert.equal(result.context[0].excerpt, '作业前断电。');
  const newer = await index.search({ text: '它 BS-90 E301 水路', previous, versions, embedding });
  assert.deepEqual(newer.hits.map(key), ['b:1']);
  assert.deepEqual(newer.context, []);
  const adjacent = await index.search({ text: 'BS-9 E302 轴承', versions, embedding });
  assert.deepEqual(adjacent.hits.map(key), ['a:3']);
  assert.deepEqual(adjacent.context, []);
  const none = await index.search({ text: 'BS-9 E3011 水路', versions, embedding });
  assert.deepEqual(none.hits, []);
});

test('重排只能调整有权条目次序，断开或非法排列时按实时权限交付融合结果', async t => {
  t.after(() => blocked.clear());
  const query = { text: '冷却管堵塞', versions, embedding };
  const ordered = await index.search({
    ...query, rerank: model('rerank', ([, ...docs]) => docs.map((_, i) => i).reverse()),
  });
  const request = attempts.at(-1);
  assert.equal(request.purpose, 'rerank');
  assert.doesNotMatch(JSON.stringify(request), /机密|旧版/);
  assert.equal(ordered.degraded, false);
  assert.deepEqual(ordered.hits.map(key), ['c:1', 'a:1']);
  const invalid = await index.search({ ...query, rerank: model('rerank', () => [0, 0, 32]) });
  assert.equal(invalid.degraded, true);
  assert.deepEqual(invalid.hits.map(key), ['b:1', 'a:1']);
  const failed = await index.search({ ...query, rerank: model('rerank', () => {
    blocked.add('a');
    throw new Error('断开');
  }) });
  assert.equal(failed.degraded, true);
  assert.deepEqual(failed.hits.map(key), ['b:1', 'c:1']);
  assert.deepEqual(failed.context, []);
  await assert.rejects(index.search({ ...query, versions: () => undefined }), /权限/);
});

test('助手问答按授权成员检索，重排失败时提示降级，原文行可核验且撤权后拒绝', async t => {
  // 对照组只有同一型号和报警条目。放开 30 份干扰资料时它们会挤占全部向量候选。
  const all = await index.compare({
    text: 'BS-9 E301 冷却管堵塞', embedding,
    versions: () => files.filter(f => f.fileId === 'a' || f.fileId.startsWith('denied'))
      .map(f => ({ fileId: f.fileId, versionId: f.current })),
  });
  assert.equal(all.vector.length, 20);
  assert.ok(all.vector.every(hit => hit.fileId.startsWith('denied')));
  const { request, path, events } = await ask(t, index, config('embedding', embed));
  assert.deepEqual(attempts.map(a => a.purpose), ['inference', 'embedding', 'rerank', 'inference']);
  assert.match(JSON.stringify(attempts[2]), /停机检修/);
  assert.match(JSON.stringify(attempts[3]), /作业前断电/);
  assert.doesNotMatch(JSON.stringify(attempts) + events, /机密|旧版|denied-|E302|E3010|BS-90/);
  assert.match(events, /重排不可用/);
  const snapshot = await (await request(path)).json();
  assert.equal(snapshot.state, 'Completed');
  const claims = snapshot.segments.filter(s => s.kind === 'fact');
  assert.deepEqual(claims.map(s => s.text), ['E301 冷却管堵塞，停机检修。', '作业前断电。']);
  const evidence = path + '/evidence/' + claims[1].evidenceIds[0];
  const source = await (await request(evidence)).json();
  assert.deepEqual(source.source, { fileId: 'a', versionId: 'v2' });
  assert.equal(source.locator.line, 2);
  blocked.add('a');
  assert.equal((await request(evidence)).status, 403);
});

async function ask(t, index, options, knowledgeBaseIds = ['line', 'backup'], readTasks) {
  const { createAssistantApp } = await import('@nexus/ai-api');
  attempts.length = 0;
  const app = await createAssistantApp({
    session: async sub => ({ sub, permissions: ['Assistant.Access'] }),
    knowledge, readTasks,
    retrieval: () => ({
      index, embedding: options,
      rerank: config('rerank', () => { throw new Error('断开'); }),
    }),
    async send(request) {
      attempts.push(request);
      const part = request.parts.findLast(p => p.kind === 'result');
      if (!part) return [{ id: 'lookup', name: 'searchKnowledge', args: {} }];
      const { sources } = JSON.parse(JSON.parse(part.content).text);
      return JSON.stringify(sources.map(({ evidenceId, excerpt }) => ({
        kind: 'fact', evidenceIds: [evidenceId], text: excerpt,
      })));
    },
  });
  await app.listen(0, '127.0.0.1');
  t.after(() => { blocked.clear(); return app.close(); });
  const base = await app.getUrl() + '/api/ai/';
  const request = (path, body) => fetch(base + path, {
    method: body ? 'POST' : 'GET',
    headers: { authorization: 'Bearer lin', 'content-type': 'application/json' },
    body: JSON.stringify(body),
  });
  const conversation = await request('conversations', { requestId: randomUUID(), assistantId: 'general' });
  const submitted = await request('conversations/' + (await conversation.json()).conversationId + '/messages', {
    requestId: 'ask', intent: 'ask', text: 'BS-9 E301 冷却管堵塞',
    scope: { mode: 'knowledgeBases', knowledgeBaseIds },
  });
  assert.equal(submitted.status, 202);
  const path = 'runs/' + (await submitted.json()).runId;
  const events = await (await request(path + '/events')).text();
  return { path, request, events };
}

const first = { generation: 'first', indexSpace, dimensions: 5 };
const second = { generation: 'second', indexSpace: 'r2-v2:5:cosine', dimensions: 5 };
async function rotation() {
  const { createIndexRotation } = await import('@nexus/knowledge-core');
  const documents = new Map(corpus.slice(0, 5).map(([fileId, versionId, title, text, sections]) =>
    [fileId, { document: parseText({ fileId, versionId, title }, text), sections }]));
  const targets = [];
  const options = config('embedding', embed);
  options.routes[0].deployments.push('new');
  options.deployments.push({ ...options.deployments[0], id: 'new', model: 'r2-v2', indexSpace: second.indexSpace });
  options.send = async ({ parts, model, indexSpace }) => {
    const { content, kind } = parts[0];
    targets.push({ kind, content, model, indexSpace });
    const vector = embed([content]);
    return model === 'r2-v2' ? [...vector.slice(1), vector[0]] : vector;
  };
  const state = {
    tenantId: randomUUID(), baseId: 'line', revision: 1, permissionRevision: 1,
    snapshot: () => ({
      revision: state.revision, permissionRevision: state.permissionRevision,
      versions: [...documents.values()].map(({ document: { fileId, versionId } }) => ({ fileId, versionId })),
    }),
    read: async file => documents.get(file.fileId),
    validate: async compare => (await compare('齿轮箱')).vector[0]?.fileId === 'd',
  };
  const manager = createIndexRotation(db, state);
  const session = createModelSession(options);
  await manager.refresh(first, session);
  await manager.activate('first');
  return { documents, targets, options, state, session, manager, reopen: () => createIndexRotation(db, state) };
}

test('换代期间的查询固定旧代，切换后新查询只使用新模型与同一空间的向量', async () => {
  const { manager, state, targets, options, session, reopen } = await rotation();
  await manager.refresh(second, session);
  targets.length = 0;
  const pending = Promise.withResolvers();
  const resume = Promise.withResolvers();
  const query = { text: '齿轮箱', versions: () => state.snapshot().versions, embedding: session };
  const inFlight = manager.search({
    ...query, embedding: createModelSession({
      ...options, async send(...args) {
        const result = await options.send(...args);
        pending.resolve();
        await resume.promise;
        return result;
      },
    }),
  });
  await Promise.race([pending.promise, inFlight]);
  await manager.activate('second');
  const current = await reopen().search(query);
  resume.resolve();
  assert.deepEqual((await inFlight).hits.map(key), ['d:1']);
  assert.deepEqual(current.hits.map(key), ['d:1']);
  assert.deepEqual(targets.map(t => [t.model, t.indexSpace]), [
    ['r2-v1', first.indexSpace], ['r2-v2', second.indexSpace],
  ]);
});

test('换代只追平新增版本，验证失败或水位过期时拒绝切换与回退', async () => {
  const { documents, manager, session, state, targets } = await rotation();
  const original = state.read;
  const started = Promise.withResolvers();
  const resume = Promise.withResolvers();
  state.read = async file => {
    if (file.fileId === 'b') {
      started.resolve();
      await resume.promise;
    }
    return original(file);
  };
  targets.length = 0;
  const building = manager.refresh(second, session);
  await Promise.race([started.promise, building]);
  const updated = parseText({ fileId: 'c', title: '新手册', versionId: 'v3' }, 'E3010 新版水路。');
  documents.set('c', { document: updated, sections: ['E3010'] });
  documents.delete('b');
  state.revision++;
  state.permissionRevision++;
  resume.resolve();
  await building;
  assert.equal(targets.filter(t => t.kind === 'document' && t.content.includes('停机检修')).length, 1);
  assert.doesNotMatch(JSON.stringify(targets), /过热|水路异常/);
  assert.match(JSON.stringify(targets), /新版水路/);
  state.permissionRevision++;
  await assert.rejects(manager.activate('second'), /过期/);
  const validate = state.validate;
  state.validate = async () => false;
  await assert.rejects(manager.refresh(second, session), /验证失败/);
  await assert.rejects(manager.activate('second'), /过期/);
  state.validate = validate;
  await manager.refresh(second, session);
  await manager.activate('second');
  const query = { text: 'E3010', versions: () => state.snapshot().versions, embedding: session };
  assert.equal((await manager.search(query)).hits[0].versionId, 'v3');
  // 新模型故障。旧代未追平，不能通过回退绕开授权或使用旧版资料。
  await assert.rejects(manager.search({ ...query, embedding }), /部署/);
  await assert.rejects(manager.activate('first'), /过期/);
  await assert.rejects(manager.refresh({ ...first, indexSpace: second.indexSpace }, session), /配置/);
  await manager.refresh(first, session);
  await manager.activate('first');
  assert.equal((await manager.search(query)).hits[0].versionId, 'v3');
  assert.equal(targets.at(-1).indexSpace, first.indexSpace);
});

test('换代与安全回退不恢复已撤权的片段，助手历史引用仍可定位原版原行', async t => {
  const { manager, documents, options, state, session, targets } = await rotation();
  const { request, path, events } = await ask(t, manager, options, ['line']);
  assert.match(events, /作业前断电/);
  const snapshot = await (await request(path)).json();
  assert.equal(snapshot.state, 'Completed');
  const claim = snapshot.segments.find(s => s.text === '作业前断电。');
  const evidence = path + '/evidence/' + claim.evidenceIds[0];
  const original = await (await request(evidence)).json();
  assert.deepEqual(original.source, { fileId: 'a', versionId: 'v2' });
  assert.equal(original.locator.line, 2);
  await manager.refresh(second, session);
  // 撤销索引机器对 b 的访问，用户侧仍可见原版本。两代都已有它的向量。
  documents.delete('b');
  state.permissionRevision++;
  for (const config of [second, first]) {
    await manager.refresh(config, session);
    await manager.activate(config.generation);
    const hidden = await manager.search({ text: 'BS-90 E301', versions, embedding: session });
    assert.deepEqual(hidden.hits, []);
    assert.deepEqual(await (await request(evidence)).json(), original);
    const next = await ask(t, manager, options, ['line']);
    assert.match(next.events, /作业前断电/);
    assert.equal(targets.at(-1).indexSpace, config.indexSpace);
  }
  blocked.add('a');
  assert.equal((await request(evidence)).status, 403);
  assert.deepEqual((await manager.search({ text: 'BS-9 E301', versions, embedding: session })).hits, []);
  state.snapshot = () => undefined;
  await assert.rejects(manager.search({ text: '齿轮箱', versions, embedding: session }), /权限/);
});

test('换代拒绝跳过评测、已被替代的任务和跨库读指针', async () => {
  const { manager, state, session, reopen } = await rotation();
  const validate = state.validate;
  state.validate = async () => true;
  await assert.rejects(manager.refresh(second, session), /验证失败/);
  await assert.rejects(manager.activate('second'), /未验证/);
  const started = Promise.withResolvers();
  const resume = Promise.withResolvers();
  state.validate = async compare => {
    started.resolve();
    await resume.promise;
    return validate(compare);
  };
  const slow = manager.refresh(second, session);
  await Promise.race([started.promise, slow]);
  state.validate = async () => false;
  await assert.rejects(manager.refresh(second, session), /验证失败/);
  resume.resolve();
  await assert.rejects(slow, /已被替代/);
  await assert.rejects(manager.activate('second'), /未验证/);
  state.baseId = 'other';
  await assert.rejects(reopen().search({ text: '齿轮箱', versions, embedding: session }), /未就绪/);
});

test('知识库查询等待尚未发布的索引，激活后由原任务交付获准来源', {
  skip: !process.env.ASSISTANT_TEST_DB && '需要隔离 PostgreSQL',
}, async t => {
  const { createFileReads } = await import('@nexus/ai-api');
  const { createIndexRotation, openFileProcessing, textParser } = await import('@nexus/knowledge-core');
  const { openReadTasks, syntheticLaunches } = await import('@nexus/assistant-core');
  const { state, options, session } = await rotation();
  const share = randomUUID();
  const manager = createIndexRotation(db, { ...state, tenantId: share });
  const store = openReadTasks(process.env.ASSISTANT_TEST_DB);
  const processing = openFileProcessing(process.env.ASSISTANT_TEST_DB, textParser);
  t.after(async () => { await store.close(); await processing.close(); });
  await store.migrate();
  const { readTasks, reconcile } = createFileReads({
    store, processing, share, launches: syntheticLaunches(() => undefined),
    check: async task => ({ allowed: true, subject: task.userId, remaining: 3 }),
    read: () => assert.fail('语义检索不触发即时解析'), find: () => undefined,
    async send(request) {
      const part = request.parts.find(p => p.kind === 'result');
      const { sources } = JSON.parse(JSON.parse(part.content).text);
      const { evidenceId, excerpt } = sources[0];
      return JSON.stringify([{ kind: 'fact', evidenceIds: [evidenceId], text: excerpt }]);
    },
  });
  const { path, request } = await ask(t, manager, options, ['line'], readTasks);
  const view = async () => (await request(path)).json();
  assert.equal((await view()).stage, 'index');
  await reconcile();
  assert.equal((await view()).state, 'WaitingForTask');
  await manager.refresh(first, session);
  await manager.activate('first');
  await reconcile();
  const answer = await view();
  assert.equal(answer.state, 'Completed');
  assert.match(answer.segments[0].text, /冷却管堵塞/);
  assert.equal((await request(path + '/evidence/' + answer.segments[0].evidenceIds[0])).status, 200);
});
