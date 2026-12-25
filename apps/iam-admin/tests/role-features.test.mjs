import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

test('角色业务功能显示共享入口和强制条件，冲突时保留选择，按功能保存用途范围和版本', async (t) => {
  const page = await openPage(t);
  const role = { id: '00000000-0000-0000-0000-000000000042', name: 'Reader', permissions: ['IAM.Access'] };
  await page.route('**/bff/user', (route) => route.fulfill({ json: {
    id: '1', username: 'Tester', realName: 'Tester', roles: [], permissions: ['IAM.Access', 'IAM.Roles'],
  } }));
  await page.route('**/bff/activity', (route) => route.fulfill({ status: 204 }));
  await page.route('**/api/iam/roles?*', (route) => route.fulfill({ json: [role] }));
  await page.route('**/api/iam/roles/permissions?*', (route) => route.fulfill({ json: ['IAM.Access', 'IAM.Roles'] }));
  const field = 'A/People/Staff/Read/List/phone';
  const edit = 'A/People/Staff/Edit/Save';
  const download = 'Download/People.Export/Staff/Export/Download';
  const writes = [];
  /** @satisfies {import('../src/api/role-features').RoleFeatures} */
  const state = {
    revision: 'r1.0', features: ['A', 'Download'], machineSubjects: [],
    available: { A: '查看团队', Download: '导出名录', B: '查看名录', C: '复核' },
    contributions: { 'A/People/Staff/Read/List': 'A', 'B/Team/Staff/Read/Detail': 'B', [edit]: 'A', [download]: 'Download' },
    scopes: { 'A/People/Staff/Read/List': 'self', [edit]: 'organization', [download]: 'organization' },
    exports: [download + '/phone'], exportOptions: [download + '/phone', download + '/email'],
    queries: [field + '/sort'], queryOptions: [field + '/filter', field + '/sort', field + '/aggregate'],
    writes: [edit + '/phone'], writeOptions: [edit + '/phone', edit + '/email'],
    reads: { 'A/People/Staff/Read/List/phone': 'masked' },
    readOptions: {
      'A/People/Staff/Read/List/phone': ['hidden', 'masked', 'plain'],
      'B/Team/Staff/Read/Detail/cost': ['hidden', 'plain'],
    },
    apis: [
      { code: 'IAM.Role.Get', name: '角色详情', enabled: true, permissions: [],
        linkedFeatures: { operator: 'or', children: ['A', 'B'] } },
      { code: 'IAM.User.AssignRoles', name: '分配用户角色', enabled: true,
        linkedFeatures: 'B', requiredFeatures: 'C', permissions: ['IAM.Users', 'IAM.Roles'] },
    ],
  };
  await page.route('**/api/iam/roles/*/features/IAM', (route) => {
    if (route.request().method() === 'GET') return route.fulfill({ json: state });
    writes.push(route.request().postDataJSON());
    return route.fulfill(writes.length === 1 ? { status: 409, json: { message: '版本已过期' } } : { status: 204 });
  });
  await page.goto('/#/roles', { waitUntil: 'domcontentloaded' });
  const row = page.getByRole('row').filter({ hasText: role.name });
  await row.waitFor({ timeout: 120_000 });
  const open = row.getByRole('button', { name: '业务功能' });
  assert.equal(await open.count(), 1);
  await open.click();
  const dialog = page.getByRole('dialog');
  const checked = dialog.getByRole('checkbox', { name: /查看团队/ });
  await checked.waitFor();
  assert.ok(await checked.isChecked());
  await dialog.getByText(/查看名录/).first().click();
  await dialog.getByText(/角色详情/).waitFor();
  const summary = await dialog.innerText();
  assert.match(summary, /A 或 B/);
  assert.match(summary, /强制.*C/);
  assert.match(summary, /IAM.Users 且 IAM.Roles/);
  assert.match(summary, /本人/);
  assert.match(summary, /Team · Staff · Read · Detail/);
  await dialog.locator('.ant-select').nth(1).click();
  await page.getByText('授权组织及子树', { exact: true }).last().click();
  assert.match(summary, /脱敏/);
  const phone = dialog.getByRole('checkbox', { name: /Staff · Edit · Save · phone/ });
  assert.equal(await phone.count(), 1);
  assert.ok(await phone.isChecked());
  await dialog.getByRole('checkbox', { name: /Staff · Edit · Save · email/ }).click();
  assert.ok(await dialog.getByRole('checkbox', { name: /导出名录/ }).isChecked());
  const exported = dialog.getByRole('checkbox', { name: /Staff · Export · Download · phone/ });
  assert.equal(await exported.count(), 1);
  assert.ok(await exported.isChecked());
  await dialog.getByRole('checkbox', { name: /Staff · Export · Download · email/ }).click();
  await dialog.locator('.ant-select').nth(5).click();
  await page.getByText('明文', { exact: true }).last().click();
  const sorting = dialog.getByRole('checkbox', { name: /排序 · A · People · Staff · Read · List · phone/ });
  assert.equal(await sorting.count(), 1);
  assert.ok(await sorting.isChecked());
  await sorting.click();
  await dialog.getByRole('checkbox', { name: /筛选 · A · People · Staff · Read · List · phone/ }).click();
  await dialog.getByRole('checkbox', { name: /分组统计 · A · People · Staff · Read · List · phone/ }).click();
  const save = dialog.getByRole('button', { name: /保\s*存/ });
  const service = dialog.getByRole('checkbox', { name: '内部服务' });
  assert.equal(await service.count(), 1);
  await service.click();
  await save.click();
  await dialog.getByText(/机器角色不能使用/).waitFor();
  assert.equal(writes.length, 0);
  await dialog.locator('.ant-select').first().click();
  await page.getByText('授权组织', { exact: true }).last().click();
  await save.click();
  await dialog.getByText(/版本已过期/).waitFor();
  assert.ok(await dialog.getByRole('checkbox', { name: /查看名录/ }).isChecked());
  await save.click();
  await dialog.waitFor({ state: 'hidden' });
  const expected = { revision: 'r1.0', features: ['A', 'Download', 'B'],
    exports: [download + '/phone', download + '/email'],
    queries: [field + '/filter', field + '/aggregate'],
    reads: { 'A/People/Staff/Read/List/phone': 'masked', 'B/Team/Staff/Read/Detail/cost': 'plain' },
    writes: [edit + '/phone', edit + '/email'],
    machineSubjects: ['service'], scopes: { [download]: 'organization', [edit]: 'organization', 'A/People/Staff/Read/List': 'organization', 'B/Team/Staff/Read/Detail': 'subtree' } };
  assert.deepEqual(writes, [expected, expected]);
});

