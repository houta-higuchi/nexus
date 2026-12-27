import { test } from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { registerFileJobVerification } from '@nexus/ai-api';
import fastify from 'fastify';

test('verification rejects mixed identities and unknown proof without consulting the task', async () => {
  const api = fastify({ trustProxy: true });
  const url = '/internal/ai/file-tasks/' + randomUUID() + '/verify';
  registerFileJobVerification(api, { authority: 'https://iam.test/', revision: 'r2',
    clientId: 'iam-verify', credential: 'c'.repeat(64) }, async () => assert.fail(),
    async () => new Response(null, { status: 401 }));
  for (const extra of [{ cookie: 'user' }, {}, { 'x-nexus-task-id': randomUUID() }]) {
    const response = await api.inject({ method: 'POST', url, payload: {},
      headers: { authorization: 'Bearer other', 'x-forwarded-proto': 'https', ...extra } });
    assert.ok(response.statusCode >= 400);
    assert.equal(response.headers['cache-control'], 'no-store');
  }
  await api.close();
});

test('任务核对严格验证机器决策和错误响应，歧义或依赖故障不得判成用户撤权', async t => {
  const api = fastify({ trustProxy: true });
  t.after(() => api.close());
  const url = '/internal/ai/file-tasks/' + randomUUID() + '/verify';
  const clientId = 'iam-verify';
  const subjectId = randomUUID();
  const operation = 'FileQa.VerifyTask';
  const assignment = { roleId: randomUUID(), sourceId: 'source', source: 'machine', organizationId: null,
    feature: 'Assistant.FileQa.VerifyTask', resource: 'QaTask', action: 'Read', purpose: 'verify',
    boundary: 'global', mandatory: { type: 'all' }, fields: {} };
  const ok = { schemaVersion: '1.0', stage: 'service', mode: 'machine', decisionId: 'd', snapshot: 's',
    entry: { application: 'Assistant', revision: 'r2', api: operation, operation },
    subject: { subjectId, kind: 'service', clientId, assignments: [assignment] } };
  const token = 'test.' + Buffer.from(JSON.stringify({ sub: 'machine:' + subjectId, machine_client: clientId })).toString('base64url') + '.test';
  let decision;
  let verified = 0;
  registerFileJobVerification(api, { authority: 'https://iam.test/', revision: 'r2', clientId, credential: 'c'.repeat(64) },
    async () => { verified++; return true; }, async () => decision);
  async function check(response, expected) {
    decision = response;
    const result = await api.inject({ method: 'POST', url, payload: {},
      headers: { authorization: 'Bearer ' + token, 'x-forwarded-proto': 'https' } });
    assert.equal(result.statusCode, expected);
    assert.equal(verified, 1);
  }
  await check(Response.json(ok), 204);
  for (const [status, code, expected] of [[401, 'Caller', 503], [401, 'Subject', 401],
    [403, 'Operation', 403], [409, 'Revision', 503]]) {
    await check(Response.json({ code, correlationId: 'id' }, { status }), expected);
  }
  await check(new Response(null, { status: 401 }), 503);
  await check(new Response('{"snapshot":"other",' + JSON.stringify(ok).slice(1),
    { headers: { 'content-type': 'application/json' } }), 503);
  await check(Response.json({ ...ok, decisionId: 42 }), 503);
  await check(Response.json({ ...ok, snapshot: {} }), 503);
  for (const extra of [{ sourceId: true }, { roleId: '00000000-0000-0000-0000-000000000000' }])
    await check(Response.json({ ...ok, subject: { ...ok.subject, assignments: [{ ...assignment, ...extra }] } }), 503);
});
