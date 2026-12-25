import assert from 'node:assert/strict';
import test from 'node:test';
import { createApp } from '@nexus/ai-api';

async function query(t, body, probe) {
  const app = await createApp(probe);
  t.after(() => app.close());
  await app.listen(0, '127.0.0.1');
  return fetch(new URL('/probe', await app.getUrl()), {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(body),
  });
}

test('最小宿主通过公开 HTTP 返回合成查询结果', async t => {
  const response = await query(t, { code: 'E001' });
  assert.equal(response.status, 200);
  assert.deepEqual(await response.json(), { code: 'E001', limitCelsius: 75 });
});

test('更换装配时相同的 HTTP 调用可取得替代实现的结果', async t => {
  const response = await query(t, { code: 'E001' }, {
    async query({ code }) { return { code, limitCelsius: 85 }; },
  });
  assert.deepEqual(await response.json(), { code: 'E001', limitCelsius: 85 });
});
