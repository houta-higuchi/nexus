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
    if (requests.length > 1) return new Response(null, { status: 403 });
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
