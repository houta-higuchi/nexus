import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

async function openApiPage(t) {
  const page = await openPage(t);
  await page.route('/test-api', (route) => route.fulfill({ contentType: 'text/html', body: '<html></html>' }));
  await page.goto('/test-api');
  return page;
}

test('同一份表单数据用于新增、编辑和重置密码时，各请求只发送允许的字段', async (t) => {
  const page = await openApiPage(t);
  const writes = [];
  await page.route('**/api/iam/**', (route) => {
    const request = route.request();
    writes.push([request.method(), new URL(request.url()).pathname, request.postDataJSON()]);
    return route.fulfill({ status: 204 });
  });

  const profile = { userName: 'alex', name: 'Alex', email: 'alex@example.org', phoneNumber: '12345678' };
  const password = 'temporary-password';
  await page.evaluate(async (values) => {
    const api = await import('/src/api/user/index.ts');
    await api.createUser(values);
    await api.updateUser('42', values);
    await api.resetUserPassword('42', values);
  }, { ...profile, password, id: '9', roles: ['Admin'], isActive: false });

  assert.deepEqual(writes, [
    ['POST', '/api/iam/users', { ...profile, password }],
    ['PUT', '/api/iam/users/42', profile],
    ['PUT', '/api/iam/users/42/password', { password }],
  ]);
});

test('角色查询合法空列表返回空数组，下一页加载失败则拒绝整个结果', async (t) => {
  const page = await openApiPage(t);
  const load = () => page.evaluate(async () => {
    const { getRoleNames } = await import('/src/api/user/index.ts');
    return getRoleNames();
  });
  await page.route('**/api/iam/roles?page=1', (route) => route.fulfill({ json: [] }));
  assert.deepEqual(await load(), []);

  const roles = Array.from({ length: 50 }, (_, i) => ({ name: `Role${i}` }));
  await page.route('**/api/iam/roles?page=1', (route) => route.fulfill({ json: roles }));
  await page.route('**/api/iam/roles?page=2', (route) => route.fulfill({ status: 403 }));
  await assert.rejects(load(), /无权执行该操作/);
});
