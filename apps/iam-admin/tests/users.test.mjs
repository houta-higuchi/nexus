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

async function openUsers(t, {
  items = [user],
  total = items.length,
  permissions = ['IAM.Access', 'IAM.Users', 'IAM.Roles'],
} = {}) {
  const page = await openPage(t);
  const writes = [];
  const queries = [];
  await page.route('**/bff/user', (route) => route.fulfill({ json: {
    id: '1', username: 'Tester', realName: 'Tester', roles: [],
    permissions,
  } }));
  await page.route('**/bff/activity', (route) => route.fulfill({ status: 204 }));
  await page.route('**/api/iam/users**', (route) => {
    const req = route.request();
    const url = new URL(req.url());
    if (req.method() === 'GET' && url.pathname === '/api/iam/users') {
      queries.push(Object.fromEntries(url.searchParams));
      return route.fulfill({ json: { items, total } });
    }
    writes.push([req.method(), url.pathname, req.postDataJSON()]);
    return route.fulfill({ status: 204 });
  });
  await page.goto('/#/users', { waitUntil: 'domcontentloaded' });
  const row = page.getByRole('row').filter({ hasText: 'alex' });
  const loaded = permissions.includes('IAM.Users') ? row : page.getByText('哎呀！未找到页面');
  await loaded.waitFor({ timeout: 120_000 });
  return { page, row, queries, writes };
}

test('用户管理按用户名查询，新增、编辑和重置密码各自提交指定字段', async (t) => {
  const { page, row, queries, writes } = await openUsers(t, { total: 21 });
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

  await Promise.all([
    page.waitForResponse('**/api/iam/users?*'),
    page.getByTitle('2', { exact: true }).click(),
  ]);
  const dialog = page.getByRole('dialog');
  await page.getByRole('button', { name: '新增用户' }).click();
  await dialog.getByText('新增用户', { exact: true }).waitFor();
  await dialog.getByLabel('用户名').fill('brian');
  await dialog.getByLabel('姓名').fill('Brian');
  await dialog.getByLabel('初始密码').fill('initial-password');
  await Promise.all([
    page.waitForResponse('**/api/iam/users?*'),
    dialog.getByRole('button', { name: /保\s*存/ }).click(),
  ]);
  await dialog.waitFor({ state: 'hidden' });

  assert.equal(await search.inputValue(), '');
  assert.deepEqual(queries.slice(2), [
    { page: '2', pageSize: '20', userName: 'alex' },
    { page: '1', pageSize: '20', userName: '' },
  ]);
  await row.getByRole('button', { name: /编\s*辑/ }).click();
  await dialog.getByText('编辑用户', { exact: true }).waitFor();
  await dialog.getByLabel('姓名').fill('Alex Chen');
  await dialog.getByRole('button', { name: /保\s*存/ }).click();
  await dialog.waitFor({ state: 'hidden' });

  await row.getByRole('button', { name: '重置密码' }).click();
  await dialog.getByText('重置密码 · alex').waitFor();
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
  const dialog = page.getByRole('dialog');
  const save = dialog.getByRole('button', { name: /保\s*存/ });
  assert.equal(await save.isDisabled(), true);
  assert.deepEqual(writes, []);
  await dialog.getByRole('button', { name: '重新加载角色' }).click();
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
  const { page, row, queries, writes } = await openUsers(t, { items: [target], total: 21 });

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
  await Promise.all([
    page.waitForResponse('**/api/iam/users?*'),
    page.getByTitle('2', { exact: true }).click(),
  ]);
  await confirm(/删\s*除/, '删除此用户并退出所有设备？');

  assert.deepEqual(queries.slice(-2).map((query) => query.page), ['2', '1']);
  const path = `/api/iam/users/${user.id}`;
  assert.deepEqual(writes, [
    ['PUT', `${path}/active`, { isActive: false }],
    ['PUT', `${path}/active`, { isActive: true }],
    ['PUT', `${path}/unlock`, {}],
    ['POST', `${path}/force-logout`, null],
    ['DELETE', path, null],
  ]);
});

