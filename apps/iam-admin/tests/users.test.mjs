import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

const user = {
  id: '00000000-0000-0000-0000-000000000042',
  userName: 'alex',
  name: 'Alex',
  email: 'alex@example.org',
  phoneNumber: '13000000000',
  creationTime: '2026-01-01T00:00:00Z',
  lastLoginTime: null,
  lastModificationTime: null,
  isActive: true,
  isLocked: true,
  roles: ['Reader'],
};

async function openUsers(t, target = user) {
  const page = await openPage(t);
  const writes = [];
  const queries = [];
  await page.route('**/bff/user', (route) => route.fulfill({ json: {
    id: '1', username: 'Tester', realName: 'Tester', roles: [],
    permissions: ['IAM.Access', 'IAM.Users', 'IAM.Roles'],
  } }));
  await page.route('**/bff/activity', (route) => route.fulfill({ status: 204 }));
  await page.route('**/api/iam/users**', (route) => {
    const req = route.request();
    const url = new URL(req.url());
    if (req.method() === 'GET' && url.pathname === '/api/iam/users') {
      queries.push(Object.fromEntries(url.searchParams));
      return route.fulfill({ json: { items: [target], total: 1 } });
    }
    writes.push([req.method(), url.pathname, req.postDataJSON()]);
    return route.fulfill({ status: 204 });
  });
  await page.goto('/#/users', { waitUntil: 'domcontentloaded' });
  const row = page.getByRole('row').filter({ hasText: 'alex' });
  await row.waitFor({ timeout: 120_000 });
  return { page, row, queries, writes };
}

test('用户管理按用户名查询，新增、编辑和重置密码各自提交指定字段', async (t) => {
  const { page, row, queries, writes } = await openUsers(t);
  const search = page.getByPlaceholder('按用户名搜索');
  await search.fill('alex');
  await Promise.all([
    page.waitForResponse('**/api/iam/users?*'),
    search.press('Enter'),
  ]);
  assert.deepEqual(queries, [
    { page: '1', pageSize: '20', userName: '' },
    { page: '1', pageSize: '20', userName: 'alex' },
  ]);

  const dialog = page.getByRole('dialog');
  await page.getByRole('button', { name: '新增用户' }).click();
  await dialog.getByLabel('用户名').fill('brian');
  await dialog.getByLabel('姓名').fill('Brian');
  await dialog.getByLabel('初始密码').fill('initial-password');
  await dialog.getByRole('button', { name: /保\s*存/ }).click();
  await dialog.waitFor({ state: 'hidden' });

  await row.getByRole('button', { name: /编\s*辑/ }).click();
  await dialog.getByLabel('姓名').fill('Alex Chen');
  await dialog.getByRole('button', { name: /保\s*存/ }).click();
  await dialog.waitFor({ state: 'hidden' });

  await row.getByRole('button', { name: '重置密码' }).click();
  await dialog.getByPlaceholder(/临时密码/).fill('temporary-password');
  await dialog.getByRole('button', { name: /^重\s*置$/ }).click();
  await dialog.waitFor({ state: 'hidden' });

  assert.deepEqual(writes, [
    ['POST', '/api/iam/users', {
      userName: 'brian', name: 'Brian', email: '', phoneNumber: '', password: 'initial-password',
    }],
    ['PUT', `/api/iam/users/${user.id}`, {
      userName: 'alex', name: 'Alex Chen', email: 'alex@example.org', phoneNumber: '13000000000',
    }],
    ['PUT', `/api/iam/users/${user.id}/password`, { password: 'temporary-password' }],
  ]);
});

test('读取角色被拒时不提交，重试后按目标用户分配角色', async (t) => {
  const { page, row, writes } = await openUsers(t);
  const reads = [];
  await page.route('**/api/iam/roles**', (route) => {
    const request = route.request();
    reads.push([request.method(), new URL(request.url()).search]);
    return reads.length === 1
      ? route.fulfill({ status: 403 })
      : route.fulfill({ json: [{ name: 'Reader' }, { name: 'Editor' }] });
  });

  const assign = row.getByRole('button', { name: '分配角色' });
  await assign.click();
  await page.getByText('无权执行该操作').waitFor();
  assert.deepEqual(writes, []);
  await assign.click();
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('combobox').click();
  await page.getByTitle('Editor', { exact: true }).click();
  await dialog.getByText('分配角色 · alex').click();
  await dialog.getByRole('button', { name: /保\s*存/ }).click();
  await dialog.waitFor({ state: 'hidden' });

  assert.deepEqual(reads, [['GET', '?page=1'], ['GET', '?page=1']]);
  assert.deepEqual(writes, [
    ['PUT', `/api/iam/users/${user.id}/roles`, { roles: ['Reader', 'Editor'] }],
  ]);
});

test('启停、解锁、强制下线和软删除确认后只作用于选中用户', async (t) => {
  const target = { ...user };
  const { page, row, writes } = await openUsers(t, target);

  async function confirm(action, prompt) {
    await row.getByRole('button', { name: action }).click();
    await page.getByText(prompt).waitFor();
    await Promise.all([
      page.waitForResponse('**/api/iam/users?*'),
      page.getByRole('button', { name: /^确\s*定$/ }).click(),
    ]);
    await page.getByRole('button', { name: /确\s*定/ }).waitFor({ state: 'hidden' });
  }

  target.isActive = false;
  await confirm(/停\s*用/, '停用并退出所有设备？');
  target.isActive = true;
  await confirm(/启\s*用/, '重新启用此用户？');
  target.isLocked = false;
  await confirm(/解\s*锁/, '解除登录锁定？');
  await confirm('强制下线', '强制 alex 的所有设备下线？');
  await confirm(/删\s*除/, '删除此用户并退出所有设备？');

  const path = `/api/iam/users/${user.id}`;
  assert.deepEqual(writes, [
    ['PUT', `${path}/active`, { isActive: false }],
    ['PUT', `${path}/active`, { isActive: true }],
    ['PUT', `${path}/unlock`, {}],
    ['POST', `${path}/force-logout`, null],
    ['DELETE', path, null],
  ]);
});
