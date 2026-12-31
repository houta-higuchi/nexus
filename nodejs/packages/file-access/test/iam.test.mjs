import test from 'node:test';
import assert from 'node:assert/strict';
import { taskExecutor, fileAccess } from '@nexus/file-access';

const taskId = '4f82aa8b-f2bc-41f6-819a-9cbe2f766317';
const actor = '76314f1a-555d-463c-8710-dff0b1baa835';
const file = { fileId: '7bad91ed-9b9e-434c-add5-a83143288ac9', versionId: '01071b30-b944-4f62-9007-00a8c0db71ba' };
const config = {
  origin: 'https://iam.test', credential: 'a'.repeat(32),
  application: 'AI', api: 'Jobs.Read', operation: 'Jobs.Resume', revision: 'r1',
};
const response = {
  schemaVersion: '1.0', decisionId: 'D51', snapshot: 'S105', stage: 'task',
  api: 'Jobs.Read', operation: 'Jobs.Resume', revision: 'r1', plans: [],
};
const headers = { 'X-Nexus-Task-Actor': actor, 'X-Nexus-Task-Id': taskId };
const task = { actor, taskId, proof: 'protected' };

test('按 IAM 任务协议使用绑定执行器和受保护的发起关系，每次任务重新取得准入', async () => {
  const requests = [];
  const admit = taskExecutor(config, async request => {
    requests.push(request);
    if (requests.length > 1) return Response.json({ code: 'Operation', correlationId: 'test' }, { status: 403 });
    return Response.json(response, { headers });
  });
  const access = fileAccess({
    admit,
    authorize: async () => ({ service: true, subject: true, scope: true, version: true, snapshot: 'file' }),
    execute: async ({ snapshot }) => snapshot,
  });
  assert.deepEqual(await access.task(task, 'resume', file), { status: 'ok', value: 'file' });
  assert.deepEqual(await access.task(task, 'resume', file), { status: 'denied' });
  assert.equal(requests.length, 2);
  const request = requests[0];
  assert.equal(request.url, 'https://iam.test/authorization/v1/decisions');
  assert.equal(request.method, 'POST');
  assert.equal(request.redirect, 'error');
  assert.equal(request.headers.get('authorization'), 'Bearer ' + config.credential);
  assert.equal(request.headers.get('X-Nexus-Subject-Proof'), task.proof);
  assert.equal(request.headers.get('X-Nexus-Task-Id'), taskId);
  assert.deepEqual(await request.json(), {
    schemaVersion: '1.0', application: 'AI', api: 'Jobs.Read', operation: 'Jobs.Resume',
    revision: 'r1', stage: 'task', mode: 'onBehalfTask', capabilities: [],
  });
});

test('拒绝不安全的目标，IAM 协议不符或故障时停止，错误不包含凭据或原始响应', async () => {
  for (const origin of ['http://iam.test', 'https://secret@iam.test', 'https://iam.test/path']) {
    assert.throws(() => taskExecutor({ ...config, origin }), /invalid configuration/);
  }
  for (const bad of [
    new Response('secret', { status: 503, headers }),
    Response.json(response, { headers: { ...headers, 'X-Nexus-Task-Id': file.versionId } }),
    Response.json(response, { headers: { ...headers, 'X-Nexus-Task-Actor': 'secret' } }),
    ...[{ stage: 'service' }, { api: 'Other' }, { operation: 'Other' }, { revision: 'r2' },
        { snapshot: '' }, { plans: [{}] }, { previews: [] }, { schemaVersion: '2' },
        { decisionId: '' }, { snapshot: 'a'.repeat(65536) }]
      .map(change => Response.json({ ...response, ...change }, { headers })),
  ]) {
    const admit = taskExecutor(config, async () => bad);
    await assert.rejects(admit(task, AbortSignal.timeout(1000)), { message: 'IAM unavailable' });
  }
});

test('索引机器仅向指定受众申请凭据，令牌失败不接受错误或替代凭据', async () => {
  const { machineToken } = await import('@nexus/file-access');
  const inputs = [];
  const responses = [
    Response.json({ access_token: 'index-token', token_type: 'Bearer' }),
    Response.json({ access_token: 'other', token_type: 'invalid' }),
    new Response('secret', { status: 503 }),
  ];
  const acquire = machineToken({
    origin: 'https://auth.test', clientId: 'index', secret: 'isolated', targetApplication: 'File',
  }, async request => {
    inputs.push(request);
    return responses.shift();
  });
  assert.equal(await acquire(), 'index-token');
  assert.equal(inputs[0].url, 'https://auth.test/connect/token');
  assert.equal(inputs[0].method, 'POST');
  assert.equal(inputs[0].redirect, 'error');
  assert.deepEqual(Object.fromEntries(new URLSearchParams(await inputs[0].text())), {
    grant_type: 'client_credentials', client_id: 'index', client_secret: 'isolated', target_application: 'File',
  });
  await assert.rejects(acquire(), { message: 'IAM unavailable' });
  await assert.rejects(acquire(), { message: 'IAM unavailable' });
});