test('分页沿用已提交的用户名，重置仅查询一次并返回首页', async (t) => {
  const { page, queries } = await openUsers(t, { total: 21 });
  const search = page.getByPlaceholder('按用户名搜索');
  async function query(action) {
    await Promise.all([page.waitForResponse('**/api/iam/users?*'), action()]);
  }
  await search.fill(' alex ');
  await query(() => search.press('Enter'));
  await search.fill('brian');
  await query(() => page.getByTitle('2', { exact: true }).click());
  const reset = page.getByRole('button', { name: '重置查询' });
  assert.equal(await reset.count(), 1);
  await query(() => reset.click());
  assert.equal(await search.inputValue(), '');
  assert.deepEqual(queries.map(({ page, userName }) => [page, userName]), [
    ['1', ''], ['1', 'alex'], ['2', 'alex'], ['1', ''],
  ]);
});

test('编辑后新增不沿用资料，字段无效时零写入，回车与双击只保存一次', async (t) => {
  const { page, row, writes } = await openUsers(t);
  const dialog = page.getByRole('dialog');
  const save = dialog.getByRole('button', { name: /保\s*存/ });
  await row.getByRole('button', { name: '编辑' }).click();
  await dialog.getByLabel('姓名').fill('未保存');
  assert.equal(await dialog.getByLabel('初始密码').count(), 0);
  await dialog.getByRole('button', { name: /取\s*消/ }).click();
  await dialog.waitFor({ state: 'hidden' });

  await page.getByRole('button', { name: '新增用户' }).click();
  const password = dialog.getByLabel('初始密码');
  await password.waitFor();
  for (const label of ['用户名', '姓名', '邮箱', '手机号', '初始密码']) {
    assert.equal(await dialog.getByLabel(label).inputValue(), '');
  }
  await save.click();
  await dialog.getByText('请输入姓名', { exact: true }).waitFor();
  await dialog.getByLabel('用户名').fill('brian');
  await dialog.getByLabel('姓名').fill('Brian');
  await password.fill('short');
  await save.click();
  await dialog.getByText('请输入 15 至 128 位密码').waitFor();
  assert.deepEqual(writes, []);
  await password.fill('initial-password');
  await password.press('Enter');
  await save.dblclick();
  await dialog.waitFor({ state: 'hidden' });
  assert.deepEqual(writes, [
    ['POST', '/api/iam/users', {
      userName: 'brian', name: 'Brian', email: '', phoneNumber: '', password: 'initial-password',
    }],
  ]);
});

test('重置密码拒绝无效输入，关闭后清除临时密码和错误，新增密码不串用', async (t) => {
  const { page, row, writes } = await openUsers(t);
  const dialog = page.getByRole('dialog');
  const password = dialog.getByPlaceholder(/临时密码/);
  const reset = row.getByRole('button', { name: '重置密码' });
  const cancel = dialog.getByRole('button', { name: /取\s*消/ });
  await reset.click();
  await password.fill('short');
  await dialog.getByRole('button', { name: /^重\s*置$/ }).click();
  const warning = dialog.getByText('请输入 15 至 128 位密码');
  await warning.waitFor();
  assert.deepEqual(writes, []);
  await password.fill('temporary-password');
  await cancel.click();
  await dialog.waitFor({ state: 'hidden' });

  await page.getByRole('button', { name: '新增用户' }).click();
  const initial = dialog.getByLabel('初始密码');
  assert.equal(await initial.inputValue(), '');
  await initial.fill('initial-password');
  await cancel.click();
  await dialog.waitFor({ state: 'hidden' });

  await reset.click();
  assert.equal(await password.inputValue(), '');
  assert.equal(await warning.count(), 0);
  assert.deepEqual(writes, []);
});

