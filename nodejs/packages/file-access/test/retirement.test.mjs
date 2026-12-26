import test from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { retirementAuthority } from '@nexus/file-access';

test('清理专机不接受其他租户、复用的凭据或无效的 File 版本', async () => {
  const settings = {
    issuer: 'https://iam.test', origin: 'https://file.test', authority: 'https://authority.test',
    clientId: 'cleanup', secret: randomUUID(), tenant: 'factory', revision: 'r2',
    data: randomUUID(), admission: randomUUID(),
  };
  let sent = false;
  const authority = retirementAuthority(settings, async () => { sent = true; throw Error(); });
  await assert.rejects(authority.authorize(randomUUID(), 'unknown', AbortSignal.timeout(5000)));
  await assert.rejects(authority.check({ fileId: randomUUID(), versionId: '' }, AbortSignal.timeout(5000)));
  assert.throws(() => retirementAuthority({ ...settings, admission: settings.data }));
  assert.equal(sent, false);
});

test('File 拒绝、不可用、404 和冲突字段都不能作永久删除凭据', async () => {
  const settings = {
    issuer: 'https://iam.test', origin: 'https://file.test', authority: 'https://authority.test',
    clientId: 'cleanup', secret: randomUUID(), tenant: 'factory', revision: 'r2',
    data: randomUUID(), admission: randomUUID(),
  };
  const item = { fileId: randomUUID(), versionId: randomUUID() };
  for (const status of [401, 403, 404, 503, 200]) {
    const authority = retirementAuthority(settings, async request => {
      if (request.url === 'https://iam.test/connect/token')
        return Response.json({ access_token: 'test', token_type: 'Bearer' });
      const payload = JSON.stringify({ ...item, retired: true });
      return new Response(status === 200 ? payload.replace('{', '{"retired":false,') : payload,
        { status, headers: { 'content-type': 'application/json' } });
    });
    await assert.rejects(authority.check(item, AbortSignal.timeout(5000)));
  }
});
