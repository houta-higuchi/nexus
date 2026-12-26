import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

test('API 管理可检索共享入口，批量停用遇到冲突后先比较再重新读取', async (t) => {
  const page = await openPage(t);
  await page.route('**/bff/user', (route) => route.fulfill({ json: {
    id: '1', username: 'Tester', realName: 'Tester', roles: [],
    permissions: ['IAM.Access', 'IAM.Applications', 'IAM.Roles'],
  } }));
  await page.route('**/bff/activity', (route) => route.fulfill({ status: 204 }));
  const api = {
    code: 'IAM.Role.Get', name: '角色详情', group: '目录', description: '角色标识',
    operation: 'IAM.Role.Get', subjects: ['user'], mode: 'feature', enabled: true,
    routes: [{ method: 'GET', path: '/api/iam/roles/{id}', parameterTypes: { id: 'uuid' } }],
    linkedFeatures: { operator: 'or', children: ['Team.View', 'Directory.View'] },
  };
  const state = {
    revision: 'r1', moduleVersion: '1.0.0',
    apis: [api, { ...api, code: 'Team.Get', name: '团队详情' },
      { ...api, code: 'Other.Get', group: '其他', name: '其他详情' }],
    roles: { 'IAM.Role.Get': ['Reader'] },
    features: { 'Team.View': '查看团队', 'Directory.View': '查看名录' },
    declaredSubjects: { 'IAM.Role.Get': ['user', 'service'], 'Team.Get': ['user'] },
  };
  const writes = [];
  await page.route('**/api/iam/applications/IAM/modules/Directory/manifest/*', async (route) => {
    const req = route.request();
    if (req.url().endsWith('/apis')) return route.fulfill({ json: state });
    writes.push(req.postDataJSON());
    assert.ok(req.url().endsWith('/overrides'));
    assert.equal(req.method(), 'PUT');
    if (writes.length === 1) {
      state.revision = 'r2';
      api.linkedFeatures = 'Directory.View';
      return route.fulfill({ status: 409, json: { code: 'Nexus.Iam:ConcurrencyConflict', message: '版本已变更' } });
    }
    state.revision = 'r3';
    api.enabled = false;
    return route.fulfill({ json: { revision: 'r3', moduleVersion: '1.0.0' } });
  });
  await page.goto('/#/apis', { waitUntil: 'domcontentloaded' });
  const app = page.getByPlaceholder('应用编码');
  await app.or(page.getByText('哎呀！未找到页面')).first().waitFor({ timeout: 120000 });
  assert.equal(await app.count(), 1);
  await app.fill('IAM');
  await page.getByPlaceholder('模块编码').fill('Directory');
  await page.getByPlaceholder('分组').fill('目录');
  await page.getByRole('button', { name: '查询接口' }).click();
  const row = page.getByRole('row').filter({ hasText: 'IAM.Role.Get' });
  await row.waitFor();
  assert.equal(await page.getByText('其他详情').count(), 0);
  assert.match(await row.innerText(), /Reader/);
  assert.match(await row.innerText(), /角色标识/);
  assert.match(await row.innerText(), /uuid/);
  assert.match(await row.innerText(), /Team.View 或 Directory.View/);
  const save = page.getByRole('button', { name: '确认修改' });
  async function disableBoth() {
    await row.getByRole('checkbox').check();
    await page.getByRole('row').filter({ hasText: 'Team.Get' }).getByRole('checkbox').check();
    await page.getByRole('button', { name: '批量修改' }).click();
    await page.getByText('停用入口', { exact: true }).click();
    await save.click();
  }
  await disableBoth();
  await page.getByText('版本已变更').waitFor();
  await page.getByText(/r1 → r2/).waitFor();
  await page.getByText(/Team.View 或 Directory.View.*→.*Directory.View/).waitFor();
  assert.deepEqual(writes, [{ revision: 'r1', codes: ['IAM.Role.Get', 'Team.Get'], disabled: true }]);
  await page.getByRole('button', { name: '重新读取并放弃修改' }).click();
  await page.getByText(/当前目录 r2/).waitFor();
  await disableBoth();
  await page.getByText(/当前目录 r3/).waitFor();
  assert.match(await row.innerText(), /已停用/);
  assert.equal(writes.length, 2);
  assert.equal(writes[1].revision, 'r2');
});