test('提交和执行分别绑定执行器，保存 IAM 签发的任务发起关系，不保存用户令牌或准入快照', async () => {
  const { taskSubmitter } = await import('@nexus/file-access');
  const requests = [];
  const submit = taskSubmitter({ ...config, credential: 's'.repeat(32) }, async request => {
    requests.push(request);
    return Response.json({ ...response, stage: 'service' }, {
      headers: requests.length === 1 ? { ...headers, 'X-Nexus-Task-Proof': 'protected' } : headers,
    });
  });
  assert.deepEqual(await submit(taskId, 'user-token'), task);
  assert.equal(requests[0].headers.get('Authorization'), 'Bearer ' + 's'.repeat(32));
  assert.equal(requests[0].headers.get('X-Nexus-Subject-Proof'), 'user-token');
  const body = await requests[0].json();
  assert.equal(body.mode, 'user');
  assert.equal(body.stage, 'service');
  await assert.rejects(submit(taskId, 'user-token'), { message: 'IAM unavailable' });
});

// IAM 33 受控单记录 Read 协议。记录由受信来源解析，不能据此推定对 File 版本有权。
test('每次下载单独申请原用户的记录委派，源端撤权与错配计划均不交付预热内容', async () => {
  const { delegatedRead } = await import('@nexus/file-access');
  const record = 'eec0d6f8-0c07-4142-874e-383a9504c8a5';
  const options = {
    ...config, application: 'File', api: 'Attachment.Download', operation: 'Attachment.Read',
    resource: 'Attachment', purpose: 'Report', field: 'content',
  };
  const plan = {
    resource: 'Attachment', action: 'Read', purpose: 'Report',
    mandatory: { type: 'comparison', field: 'id', operator: 'eq', binding: 'record' },
    bindings: { record: { type: 'id', values: [record] }, actor: { type: 'id', values: [actor] } },
    branches: [{
      id: 'read', condition: { type: 'comparison', field: 'owner', operator: 'eq', binding: 'actor' },
      fields: { content: { read: 'plain', permissions: [] } },
    }],
  };
  const decision = {
    ...response, stage: 'service', api: 'Attachment.Download', operation: 'Attachment.Read', plans: [plan],
  };
  const signed = { headers: { 'X-Nexus-Delegation-Proof': 'upstream' } };
  const requests = [];
  let result;
  const issue = delegatedRead(options, async request => { requests.push(request); return result; });
  let permitted = true;
  const cache = new Map();
  const access = fileAccess({
    async authorize({ identity, target, operation }) {
      if (identity.actor !== actor || identity.proof !== 'upstream' || operation !== 'download' ||
          target.fileId !== file.fileId || target.versionId !== file.versionId) return null;
      return { service: true, subject: true, scope: true, version: permitted, snapshot: 'file' };
    },
    async execute({ target }) {
      if (!cache.has(target.versionId)) cache.set(target.versionId, '受限正文');
      return cache.get(target.versionId);
    },
  });
  async function download() {
    const grant = await issue({ actor, record, userToken: 'user-token', machineToken: 'machine-token' });
    return grant && access.delegated(grant, 'download', file);
  }
  result = Response.json(decision, signed);
  assert.deepEqual(await download(), { status: 'ok', value: '受限正文' });
  const [first] = requests;
  assert.equal(first.url, 'https://iam.test/authorization/v1/decisions');
  assert.equal(first.redirect, 'error');
  assert.equal(first.headers.get('authorization'), 'Bearer ' + config.credential);
  assert.equal(first.headers.get('X-Nexus-Subject-Proof'), 'machine-token');
  assert.equal(first.headers.get('X-Nexus-Upstream-Proof'), 'user-token');
  assert.equal(first.headers.get('X-Nexus-Record-Id'), record);
  assert.deepEqual(await first.json(), {
    schemaVersion: '1.0', application: 'File', api: 'Attachment.Download', operation: 'Attachment.Read',
    revision: 'r1', stage: 'service', mode: 'delegated', capabilities: ['comparison'],
  });
  permitted = false;
  result = Response.json(decision, signed);
  assert.deepEqual(await download(), { status: 'denied' });
  permitted = true;
  result = new Response(null, { status: 403 });
  assert.equal(await download(), null);
  assert.equal(requests.length, 3);
  for (result of [
    new Response('机密', { status: 503 }), Response.json(decision),
    ...[{ purpose: 'Other' }, { branches: [] }, { bindings: { ...plan.bindings, record: plan.bindings.actor } },
        { bindings: { ...plan.bindings, actor: plan.bindings.record } }]
      .map(change => Response.json({ ...decision, plans: [{ ...plan, ...change }] }, signed)),
  ]) await assert.rejects(download(), { message: 'IAM unavailable' });
});
