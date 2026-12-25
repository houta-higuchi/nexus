import test from 'node:test';
import assert from 'node:assert/strict';
import { createAssistantApp } from '@nexus/ai-api';

const reply = '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。';
const auto = { mode: 'auto' };

async function chat(t, respond = () => reply) {
  const attempts = [];
  const app = await createAssistantApp({
    session: async () => ({ sub: 'editor', permissions: ['Assistant.Access'] }),
    send: async request => {
      attempts.push(request);
      return respond(request);
    },
  });
  await app.listen(0, '127.0.0.1');
  t.after(() => app.close());
  const url = await app.getUrl();
  const api = (path, data) => fetch(url + '/api/ai/' + path, {
    method: data ? 'POST' : 'GET',
    headers: { authorization: 'Bearer sample', ...data && { 'content-type': 'application/json' } },
    body: JSON.stringify(data),
  });
  const create = async requestId => {
    const res = await api('conversations', { requestId, assistantId: 'general' });
    return 'conversations/' + (await res.json()).conversationId;
  };
  const path = await create('main');
  const submit = (body, target = path) => api(target + '/messages', { intent: 'ask', scope: auto, ...body });
  async function ask(text, parentMessageId, scope = auto, expected = 'Completed', editMessageId) {
    const res = await submit({ requestId: crypto.randomUUID(), text, parentMessageId, scope, editMessageId });
    assert.equal(res.status, 202);
    const run = 'runs/' + (await res.json()).runId;
    await (await api(run + '/events')).text();
    const snapshot = await (await api(run)).json();
    assert.equal(snapshot.state, expected);
    return snapshot;
  }
  const read = async () => (await (await api(path)).json()).turns;
  return { attempts, ask, read, create, submit };
}

test('编辑提问保留原分支，追问只发送所选祖先，拒绝跨会话或未完成的父节点', async t => {
  const { ask, attempts, read, create, submit } = await chat(t);
  const root = await ask('共同祖先');
  const old = await ask('原分支内容', root.outputMessageId);
  const before = await read();
  const edited = await ask('修订分支内容', root.outputMessageId, auto, 'Completed', old.inputMessageId);
  assert.notEqual(old.inputMessageId, edited.inputMessageId);
  assert.doesNotMatch(JSON.stringify(attempts.at(-1)), /原分支内容/);
  await ask('回到原分支', old.outputMessageId);
  assert.match(JSON.stringify(attempts.at(-1)), /共同祖先.*原分支内容/);
  assert.doesNotMatch(JSON.stringify(attempts.at(-1)), /修订分支内容/);
  const turns = await read();
  assert.deepEqual(turns.slice(0, 2), before);
  assert.equal(turns[2].parentMessageId, turns[1].parentMessageId);
  const body = { requestId: 'foreign', text: '无效', parentMessageId: old.outputMessageId };
  const other = await create('other');
  assert.equal((await submit(body, other)).status, 409);
  assert.equal((await submit({ ...body, editMessageId: old.inputMessageId })).status, 409);
  assert.equal((await submit({ ...body, parentMessageId: undefined, editMessageId: root.inputMessageId }, other)).status, 409);
  assert.equal((await submit({ ...body, parentMessageId: root.inputMessageId })).status, 409);
  assert.equal((await submit({ requestId: 'stale', text: '误发根节点' })).status, 409);
  await ask('修改根提问', undefined, auto, 'Completed', root.inputMessageId);
  assert.doesNotMatch(JSON.stringify(attempts.at(-1)), /共同祖先/);
  assert.equal(attempts.length, 5);
});

const selected = (...ids) => ({
  mode: 'selectedOnly', files: ids.map(fileId => ({ fileId, versionId: 'v1' })),
});
const both = selected('A', 'B');
const onlyA = selected('A');