test('编辑被拒只提示一次并保留输入，重试成功后刷新失败只重读原筛选页', async (t) => {
  const { page, row, queries, writes } = await openUsers(t, { total: 21 });
  const search = page.getByPlaceholder('按用户名搜索');
  await search.fill('alex');
  await Promise.all([page.waitForResponse('**/api/iam/users?*'), search.press('Enter')]);
  await search.fill('草稿');
  await Promise.all([
    page.waitForResponse('**/api/iam/users?*'),
    page.getByTitle('2', { exact: true }).click(),
  ]);

  await page.route('**/api/iam/users/' + user.id, (route) => route.fulfill({ status: 403 }), { times: 1 });
  await row.getByRole('button', { name: '编辑' }).click();
  const dialog = page.getByRole('dialog');
  const name = dialog.getByLabel('姓名');
  const save = dialog.getByRole('button', { name: /保\s*存/ });
  await name.fill('Alex Chen');
  await save.click();
  await dialog.getByText('无权执行该操作').waitFor();
  assert.equal(await page.getByText('无权执行该操作').count(), 1);
  assert.equal(await name.inputValue(), 'Alex Chen');
  assert.equal(queries.length, 3);

  const failed = page.waitForRequest('**/api/iam/users?*');
  await page.route('**/api/iam/users?*', (route) => route.fulfill({ status: 503 }), { times: 1 });
  await save.click();
  await dialog.waitFor({ state: 'hidden' });
  const expected = { page: '2', pageSize: '20', userName: 'alex' };
  assert.deepEqual(Object.fromEntries(new URL((await failed).url()).searchParams), expected);
  await page.getByText(/操作已成功，列表刷新失败/).waitFor();
  assert.equal(await page.getByText(/操作失败/).count(), 0);
  await page.getByRole('button', { name: '重试读取' }).click();
  await row.waitFor();
  assert.equal(queries.length, 4);
  assert.deepEqual(queries.at(-1), expected);
  assert.equal(await search.inputValue(), '草稿');
  assert.equal(writes.length, 1);
});

test('没有用户管理权限时直接访问用户路由不展示页面也不查询用户', async (t) => {
  const { page, queries } = await openUsers(t, { permissions: ['IAM.Access', 'IAM.Roles'] });
  assert.equal(await page.getByRole('button', { name: '新增用户' }).count(), 0);
  assert.deepEqual(queries, []);
});

test('无角色管理权限仍展示角色、状态和时间，较早的搜索结果不覆盖新列表', async (t) => {
  const target = {
    ...user, roles: ['Reader', 'Editor'],
    lastLoginTime: '2026-03-01T15:00:00Z',
    lastModificationTime: '2026-02-01T12:00:00Z',
  };
  const { page, row } = await openUsers(t, {
    items: [target], permissions: ['IAM.Access', 'IAM.Users'],
  });
  assert.equal(await row.getByRole('button', { name: '分配角色' }).count(), 0);
  await row.getByText('Reader、Editor').waitFor();
  await row.getByText('已锁定').waitFor();
  await row.getByText('启用', { exact: true }).waitFor();
  const times = await page.evaluate(
    (values) => values.map((value) => new Date(value).toLocaleString()),
    [target.creationTime, target.lastModificationTime, target.lastLoginTime],
  );
  assert.deepEqual((await row.getByRole('cell').allTextContents()).slice(4, 7), times);

  const search = page.getByPlaceholder('按用户名搜索');
  let old;
  await page.route('**/api/iam/users?*', (route) => { old = route; }, { times: 1 });
  await search.fill('old');
  await Promise.all([page.waitForRequest('**/api/iam/users?*'), search.press('Enter')]);
  await search.fill('alex');
  await Promise.all([page.waitForResponse('**/api/iam/users?*'), search.press('Enter')]);
  await old.fulfill({ json: { items: [], total: 0 } });
  await (await old.request().response()).finished();
  await row.getByRole('button', { name: '编辑' }).click();
  await page.getByRole('dialog').getByLabel('姓名').waitFor();
  assert.equal(await row.isVisible(), true);
});

