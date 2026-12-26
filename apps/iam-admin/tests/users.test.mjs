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

const other = {
  ...user,
  id: '00000000-0000-0000-0000-000000000043',
  userName: 'brian',
  name: 'Brian',
  roles: ['Editor'],
};

function listQuery(page, userName = '') {
  return { page: String(page), pageSize: '20', userName };
}

async function openUsers(t, {
  firstError,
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
  page.on('request', (req) => {
    const url = new URL(req.url());
    if (url.pathname === '/api/iam/users' && req.method() === 'GET') {
      queries.push(Object.fromEntries(url.searchParams));
    } else if (url.pathname.startsWith('/api/iam/users')) {
      writes.push([req.method(), url.pathname, req.postDataJSON()]);
    }
  });
  await page.route('**/api/iam/users**', (route) => {
    if (route.request().method() === 'GET') {
      return route.fulfill({ json: { items, total } });
    }
    return route.fulfill({ status: 204 });
  });
  if (firstError) {
    await page.route('**/api/iam/users?*', (route) =>
      route.fulfill({ status: 503, json: { message: firstError } }), { times: 1 });
  }
  await page.goto('/#/users', { waitUntil: 'domcontentloaded' });
  const row = page.getByRole('row').filter({ hasText: 'alex' });
  const loaded = permissions.includes('IAM.Users') ? row : page.getByText('哎呀！未找到页面');
  await (firstError ? page.getByText(firstError) : loaded).waitFor({ timeout: 120_000 });
  return { page, row, queries, writes };
}

async function openFilteredPage(page, number = 2) {
  const search = page.getByPlaceholder('按用户名搜索');
  await search.fill(' alex ');
  await Promise.all([page.waitForResponse('**/api/iam/users?*'), search.press('Enter')]);
  await search.fill('草稿');
  await page.getByRole('button', { name: String(number), exact: true }).click();
  await page.getByText(`第 ${number} 页`).waitFor();
  return search;
}

test('读取失败的消息为空或只有空白时显示错误并允许重试', async (t) => {
  const { page, row, queries } = await openUsers(t);
  for (const message of ['', '  ']) {
    const read = await pendingRead(page, 'alex');
    await respond(read, { status: 503, json: { message } });
    await row.waitFor({ state: 'hidden' });
    assert.equal(await page.getByText('没有匹配的用户').filter({ visible: true }).count(), 0);
    await page.getByText('用户列表读取失败，请重试。').waitFor({ timeout: 5000 });
    await page.getByRole('button', { name: '重试读取' }).click();
    await row.waitFor();
  }
  assert.deepEqual(queries, [listQuery(1), ...Array(4).fill(listQuery(1, 'alex'))]);
});

test('编辑后原筛选页越界，补读最后有效页并保持查询草稿', async (t) => {
  const { page, row, queries, writes } = await openUsers(t, { total: 21 });
  const search = await openFilteredPage(page);
  await row.getByRole('button', { name: '编辑' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('用户名').fill('charlie');
  await page.route('**/api/iam/users?*', (route) =>
    route.fulfill({ json: { items: [{ ...other, userName: 'alex2' }], total: 20 } }));
  await page.route('**/api/iam/users?*', (route) =>
    route.fulfill({ json: { items: [], total: 20 } }), { times: 1 });
  await dialog.getByRole('button', { name: /保\s*存/ }).click();
  await page.getByText('共 20 条，第 1 页').waitFor();
  assert.deepEqual(queries.slice(3), [listQuery(2, 'alex'), listQuery(1, 'alex')]);
  await page.getByText('alex2', { exact: true }).waitFor();
  assert.equal(await search.inputValue(), '草稿');
  assert.equal(writes.length, 1);
});

test('越界补读失败只重试修正后的目标页', async (t) => {
  const { page, queries } = await openUsers(t, { total: 61 });
  await openFilteredPage(page, 4);
  await page.route('**/api/iam/users?*', (route) =>
    route.fulfill({ status: 503 }), { times: 1 });
  await page.route('**/api/iam/users?*', (route) =>
    route.fulfill({ json: { items: [], total: 21 } }), { times: 1 });
  await page.getByRole('button', { name: '3', exact: true }).click();
  await page.getByRole('button', { name: '重试读取' }).click();
  await page.getByText('共 61 条，第 2 页').waitFor();
  assert.deepEqual(queries.slice(3), [listQuery(3, 'alex'), listQuery(2, 'alex'), listQuery(2, 'alex')]);
});

test('行操作成功后的越界补读未结束，新查询成功即可编辑和新增', async (t) => {
  const { page, row, queries, writes } = await openUsers(t, { total: 21 });
  await openFilteredPage(page);
  await row.getByRole('button', { name: '解锁' }).click();
  const refresh = await holdRequest(page, '**/api/iam/users?*', () =>
    page.getByRole('button', { name: /^确\s*定$/ }).click());
  const correction = await holdRequest(page, '**/api/iam/users?*', () =>
    respond(refresh, { json: { items: [], total: 20 } }));
  const next = await pendingRead(page, 'brian');
  await respond(next, { json: { items: [other], total: 1 } });
  const brian = page.getByRole('row').filter({ hasText: 'brian' });
  await brian.waitFor();
  assert.equal(await brian.getByRole('button', { name: '编辑' }).isEnabled(), true);
  assert.equal(await page.getByRole('button', { name: '新增用户' }).isEnabled(), true);
  await respond(correction, { status: 503 });
  await brian.getByRole('button', { name: '编辑' }).click();
  const userName = page.getByRole('dialog').getByLabel('用户名');
  await userName.waitFor();
  assert.equal(await userName.inputValue(), 'brian');
  assert.equal(await page.getByRole('button', { name: '重试读取' }).count(), 0);
  assert.deepEqual(queries.slice(3), [listQuery(2, 'alex'), listQuery(1, 'alex'), listQuery(1, 'brian')]);
  assert.deepEqual(writes, [['PUT', `/api/iam/users/${user.id}/unlock`, {}]]);
});

test('新增后清空查询，编辑和重置密码各自提交指定字段并刷新筛选页', async (t) => {
  const { page, row, queries, writes } = await openUsers(t, { total: 21 });
  const search = await openFilteredPage(page);
  const cells = await row.getByRole('cell').allInnerTexts();
  assert.deepEqual(cells.slice(5, 7), ['—', '—']);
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
  await page.getByText('共 21 条，第 1 页').waitFor();
  assert.deepEqual(queries, [listQuery(1), listQuery(1, 'alex'), listQuery(2, 'alex'), listQuery(1)]);
  await openFilteredPage(page);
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

  await page.getByText('共 21 条，第 2 页').waitFor();
  assert.deepEqual(queries.slice(4), [
    listQuery(1, 'alex'), listQuery(2, 'alex'), listQuery(2, 'alex'), listQuery(2, 'alex'),
  ]);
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
  const { page, row, queries, writes } = await openUsers(t, { total: 21 });
  await openFilteredPage(page);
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

  assert.deepEqual(queries, [listQuery(1), listQuery(1, 'alex'), listQuery(2, 'alex'), listQuery(2, 'alex')]);
  assert.deepEqual(reads, [['GET', '?page=1'], ['GET', '?page=1']]);
  assert.deepEqual(writes, [
    ['PUT', `/api/iam/users/${user.id}/roles`, { roles: ['Reader', 'Editor'] }],
  ]);
});

test('启停、解锁、强制下线和软删除确认后只作用于选中用户', async (t) => {
  const target = { ...user };
  const { page, row, queries, writes } = await openUsers(t, { items: [target], total: 21 });

  await openFilteredPage(page);
  await row.getByRole('button', { name: /删\s*除/ }).click();
  await page.getByRole('button', { name: /^取\s*消$/ }).click();
  await page.getByText('删除此用户并退出所有设备？').waitFor({ state: 'hidden' });
  assert.deepEqual(writes, []);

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
  await page.getByText('共 21 条，第 1 页').waitFor();

  const second = listQuery(2, 'alex');
  assert.deepEqual(queries, [
    listQuery(1), listQuery(1, 'alex'), second, second, second, second, second, listQuery(1, 'alex'),
  ]);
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
  await page.getByText('共 21 条，第 1 页').waitFor();
  const next = page.getByRole('button', { name: '2', exact: true });
  await query(() => next.click());
  await search.fill(' alex ');
  await query(() => page.getByRole('button', { name: /搜\s*索/ }).click());
  await page.getByText('共 21 条，第 1 页').waitFor();
  await search.fill('brian');
  assert.equal(queries.length, 3);
  await query(() => next.click());
  await page.getByText('共 21 条，第 2 页').waitFor();
  await query(() => search.press('Enter'));
  await query(() => next.click());
  const reset = page.getByRole('button', { name: '重置查询' });
  assert.equal(await reset.count(), 1);
  await query(() => reset.click());
  await page.getByText('共 21 条，第 1 页').waitFor();
  assert.equal(await search.inputValue(), '');
  assert.deepEqual(queries, [
    listQuery(1), listQuery(2), listQuery(1, 'alex'), listQuery(2, 'alex'),
    listQuery(1, 'brian'), listQuery(2, 'brian'), listQuery(1),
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

test('首次读取失败可重试，新搜索替代旧错误，区分空结果与失败', async (t) => {
  const { page, row, queries, writes } = await openUsers(t, { firstError: '用户列表暂不可用' });
  const retry = page.getByRole('button', { name: '重试读取' });
  const empty = page.getByText('没有匹配的用户').filter({ visible: true });
  assert.equal(await empty.count(), 0);
  await retry.click();
  await row.waitFor();
  assert.equal(await page.getByText('用户列表暂不可用').count(), 0);

  const search = page.getByPlaceholder('按用户名搜索');
  await page.route('**/api/iam/users?*', (route) => route.fulfill({ status: 403 }), { times: 1 });
  await search.fill('denied');
  await search.press('Enter');
  await retry.waitFor();
  assert.equal(await row.isVisible(), false);
  assert.equal(await empty.count(), 0);
  assert.equal(await page.getByText('共 1 条，第 1 页').count(), 0);

  await page.route('**/api/iam/users?*', (route) =>
    route.fulfill({ json: { items: [], total: 0 } }), { times: 1 });
  await search.fill('unknown');
  await search.press('Enter');
  await empty.waitFor();
  await page.getByText('共 0 条，第 1 页').waitFor();
  assert.equal(await retry.count(), 0);
  assert.equal(await page.getByText('无权执行该操作').count(), 0);
  assert.deepEqual(queries, [listQuery(1), listQuery(1), listQuery(1, 'denied'), listQuery(1, 'unknown')]);
  assert.deepEqual(writes, []);
});

test('编辑被拒只提示一次并保留输入，重试成功后刷新失败只重读原筛选页', async (t) => {
  const { page, row, queries, writes } = await openUsers(t, { total: 21 });
  const search = await openFilteredPage(page);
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

  await page.route('**/api/iam/users?*', (route) => route.fulfill({ status: 503 }), { times: 1 });
  await save.click();
  await dialog.waitFor({ state: 'hidden' });
  const expected = { page: '2', pageSize: '20', userName: 'alex' };
  await page.getByText(/操作已成功，列表刷新失败/).waitFor();
  assert.equal(await page.getByText(/操作失败/).count(), 0);
  assert.equal(await row.isVisible(), false);
  assert.deepEqual(queries.slice(3), [expected]);
  await page.getByRole('button', { name: '重试读取' }).click();
  await row.waitFor();
  assert.deepEqual(queries.slice(3), [expected, expected]);
  assert.equal(await search.inputValue(), '草稿');
  const edit = ['PUT', `/api/iam/users/${user.id}`, {
    userName: 'alex', name: 'Alex Chen', email: 'alex@example.org', phoneNumber: '13000000000',
  }];
  assert.deepEqual(writes, [edit, edit]);
});

test('没有用户管理权限时直接访问用户路由不展示页面也不查询用户', async (t) => {
  const { page, queries } = await openUsers(t, { permissions: ['IAM.Access', 'IAM.Roles'] });
  assert.equal(await page.getByRole('button', { name: '新增用户' }).count(), 0);
  assert.deepEqual(queries, []);
});

test('无角色管理权限仍展示完整列、角色、状态和本地时间，可横向浏览并编辑', async (t) => {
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

  const headings = page.getByRole('row').filter({ hasText: '最后登录时间' });
  assert.deepEqual(await headings.getByRole('cell').allInnerTexts(), [
    '用户名', '姓名', '状态', '角色', '创建时间', '修改时间', '最后登录时间', '操作',
  ]);
  assert.deepEqual((await row.getByRole('cell').allInnerTexts()).slice(0, 2), ['alex', 'Alex']);
  const edit = row.getByRole('button', { name: '编辑' });
  await edit.click();
  await page.getByRole('dialog').getByLabel('姓名').waitFor();
  assert.equal(await row.isVisible(), true);
});

async function holdRequest(page, pattern, action) {
  const pending = Promise.withResolvers();
  await page.route(pattern, pending.resolve, { times: 1 });
  await Promise.all([page.waitForRequest(pattern), action()]);
  return pending.promise;
}

async function pendingRead(page, value) {
  const search = page.getByPlaceholder('按用户名搜索');
  await search.fill(value);
  return holdRequest(page, '**/api/iam/users?*', () =>
    page.getByRole('button', { name: /搜\s*索/ }).click());
}

async function respond(route, response) {
  await route.fulfill(response);
  await (await route.request().response()).finished();
}

test('乱序读取不提前结束加载，迟到的成功与失败不覆盖新结果或错误', async (t) => {
  const { page, row, queries } = await openUsers(t, { total: 21 });
  const loading = page.getByRole('status').filter({ hasText: '正在加载用户' });
  const retry = page.getByRole('button', { name: '重试读取' });
  const empty = { json: { items: [], total: 0 } };
  const early = await pendingRead(page, 'early');
  const late = await pendingRead(page, 'late');
  const rejected = await pendingRead(page, 'rejected');
  const latest = await pendingRead(page, 'alex');
  await respond(early, empty);
  await loading.waitFor();
  assert.equal(await row.getByRole('button', { name: '编辑' }).isEnabled(), false);
  await respond(latest, { json: { items: [user], total: 21 } });
  await page.getByText('共 21 条，第 1 页').waitFor();
  await page.getByRole('button', { name: '2', exact: true }).click();
  await page.getByText('共 21 条，第 2 页').waitFor();
  await respond(late, empty);
  await respond(rejected, { status: 403 });
  await row.getByRole('button', { name: '编辑' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('姓名').waitFor();
  assert.equal(await page.getByText('共 21 条，第 2 页').isVisible(), true);
  assert.equal(await retry.count(), 0);
  assert.equal(await loading.count(), 0);
  await dialog.getByRole('button', { name: /取\s*消/ }).click();
  await dialog.waitFor({ state: 'hidden' });

  const stale = await pendingRead(page, 'stale');
  const failed = await pendingRead(page, 'failed');
  await respond(failed, { status: 403 });
  await retry.waitFor();
  await respond(stale, { json: { items: [user], total: 21 } });
  await page.getByPlaceholder('按用户名搜索').focus();
  assert.equal(await page.getByText('无权执行该操作').isVisible(), true);
  assert.equal(await row.isVisible(), false);
  assert.deepEqual(queries, [
    listQuery(1), listQuery(1, 'early'), listQuery(1, 'late'), listQuery(1, 'rejected'),
    listQuery(1, 'alex'), listQuery(2, 'alex'), listQuery(1, 'stale'), listQuery(1, 'failed'),
  ]);
});

test('切换用户并重开同一用户，之前的角色请求不能覆盖本次选择', async (t) => {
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

async function confirmDelete(page, row) {
  await row.getByRole('button', { name: /删\s*除/ }).click();
  await page.getByRole('button', { name: /^确\s*定$/ }).click();
}

test('删除首页唯一行只刷新第 1 页', async (t) => {
  const { page, row, queries, writes } = await openUsers(t);
  await page.route('**/api/iam/users?*', (route) =>
    route.fulfill({ json: { items: [], total: 0 } }));
  await confirmDelete(page, row);
  await page.getByText('共 0 条，第 1 页').waitFor();
  assert.deepEqual(writes, [['DELETE', `/api/iam/users/${user.id}`, null]]);
  assert.deepEqual(queries, [listQuery(1), listQuery(1)]);
});

test('删除普通行只刷新当前页，操作目标与剩余用户独立', async (t) => {
  const { page, row, queries, writes } = await openUsers(t, { items: [user, other], total: 22 });
  await page.getByRole('button', { name: '2', exact: true }).click();
  await page.getByText('共 22 条，第 2 页').waitFor();
  await page.route('**/api/iam/users?*', (route) =>
    route.fulfill({ json: { items: [user], total: 21 } }));
  const brian = page.getByRole('row').filter({ hasText: 'brian' });
  await confirmDelete(page, brian);
  await page.getByText('共 21 条，第 2 页').waitFor();
  await brian.waitFor({ state: 'hidden' });
  assert.equal(await row.isVisible(), true);
  assert.deepEqual(writes, [['DELETE', `/api/iam/users/${other.id}`, null]]);
  assert.deepEqual(queries, [listQuery(1), listQuery(2), listQuery(2)]);
});

const deleteScenarios = [
  {
    change: '翻页',
    start: (page) => holdRequest(page, '**/api/iam/users?*', () =>
      page.getByRole('button', { name: '2', exact: true }).click()),
    updated: { ...other, userName: 'alex2' },
    total: 60,
    target: listQuery(2, 'alex'),
  },
  {
    change: '改搜',
    start: (page) => pendingRead(page, 'brian'),
    updated: other,
    total: 1,
    target: listQuery(1, 'brian'),
  },
];

for (const { change, start, updated, total, target } of deleteScenarios) {
  test(`第 4 页删除末行时${change}，按在途目标刷新，迟到的读取不覆盖结果`, async (t) => {
    const { page, row, queries, writes } = await openUsers(t, { total: 61 });
    await openFilteredPage(page, 4);
    const path = `/api/iam/users/${user.id}`;
    const write = await holdRequest(page, '**' + path, () => confirmDelete(page, row));
    const pending = await start(page);

    await page.route('**/api/iam/users?*', (route) =>
      route.fulfill({ json: { items: [updated], total } }));
    await write.fulfill({ status: 204 });
    const summary = page.getByText(`共 ${total} 条，第 ${target.page} 页`);
    await summary.waitFor();
    await respond(pending, { json: { items: [], total: 0 } });
    const refreshed = page.getByRole('row').filter({ hasText: updated.userName });
    await refreshed.getByRole('button', { name: '编辑' }).click();
    const name = page.getByRole('dialog').getByLabel('姓名');
    await name.waitFor();
    assert.equal(await name.inputValue(), 'Brian');
    assert.equal(await summary.isVisible(), true);
    assert.deepEqual(queries, [listQuery(1), listQuery(1, 'alex'), listQuery(4, 'alex'), target, target]);
    assert.deepEqual(writes, [['DELETE', path, null]]);
  });
}

test('临时代理校验起止时间并提交带时区的期限，历史中可以提前撤销指定来源', async (t) => {
  const { page, row } = await openUsers(t, {
    permissions: ['IAM.Access', 'IAM.Users', 'IAM.Roles', 'IAM.Organizations'],
  });
  const member = `**/api/iam/organizations/members/${user.id}`;
  const recorded = [];
  const grants = [];
  await page.route('**/api/iam/organizations?*', route => route.fulfill({
    json: { items: [{ id: 'org', enabled: true, name: '一厂' }], total: 1 },
  }));
  await page.route(member, route => route.fulfill({ json: { version: 3, organizationIds: ['org'] } }));
  await page.route('**/api/iam/roles?*', route => route.fulfill({ json: [{ id: 'role', name: '主管' }] }));
  await page.route(`${member}/roles**`, route => {
    const request = route.request();
    if (request.method() === 'GET') {
      const json = request.url().includes('/history') ? { total: grants.length, items: grants } : grants;
      return route.fulfill({ json });
    }
    recorded.push([request.method(), new URL(request.url()).pathname, request.postDataJSON()]);
    if (request.method() === 'POST') grants.push({
      ...request.postDataJSON(), id: 'grant', source: 'Temporary', grantedBy: 'admin',
      grantedAt: '2026-01-01T00:00:00Z',
    });
    return route.fulfill({ status: 204 });
  });

  await row.getByText('组织角色').click();
  const dialog = page.getByRole('dialog');
  await dialog.getByPlaceholder('分配原因').fill('代理班长');
  await dialog.getByRole('switch').click({ timeout: 5000 });
  for (const [i, value] of ['一厂', '主管'].entries()) {
    const field = dialog.getByRole('combobox').nth(i);
    await field.click();
    await field.fill(value);
    await field.press('Enter');
  }
  const confirm = dialog.getByRole('button', { name: /确\s*认/ });
  const dates = dialog.locator('input[type="datetime-local"]');
  await dates.first().fill('2099-01-03T10:00');
  await dates.last().fill('2099-01-03T09:00');
  await confirm.click();
  await dialog.getByText('结束时间必须晚于开始时间').waitFor();
  assert.equal(recorded.length, 0);
  await dates.last().fill('2099-01-03T11:00');
  await confirm.click();
  await dialog.waitFor({ state: 'hidden' });
  const path = `/api/iam/organizations/members/${user.id}/roles`;
  assert.deepEqual(recorded[0], ['POST', path, {
    organizationId: 'org', roleId: 'role', reason: '代理班长', version: 3,
    startsAt: new Date(2099, 0, 3, 10).toISOString(), endsAt: new Date(2099, 0, 3, 11).toISOString(),
  }]);

  await row.getByText('组织角色').click();
  await dialog.getByText(/待生效/).waitFor();
  await dialog.getByText(/admin/).waitFor();
  await dialog.getByText('撤销分配').click();
  await confirm.click();
  await dialog.waitFor({ state: 'hidden' });
  assert.deepEqual(recorded[1].slice(0, 2), ['DELETE', `${path}/grant`]);
});

test('管理委派分别保存可维护和可代授角色，加载和校验失败时不会覆盖已有配置', async (t) => {
  const { page, row } = await openUsers(t, {
    items: [{ ...user, canDelegate: true }, other],
    permissions: ['IAM.Access', 'IAM.Users', 'IAM.Roles', 'IAM.Applications', 'IAM.Organizations'],
  });
  const input = {
    version: 2, userIds: [other.id], organizationIds: ['org'], roleIds: ['editor'],
    assignableRoleIds: ['operator'], applications: ['File'], policyIds: ['policy'],
    startsAt: null, endsAt: null,
  };
  const submissions = [];
  await page.route('**/api/iam/delegations/policies?*', route =>
    route.fulfill({ json: { items: [{ id: 'policy', name: '工厂规则', application: 'File' }], total: 1 } }));
  await page.route('**/api/iam/applications?*', route =>
    route.fulfill({ json: [{ code: 'File', name: '文件' }] }));
  await page.route('**/api/iam/organizations?*', route =>
    route.fulfill({ json: { items: [{ id: 'org', enabled: true, name: '一厂' }], total: 1 } }));
  await page.route('**/api/iam/roles?*', route => route.fulfill({ json: [
    { id: 'editor', name: '编辑', permissions: [] }, { id: 'operator', name: '操作员', permissions: [] },
  ] }));
  const url = '**/api/iam/delegations/' + user.id;
  await page.route(url, route => {
    if (route.request().method() === 'GET') return route.fulfill({ json: input });
    submissions.push(route.request().postDataJSON());
    return route.fulfill({ status: 204 });
  });
  await page.route(url, route => route.fulfill({ status: 503, json: { message: '读取委派失败' } }), { times: 1 });
  const entry = row.getByText('管理委派');
  assert.equal(await entry.count(), 1);
  await entry.click();
  const dialog = page.getByRole('dialog');
  const confirm = dialog.getByRole('button', { name: /保\s*存/ });
  await dialog.getByText('读取委派失败').waitFor();
  assert.equal(await confirm.isDisabled(), true);
  await dialog.getByRole('button', { name: /取\s*消/ }).click();
  await dialog.waitFor({ state: 'hidden' });
  await entry.click();
  await dialog.getByText('操作员', { exact: true }).first().waitFor();
  const dates = dialog.locator('input[type=datetime-local]');
  await dates.first().fill('2099-01-03T10:00');
  await confirm.click();
  await dialog.getByText(/请同时填写/).waitFor();
  assert.equal(submissions.length, 0);
  await dates.first().fill('');
  await confirm.click();
  await dialog.waitFor({ state: 'hidden' });
  assert.deepEqual(submissions, [input]);
});

test('试点用户的表格、详情和编辑分别按本次授权展示，保存不发送掩码或隐藏字段', async (t) => {
  const record = {
    ...user, phoneNumber: '138****5678', maskedFields: ['phoneNumber'], writableFields: ['name'],
    allowedActions: ['IAM.User.Get', 'IAM.User.Update'],
  };
  delete record.email;
  const hidden = { ...record, ...other, allowedActions: [], writableFields: [], maskedFields: [] };
  delete hidden.email;
  delete hidden.phoneNumber;
  const { page, row, writes } = await openUsers(t, { items: [record, hidden] });
  assert.match(await row.innerText(), /138\*{4}5678/);
  const otherRow = page.getByRole('row').filter({ hasText: 'brian' });
  assert.doesNotMatch(await otherRow.innerText(), /138\*{4}|编辑|详情/);
  let reads = 0;
  await page.route(`**/api/iam/users/${user.id}`, (route) => {
    if (route.request().method() !== 'GET') return route.fallback();
    reads++;
    if (reads === 3) return route.fulfill({ status: 403 });
    return route.fulfill({ json: {
      ...record, name: '本次详情', phoneNumber: reads === 1 ? null : '139****1234',
      allowedActions: ['IAM.User.Update'],
    } });
  });
  const dialog = page.getByRole('dialog');
  await row.getByRole('button', { name: '详情' }).click();
  await dialog.getByText('本次详情').waitFor();
  assert.match(await dialog.innerText(), /手机号.*空值/s);
  assert.doesNotMatch(await dialog.innerText(), /138\*{4}|邮箱/);
  await page.keyboard.press('Escape');
  await dialog.waitFor({ state: 'hidden' });
  await row.getByRole('button', { name: '编辑' }).click();
  const name = dialog.getByLabel('姓名');
  await name.waitFor();
  assert.equal(await name.inputValue(), '本次详情');
  assert.match(await dialog.innerText(), /139\*{4}1234/);
  assert.equal(await dialog.getByRole('textbox').count(), 1);
  await name.fill('只改姓名');
  await dialog.getByRole('button', { name: /保\s*存/ }).click();
  await dialog.waitFor({ state: 'hidden' });
  assert.deepEqual(writes.filter(([method]) => method !== 'GET'),
    [['PUT', `/api/iam/users/${user.id}`, { name: '只改姓名' }]]);
  await row.getByRole('button', { name: '编辑' }).click();
  await dialog.getByText('无权执行该操作').waitFor();
  assert.ok(await dialog.getByRole('button', { name: /保\s*存/ }).isDisabled());
  assert.doesNotMatch(await dialog.innerText(), /139\*{4}|138\*{4}/);
  assert.equal(reads, 3);
});

test('迁移后只展示当次会话有资格的用户操作', async (t) => {
  const { page, row } = await openUsers(t, {
    permissions: ['IAM.Access', 'IAM.Users', 'IAM.Roles', 'IAM.Management.Active', 'IAM.User.Unlock'],
  });
  assert.equal(await row.getByRole('button', { name: /解\s*锁/ }).count(), 1);
  for (const label of ['停用', '重置密码', '强制下线', '删除', '分配角色']) {
    assert.equal(await row.getByRole('button', { name: new RegExp([...label].join('\\s*')) }).count(), 0);
  }
  assert.equal(await page.getByRole('button', { name: '新增用户' }).count(), 0);
});