test('范围随分支保存，缩小范围后模型只见兼容历史和合成资源', async t => {
  const { ask, attempts, read, submit } = await chat(t);
  const root = await ask('A的独有历史', undefined, onlyA);
  const wide = await ask('B的独有历史', root.outputMessageId, both);
  const old = await read();
  assert.deepEqual(old[1].scope, both);
  assert.match(JSON.stringify(attempts.at(-1)), /sample-bravo/);
  const narrow = await ask('缩小范围', wide.outputMessageId, onlyA);
  const sent = JSON.stringify(attempts.at(-1));
  assert.match(sent, /A的独有历史/);
  assert.match(sent, /sample-alpha/);
  assert.doesNotMatch(sent, /B的独有历史|sample-bravo/);
  await ask('另一个分支', root.outputMessageId, both);
  assert.doesNotMatch(JSON.stringify(attempts.at(-1)), /B的独有历史|缩小范围/);
  assert.deepEqual((await read()).slice(0, 2), old);
  const body = { requestId: 'ids', text: 'test', parentMessageId: narrow.outputMessageId };
  for (const scope of [selected(), selected('C'), selected('A', 'A'),
    { mode: 'selectedOnly', files: [{ fileId: 'A', versionId: 'v2' }] }]) {
    assert.equal((await submit({ ...body, scope })).status, 400);
  }
  assert.equal((await submit({ ...body, scope: onlyA })).status, 202);
  assert.equal((await submit({ ...body, scope: both })).status, 409);
});

test('超长会话压缩为早期摘录和近期完整轮次，收窄后重新组装摘要', async t => {
  const { ask, attempts, read } = await chat(t);
  const first = await ask('B独有摘要' + '远'.repeat(3500) + '旧尾', undefined, both);
  let parent = first.outputMessageId;
  for (let i = 0; i < 4; i++) {
    const turn = await ask('A早期摘录' + i + '中'.repeat(2700), parent, onlyA);
    parent = turn.outputMessageId;
  }
  const last = await ask('近期条件', parent, onlyA);
  const wide = await ask('当前目标', last.outputMessageId, both);
  const sent = JSON.stringify(attempts.at(-1).parts);
  assert.ok(Buffer.byteLength(sent) <= 16_000);
  assert.match(sent, /B独有摘要/);
  assert.doesNotMatch(sent, /旧尾/);
  assert.match(sent, /近期条件.*先明确会议目标.*当前目标/);
  await ask('仅限 A', wide.outputMessageId, onlyA);
  const limited = JSON.stringify(attempts.at(-1).parts);
  assert.match(limited, /A早期摘录0.*近期条件.*仅限 A/);
  assert.doesNotMatch(limited, /B独有摘要|sample-bravo|当前目标/);
  assert.equal((await read())[0].text, 'B独有摘要' + '远'.repeat(3500) + '旧尾');
});

test('超长历史下 Pi 后续请求保留本轮工具调用和匹配结果，不泄露未选资料', async t => {
  const { ask, attempts } = await chat(t, ({ parts }) => {
    if (parts.at(-1).kind !== 'user' || !JSON.parse(parts.at(-1).content).text.includes('读取当前')) return reply;
    return [{ id: 'read1', name: 'readSelected', args: {} }];
  });
  const first = await ask('很早' + '旧'.repeat(3000), undefined, onlyA);
  const recent = await ask('近期' + '新'.repeat(3000), first.outputMessageId, onlyA);
  await ask('读取当前资料', recent.outputMessageId, onlyA);
  assert.equal(attempts.length, 4);
  const { parts } = attempts.at(-1);
  assert.ok(Buffer.byteLength(JSON.stringify(parts)) <= 16_000);
  assert.match(JSON.stringify(parts), /近期.*读取当前资料/);
  const call = JSON.parse(parts.at(-2).content).calls[0];
  const result = JSON.parse(parts.at(-1).content);
  assert.equal(call.id, 'read1');
  assert.equal(result.id, call.id);
  assert.equal(result.name, call.name);
  assert.equal(result.failed, false);
  assert.match(result.text, /sample-alpha/);
  assert.doesNotMatch(JSON.stringify(parts), /sample-bravo/);
});

test('最小输入超过目标窗口时拒绝发送，仍可提交缩小后的问题', async t => {
  const { ask, attempts } = await chat(t);
  const failed = await ask('长'.repeat(7000), undefined, onlyA, 'Failed');
  assert.equal(failed.outputMessageId, undefined);
  assert.equal(attempts.length, 0);
  await ask('精简问题', undefined, onlyA);
  assert.equal(attempts.length, 1);
});
