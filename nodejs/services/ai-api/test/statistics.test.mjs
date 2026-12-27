import { execFileSync } from 'node:child_process';
import { request as httpsRequest } from 'node:https';
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { mkdtempSync, readFileSync, rmSync, statSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { openDeliveryReceiver } from './delivery-receiver.mjs';
import { controlledStatistics } from '@nexus/knowledge-core';
import { syntheticTemperature } from '@nexus/tool-core';
import * as api from '@nexus/ai-api';

const config = { authority: 'https://iam', issuer: 'https://issuer', file: 'https://file',
  sourceRevision: '2', targetRevision: '3' };
const site = 's'.repeat(32);
const online = { credential: 'i'.repeat(32), clientId: 'statistics', secret: 'secret' };
const actor = randomUUID(), roleId = randomUUID(), decisionId = randomUUID().replaceAll('-', '');
const path = '/api/ai/statistics/knowledge-bases/controlled-csv/temperature';
const { apis } = JSON.parse(readFileSync(new URL('../../../../docs/ai/assistant/statistics.json', import.meta.url)));
const scope = { scopeId: 'csv', sourceRevision: 'r1', directoryIds: [randomUUID(), randomUUID()] };
const denial = (status, code) => Response.json({ code, correlationId: 'trace' }, { status });

const pem = execFileSync('openssl', ['req', '-nodes', '-newkey', 'rsa:2048', '-x509',
  '-subj', '/CN=localhost', '-keyout', '-'], { stdio: ['ignore', 'pipe', 'ignore'] });
async function connect(t, send, resolve, audit) {
  const app = await api.createStatisticsApp({ config, site, online, resolve, audit, https: { key: pem, cert: pem } }, send);
  await app.listen(0, '127.0.0.1');
  t.after(() => app.close());
  const url = await app.getUrl();
  return (headers = {}, body, query = '', route = path) => new Promise((resolve, reject) => {
    const req = httpsRequest(url + route + query, {
      method: 'POST', headers: { authorization: 'Bearer session', ...headers }, ca: pem, servername: 'localhost',
    }, async res => {
      const chunks = [];
      for await (const chunk of res) chunks.push(chunk);
      resolve(new Response(Buffer.concat(chunks), { headers: res.headers, status: res.statusCode }));
    });
    req.once('error', reject);
    req.end(body);
  });
}
async function closed(response, status) {
  assert.equal(response.status, status);
  assert.equal(response.headers.get('cache-control'), 'no-store');
  const body = await response.json();
  assert.deepEqual(Object.keys(body).sort(), ['code', 'correlationId']);
  assert.ok(body.correlationId);
}

test('仅接受登记的空 POST，直调须按本人决策，拒绝附带证明和正文', async t => {
  const temperature = apis.find(a => a.code === 'Statistics.Temperature');
  assert.equal(temperature.routes[0].path.replace('{baseId}', 'controlled-csv'), path);
  const directory = mkdtempSync(join(tmpdir(), 'delivery-audit-'));
  const receiver = openDeliveryReceiver(directory);
  t.after(() => { receiver.close(); rmSync(directory, { recursive: true }); });
  let decisions = 0;
  const request = await connect(t, async req => {
    assert.equal(req.url, 'https://iam/authorization/v1/statistics-decisions');
    assert.equal(req.headers.get('authorization'), 'Bearer ' + site);
    assert.equal(req.headers.get('x-nexus-subject-proof'), 'session');
    assert.deepEqual(await req.json(), { schemaVersion: '1.0', stage: 'service', mode: 'user',
      capabilities: ['statisticsAssignment'], entry: { application: 'Assistant',
        api: temperature.code, operation: temperature.code, revision: '2' } });
    decisions++;
    return denial(403, 'Operation');
  }, async () => scope, receiver.audit);
  await closed(await request({ authorization: 'Basic none' }), 401);
  await closed(await request({ 'x-nexus-upstream-proof': 'other' }), 400);
  await closed(await request({}, '{}'), 400);
  await closed(await request({}, undefined, '?scope=extra'), 400);
  await closed(await request(), 403);
  await closed(await request({ 'content-type': 'application/json' }), 403);
  await closed(await request({}, undefined, '', path.replace('controlled', '%63ontrolled')), 400);
  assert.equal(decisions, 2);
  if (process.platform !== 'win32') assert.equal(statSync(receiver.path).mode & 0o777, 0o600);
  const events = readFileSync(receiver.path, 'utf8').trim().split('\n').map(line => JSON.parse(line));
  assert.deepEqual(events.map(e => e.status), [401, 400, 400, 400, 403, 403, 400]);
  for (const event of events) {
    assert.deepEqual(event, { operation: 'Statistics.Temperature', correlationId: event.correlationId,
      status: event.status, result: 'denied' });
  }
});

const [first, second] = [randomUUID(), randomUUID()].sort();
const versionId = randomUUID(), secondVersion = randomUUID();
async function fixture(t) {
  const id = randomUUID(), cutoff = Date.now();
  const state = { id, audit: [], operations: [], calls: [], resolve: async () => scope };
  const proofs = new Map();
  const send = async req => {
    const url = new URL(req.url);
    if (url.origin === config.issuer) {
      assert.equal((await req.formData()).get('target_application'), 'File');
      return Response.json({ token_type: 'Bearer', access_token: 'machine' });
    }
    if (url.origin === config.authority) {
      const body = await req.json();
      if (url.pathname === '/authorization/v1/statistics-decisions') {
        const { entry, capabilities, ...common } = body;
        assert.deepEqual(capabilities, ['statisticsAssignment']);
        const { uses, enabled } = apis.find(a => a.code === entry.api);
        assert.equal(enabled, false);
        const { resource, action, purpose, fieldCeiling } = uses[0];
        state.operations.push(entry.api);
        const grant = { roleId, sourceId: 'd-0', source: 'global', organizationId: null, feature: entry.api,
          resource, action, purpose, boundary: 'self', mandatory: { type: 'all' }, fields: structuredClone(fieldCeiling) };
        state.alter?.(grant);
        return Response.json({ ...common, entry, decisionId, snapshot: 's',
          subject: { subjectId: actor, kind: 'user', assignments: [grant] } });
      }
      assert.equal(url.pathname, '/authorization/v1/statistics-delegations');
      assert.equal(body.mode, 'delegated');
      assert.equal(body.source.api, 'Statistics.Temperature');
      assert.equal(body.call.purpose, 'statistics');
      const { callId } = body.call;
      const proof = randomUUID();
      proofs.set(proof, body);
      return Response.json({ callId, chainId: 'chain', expiresAt: new Date(Date.now() + 15000) },
        { headers: { 'X-Nexus-Delegation-Proof': proof } });
    }
    const proof = req.headers.get('x-nexus-upstream-proof');
    const { target, call } = proofs.get(proof);
    proofs.delete(proof);
    assert.equal(url.origin, config.file);
    assert.equal(req.headers.get('x-nexus-call-id'), call.callId);
    assert.equal(req.headers.get('authorization'), 'Bearer machine');
    assert.equal(target.revision, '3');
    state.calls.push(target.api);
    state.lastCall = call.callId;
    const fault = state.file?.(target.api, call);
    if (fault) return fault;
    const root = '/internal/file/statistics-manifests';
    if (target.api === 'FileStatistics.Freeze') {
      assert.equal(url.pathname, root);
      assert.deepEqual(await req.json(), { ...scope, requestId: call.requestId, ruleId: 'synthetic-temperature-v1' });
      return Response.json({ id, cutoff, expiresAt: cutoff + 900000, total: 2 });
    }
    assert.equal(call.id, id);
    if (target.api === 'FileStatistics.Check') {
      assert.equal(url.pathname, root + '/' + id + '/check');
      assert.equal(req.body, null);
      return new Response(null, { status: 204 });
    }
    if (target.api === 'FileStatistics.Page') {
      assert.equal(url.pathname, root + '/' + id + '/pages');
      const { offset } = await req.json();
      assert.equal(offset, call.offset);
      const item = { fileId: offset ? second : first, versionId: offset ? secondVersion : versionId, matches: offset ? 1 : 2 };
      return Response.json({ id, offset, items: [item], end: offset === 1 });
    }
    assert.equal(target.api, 'FileStatistics.Input');
    assert.equal(req.method, 'GET');
    assert.equal(url.pathname, root + '/' + id + '/files/' + call.fileId + '/versions/' + (call.fileId === first ? versionId : secondVersion));
    return new Response('设备,温度(℃)\nE001,' + (call.fileId === first ? '75' : '76'),
      { headers: { 'content-type': 'text/csv' } });
  };
  const request = await connect(t, send, (user, base) => {
    assert.equal(user, actor);
    assert.equal(base, 'controlled-csv');
    return state.resolve();
  }, event => state.audit.push(event));
  return { request, state };
}

test('按清单实际字段与聚合能力核权，连续两页读取同版，交付前重查整份清单', async t => {
  const { request, state } = await fixture(t);
  const response = await request({ 'x-nexus-operation': 'Statistics.Temperature', 'x-nexus-csrf': '1' });
  assert.equal(response.status, 200);
  const result = await response.json();
  assert.deepEqual(state.audit.at(-1), {
    correlationId: state.audit.at(-1)?.correlationId, actorId: actor, operation: 'Statistics.Temperature',
    decisionId, callId: state.lastCall, manifestId: state.id, result: 'complete', status: 200,
  });
  assert.equal(result.overallExceeded, 1);
  assert.deepEqual(result.inputs, [
    { fileId: first, versionId, status: 'success' },
    { fileId: second, versionId: secondVersion, status: 'success' },
  ]);
  assert.deepEqual(result.coverage, { matched: 3, duplicates: 1, total: 2, unique: 2, success: 2,
    failed: 0, excluded: 0, missing: 0, ratio: 1 });
  assert.deepEqual(new Set(state.operations), new Set(apis.map(a => a.code)));
  assert.deepEqual(state.calls.filter(c => c !== 'FileStatistics.Check'), ['FileStatistics.Freeze',
    'FileStatistics.Page', 'FileStatistics.Input', 'FileStatistics.Page', 'FileStatistics.Input']);
  for (let i = 1; i < state.calls.length; i++) {
    if (state.calls[i] !== 'FileStatistics.Check') assert.equal(state.calls[i - 1], 'FileStatistics.Check');
  }
  assert.equal(state.calls.at(-1), 'FileStatistics.Check');
});

test('页或输入委派失权、到期与依赖中断均无计数，不使用后续复核掩盖本次失败', async t => {
  const { request, state } = await fixture(t);
  for (const operation of ['FileStatistics.Page', 'FileStatistics.Input']) {
    for (const [status, code] of [[401, 'Subject'], [403, 'Operation'], [404, 'NotFound'], [409, 'Conflict'], [503, 'Unavailable']]) {
      state.calls = [];
      state.file = (api, call) => {
        if (api === operation && (call.offset === 1 || call.fileId === second)) return denial(status, code);
      };
      await closed(await request(), status);
      assert.equal(state.calls.at(-1), operation);
    }
  }
});

test('错序、漏项、重复、结束异常只统计已核验的页，已授权列不符计作整份失败', async t => {
  const { request, state } = await fixture(t);
  for (const fault of [{ offset: 2 }, { end: false }, { items: [] },
    { items: [{ fileId: first, versionId, matches: 1 }] },
    { items: [{ fileId: '00000000-0000-0000-0000-000000000001', versionId, matches: 1 }] }]) {
    state.file = (api, call) => api === 'FileStatistics.Page' && call.offset === 1 &&
      Response.json({ id: call.id, offset: 1, items: [{ fileId: second, versionId: secondVersion, matches: 1 }], end: true, ...fault });
    const report = await (await request()).json();
    assert.equal(report.reason, 'incomplete-manifest');
    assert.equal(report.coverage.missing, 1);
    assert.equal(report.coverage.ratio, 0.5);
    assert.equal(report.status, 'partial');
    assert.equal(state.audit.at(-1).result, 'partial');
    assert.doesNotMatch(JSON.stringify(state.audit), /E001|session|machine|Bearer|proof|observations/);
    assert.ok(!('overallExceeded' in report));
  }
  state.file = (api, call) => api === 'FileStatistics.Input' && call.fileId === second && denial(422, 'InvalidInput');
  const result = await (await request()).json();
  assert.equal(result.reason, 'missing-input');
  assert.equal(result.coverage.failed, 1);
  assert.equal(result.coverage.ratio, 0.5);
  assert.ok(!('overallExceeded' in result));
});

test('撤回聚合或交付权限、范围变化或到期时不披露已处理的版本', async t => {
  const { request, state } = await fixture(t);
  state.alter = grant => {
    if (grant.purpose === 'compute') grant.fields.temperature.permissions = [];
  };
  await closed(await request(), 503);
  assert.deepEqual(state.calls, []);
  state.alter = grant => {
    if (grant.purpose === 'deliver') grant.fields.versionId.read = 'hidden';
  };
  await closed(await request(), 503);
  assert.ok(state.calls.includes('FileStatistics.Input'));
  state.alter = undefined;
  state.calls = [];
  state.resolve = async () => state.calls.includes('FileStatistics.Input') ? { ...scope, sourceRevision: 'new' } : scope;
  await closed(await request(), 404);
  assert.equal(state.calls.filter(c => c === 'FileStatistics.Page').length, 1);
  state.resolve = async () => scope;
  state.calls = [];
  state.file = operation => operation === 'FileStatistics.Check' && state.operations.at(-1) === 'Statistics.Deliver' &&
    denial(404, 'NotFound');
  await closed(await request(), 404);
  assert.equal(state.calls.filter(c => c === 'FileStatistics.Input').length, 2);
  state.calls = [];
  state.file = operation => {
    const expiresAt = Date.now();
    if (operation === 'FileStatistics.Freeze') return Response.json({
      id: state.id, cutoff: expiresAt - 900000, expiresAt, total: 1,
    });
  };
  await closed(await request(), 409);
  assert.ok(!state.calls.includes('FileStatistics.Page'));
});

test('受控统计用例清零输入，取消期间不再进入交付操作', async () => {
  const abort = new AbortController();
  const bytes = Buffer.from('设备,温度(℃)\nE001,80');
  const operations = [];
  const current = Date.now();
  const authority = {
    async authorize(operation) { operations.push(operation); return actor; },
    async freeze() { return { id: 'frozen', cutoff: current, expiresAt: current + 900000, total: 1 }; },
    async page() { return { id: 'frozen', offset: 0, items: [{ fileId: first, versionId, matches: 2 }], end: true }; },
    async input() { setImmediate(() => abort.abort()); return bytes; },
    async check() {},
  };
  await assert.rejects(controlledStatistics('controlled-csv', async () => scope, authority,
    syntheticTemperature, abort.signal), { name: 'AbortError' });
  assert.ok(bytes.every(value => value === 0));
  assert.ok(!operations.includes('Statistics.Deliver'));
});

test('统计站点缺少 HTTPS 证书时拒绝启动', async () => {
  await assert.rejects(api.createStatisticsApp({ config, site, online, resolve: async () => scope }), /HTTPS/);
});

test('统计站点缺少交付审计接收端时拒绝启动', async () => {
  await assert.rejects(api.createStatisticsApp({
    config, site, online, resolve: async () => scope, https: { key: pem, cert: pem },
  }), /审计/);
});

test('交付审计持久化失败后拒绝新请求，普通日志和指标不接收审计内容', async t => {
  const { channel } = await import('node:diagnostics_channel');
  const messages = [], events = [];
  for (const name of ['nexus.ai.log', 'nexus.ai.duration']) {
    const output = channel(name);
    const capture = value => messages.push(value);
    output.subscribe(capture);
    t.after(() => output.unsubscribe(capture));
  }
  let calls = 0;
  const request = await connect(t, async () => {
    calls++;
    return denial(403, 'Operation');
  }, async () => scope, async event => {
    events.push(event);
    if (events.length === 1) throw Error('审计接收端不可用');
  });
  await closed(await request(), 403);
  await closed(await request(), 503);
  assert.equal(calls, 1);
  assert.deepEqual(events.map(e => e.result), ['denied', 'failed']);
  assert.deepEqual(messages, []);
});