test('角色页新建嵌套共享条件组，第二个角色按名称复用，编辑时带回策略版本', async (t) => {
  const page = await openPage(t);
  const roles = ['主管', '员工'].map((name, i) => ({ name, id: String(i + 1), permissions: [] }));
  const key = 'Browse/IAM.Product.List/Product/Read/List';
  const scope = 'policy:工厂规则';
  const condition = { type: 'and', children: [
    { type: 'comparison', field: 'organization', operator: 'eq', binding: 'assignment' },
    { type: 'or', children: [
      { type: 'comparison', field: 'owner', operator: 'eq', binding: 'currentUser' },
      { type: 'comparison', field: 'organization', operator: 'eq', binding: 'primary' },
    ] },
  ] };
  await page.route('**/bff/user', route => route.fulfill({ json: {
    id: '1', username: 'Tester', realName: 'Tester', roles: [], permissions: ['IAM.Access', 'IAM.Roles'],
  } }));
  await page.route('**/bff/activity', route => route.fulfill({ status: 204 }));
  await page.route('**/api/iam/roles?*', route => route.fulfill({ json: roles }));
  await page.route('**/api/iam/roles/permissions?*', route => route.fulfill({ json: ['IAM.Access'] }));
  const writes = [];
  await page.route('**/api/iam/roles/*/features/IAM', route => {
    if (route.request().method() === 'GET') return route.fulfill({ json: {
      revision: 'r1.0', features: ['Browse'], machineSubjects: [], available: { Browse: '查看商品' }, apis: [],
      contributions: { [key]: 'Browse' }, scopes: writes.length === 2 ? { [key]: scope } : {},
      policies: writes.length ? [{ name: '工厂规则', version: 1, condition }] : [],
    } });
    writes.push(route.request().postDataJSON());
    return route.fulfill({ status: 204 });
  });
  await page.goto('/#/roles', { waitUntil: 'domcontentloaded' });
  const dialog = page.getByRole('dialog');
  const open = async (name) => {
    await page.getByRole('row').filter({ hasText: name }).getByText('业务功能').click({ timeout: 120_000 });
    await dialog.getByText('查看商品（Browse）').waitFor();
  };
  const save = async () => {
    await dialog.getByRole('button', { name: /保\s*存/ }).click();
    await dialog.waitFor({ state: 'hidden' });
  };
  const selectScope = async (name) => {
    await dialog.locator('.ant-select').first().click();
    await page.getByText(name, { exact: true }).last().click();
  };
  await open('主管');
  const editor = dialog.getByLabel('编辑共享策略');
  assert.equal(await editor.count(), 1);
  await editor.selectOption({ label: '新建共享策略' });
  await dialog.getByLabel('策略名称').fill('工厂规则');
  await dialog.getByLabel('比较条件').first().selectOption({ label: '归属为授权组织' });
  await dialog.getByText('添加子组').first().click();
  await dialog.getByLabel('组合方式').last().selectOption('or');
  await dialog.getByText('添加条件', { exact: true }).last().click();
  await dialog.getByLabel('比较条件').last().selectOption({ label: '归属为主组织' });
  await selectScope('本次新建的策略');
  await save();
  assert.deepEqual(writes[0].policy, { name: '工厂规则', version: 0, condition });
  assert.deepEqual(writes[0].scopes, { [key]: scope });
  await open('员工');
  await selectScope('共享 · 工厂规则');
  await save();
  assert.equal(writes[1].policy, undefined);
  assert.deepEqual(writes[1].scopes, { [key]: scope });
  await open('主管');
  await editor.selectOption({ label: '修改 · 工厂规则' });
  await dialog.getByLabel('组合方式').last().selectOption('and');
  await save();
  assert.equal(writes[2].policy.version, 1);
  assert.equal(writes[2].policy.condition.children[1].type, 'and');
});