test('切换用户并重开同一用户，之前的角色请求不能覆盖本次选择', async (t) => {
  const other = {
    ...user,
    id: '00000000-0000-0000-0000-000000000043',
    userName: 'brian',
    name: 'Brian',
    roles: ['Editor'],
  };
  const { page, row, writes } = await openUsers(t, { items: [user, other] });
  const brian = page.getByRole('row').filter({ hasText: 'brian' });
  const dialog = page.getByRole('dialog');
  const save = dialog.getByRole('button', { name: /保\s*存/ });
  const pending = [];
  await page.route('**/api/iam/roles**', (route) => {
    if (pending.length < 2) pending.push(route);
    else return route.fulfill({ json: [{ name: 'Editor' }, { name: 'Owner' }] });
  });
  for (const target of [row, brian]) {
    await Promise.all([
      page.waitForRequest('**/api/iam/roles**'),
      target.getByRole('button', { name: '分配角色' }).click(),
    ]);
    await dialog.getByText('正在加载角色…').waitFor();
    assert.equal(await save.isDisabled(), true);
    await dialog.getByRole('button', { name: /取\s*消/ }).click();
    await dialog.waitFor({ state: 'hidden' });
  }
  await brian.getByRole('button', { name: '分配角色' }).click();
  await dialog.getByRole('combobox').click();
  await page.getByTitle('Owner', { exact: true }).click();
  await dialog.getByText('分配角色 · brian').click();

  assert.equal(pending.length, 2);
  for (const old of pending) {
    await old.fulfill({ json: [{ name: 'Reader' }] });
    await (await old.request().response()).finished();
  }
  await save.click();
  await dialog.waitFor({ state: 'hidden' });
  assert.deepEqual(writes, [
    ['PUT', `/api/iam/users/${other.id}/roles`, { roles: ['Editor', 'Owner'] }],
  ]);
});

test('编辑时邮箱和手机号格式错误不写入，允许清空和填写分机号', async (t) => {
  const { page, row, writes } = await openUsers(t);
  await row.getByRole('button', { name: '编辑' }).click();
  const dialog = page.getByRole('dialog');
  const save = dialog.getByRole('button', { name: /保\s*存/ });
  const email = dialog.getByLabel('邮箱');
  const phone = dialog.getByLabel('手机号');
  for (const value of ['invalid', 'alex@NEXUS.INVALID']) {
    await email.fill(value);
    await save.click();
    await dialog.getByText('请输入有效邮箱').waitFor({ timeout: 5000 });
    assert.deepEqual(writes, []);
  }
  await email.fill('');
  await phone.fill('not-a-phone');
  await save.click();
  await dialog.getByText('请输入有效手机号').waitFor();
  assert.deepEqual(writes, []);
  await phone.fill('123-456 ext. 12');
  await save.click();
  await dialog.waitFor({ state: 'hidden' });
  assert.deepEqual(writes, [
    ['PUT', `/api/iam/users/${user.id}`, {
      userName: 'alex', name: 'Alex', email: '', phoneNumber: '123-456 ext. 12',
    }],
  ]);
});

test('删除末行时翻页，写入完成后按在途的目标页刷新，不回退新查询', async (t) => {
  const { page, row, queries } = await openUsers(t, { total: 61 });
  await Promise.all([
    page.waitForResponse('**/api/iam/users?*'),
    page.getByTitle('4', { exact: true }).click(),
  ]);
  const deletion = Promise.withResolvers();
  await page.route('**/api/iam/users/' + user.id, deletion.resolve);
  await row.getByRole('button', { name: /删\s*除/ }).click();
  await page.getByRole('button', { name: /^确\s*定$/ }).click();
  const write = await deletion.promise;

  const loading = Promise.withResolvers();
  await page.route('**/api/iam/users?*', loading.resolve, { times: 1 });
  await page.getByTitle('2', { exact: true }).click();
  const pending = await loading.promise;
  await Promise.all([
    page.waitForResponse('**/api/iam/users?*'),
    write.fulfill({ status: 204 }),
  ]);
  assert.deepEqual(queries.at(-1), { page: '2', pageSize: '20', userName: '' });
  await pending.fulfill({ json: { items: [], total: 0 } });
  await (await pending.request().response()).finished();
  await row.getByRole('button', { name: '编辑' }).click();
  await page.getByRole('dialog').getByLabel('姓名').waitFor();
});
