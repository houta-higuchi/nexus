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