test('角色共享策略分页查找项目并只提交项目引用和成员条件', async t => {
  const page = await openPage(t);
  const key = 'Browse/IAM.Product.List/Product/Read/List';
  const code = '93f7732e-8904-4235-ba04-6019728ff534';
  const writes = [];
  const requests = [];
  await page.route('**/bff/user', route => route.fulfill({ json: {
    id: '1', username: 'Tester', realName: 'Tester', roles: [], permissions: ['IAM.Access', 'IAM.Roles'],
  } }));
  await page.route('**/bff/activity', route => route.fulfill({ status: 204 }));
  await page.route('**/api/iam/roles?*', route =>
    route.fulfill({ json: [{ id: '1', name: '主管', permissions: [] }] }));
  await page.route('**/api/iam/roles/permissions?*', route => route.fulfill({ json: ['IAM.Access'] }));
  await page.route('**/api/iam/roles/*/features/IAM', route => {
    if (route.request().method() === 'GET') return route.fulfill({ json: {
      revision: 'r1', available: { Browse: '查看商品' }, features: ['Browse'], apis: [],
      contributions: { [key]: 'Browse' }, businessOptions: { [key]: ['projectMember', 'projectId', 'organizationId'] },
    } });
    writes.push(route.request().postDataJSON());
    return route.fulfill({ status: 204 });
  });
  await page.route('**/api/iam/roles/*/features/IAM/options', route => {
    const input = route.request().postDataJSON();
    requests.push(input);
    return route.fulfill({ json: input.cursor ? { items: [{ code, name: '生产二' }] } : {
      items: [{ code: 'c54fa2fa-3985-4308-a425-4e995af54821', name: '生产一' }], nextCursor: 'page2',
    } });
  });
  await page.goto('/#/roles', { waitUntil: 'domcontentloaded' });
  await page.getByRole('row').filter({ hasText: '主管' }).getByText('业务功能').click({ timeout: 120_000 });
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('编辑共享策略').selectOption('new');
  await dialog.getByLabel('策略名称').fill('生产');
  await dialog.getByLabel('比较条件').first().selectOption({ label: '本人参与项目' });
  await dialog.getByText('添加条件', { exact: true }).click();
  await dialog.getByLabel('比较条件').last().selectOption({ label: '指定项目' });
  await dialog.getByLabel('搜索项目').fill('生产');
  await dialog.getByRole('button', { name: '查找' }).click();
  await dialog.getByRole('button', { name: '加载更多' }).click();
  await dialog.getByLabel('选择项目').selectOption({ label: '生产二' });
  await dialog.locator('.ant-select').first().click();
  await page.getByText('本次新建的策略', { exact: true }).last().click();
  await dialog.getByRole('button', { name: /保\s*存/ }).click();
  await dialog.waitFor({ state: 'hidden' });
  assert.deepEqual(requests, [
    { scope: key, field: 'projectId', search: '生产', limit: 20 },
    { scope: key, field: 'projectId', search: '生产', limit: 20, cursor: 'page2' },
  ]);
  assert.deepEqual(writes[0].policy.condition, { type: 'and', children: [
    { type: 'relation', name: 'projectMember' },
    { type: 'comparison', field: 'projectId', operator: 'eq', value: code },
  ] });
});
