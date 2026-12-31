import assert from 'node:assert/strict';
import { test } from 'node:test';
import { openPage } from './browser.mjs';

test('机器身份按主体限制角色，创建一次展示密钥，停用清空角色', async (t) => {
  const page = await openPage(t);
  const writes = [];
  const roles = [
    { id: 'one', name: '同步服务', machineSubjects: ['service'] },
    { id: 'two', name: '外部服务', machineSubjects: ['external'] },
  ];
  const entry = { name: '库存任务', clientId: 'sync', kind: 'service', application: 'IAM', enabled: true, roleIds: ['one'] };
  await page.route('**/bff/user', route => route.fulfill({ json: {
    id: '1', username: 'Admin', realName: 'Admin', roles: [], permissions: ['IAM.Access', 'IAM.Roles', 'IAM.Clients'],
  } }));
  await page.route('**/bff/activity', route => route.fulfill({ status: 204 }));
  await page.route('**/api/iam/machines/roles?*', route => route.fulfill({ json: { items: roles, total: roles.length } }));
  await page.route('**/api/iam/machines?*', route => {
    const items = writes.length ? [{ ...entry, ...writes.at(-1), id: 'machine', version: 1 }] : [];
    return route.fulfill({ json: { items, total: items.length } });
  });
  await page.route('**/api/iam/machines', route => {
    writes.push(route.request().postDataJSON());
    return route.fulfill({ json: { secret: 'shown-only-once' } });
  });
  await page.route('**/api/iam/machines/machine', route => {
    writes.push(route.request().postDataJSON());
    return route.fulfill({ status: 204 });
  });
  await page.goto('/#/machines', { waitUntil: 'domcontentloaded' });
  await page.getByRole('button', { name: '新增内部服务' }).click({ timeout: 65_000 });
  const dialog = page.getByRole('dialog');
  await dialog.getByPlaceholder('机器名称').fill(entry.name);
  await dialog.getByPlaceholder('客户端编号').fill('sync');
  await dialog.getByPlaceholder('客户端所属应用编码').fill('IAM');
  const role = dialog.getByRole('checkbox', { name: '同步服务' });
  await role.click();
  assert.equal(await dialog.getByText('外部服务').count(), 0);
  const save = dialog.getByRole('button', { name: /保\s*存/ });
  await save.click();
  await page.getByText('shown-only-once').waitFor();
  assert.deepEqual(writes, [entry]);
  await dialog.getByRole('button', { name: '已保存密钥' }).click();
  await page.getByText('shown-only-once').waitFor({ state: 'detached' });
  await page.getByRole('button', { name: '调整授权' }).click();
  await role.waitFor();
  assert.ok(await role.isChecked());
  await role.click();
  await dialog.getByRole('switch').click();
  await save.click();
  await dialog.waitFor({ state: 'hidden' });
  assert.deepEqual(writes.at(-1), { version: 1, roleIds: [], enabled: false });
});

test('工厂网关与独立设备只能从已启用的工厂中选择归属', async (t) => {
  const page = await openPage(t);
  const writes = [];
  await page.route('**/bff/user', route => route.fulfill({ json: {
    id: '1', username: 'Admin', realName: 'Admin', roles: [],
    permissions: ['IAM.Access', 'IAM.Roles', 'IAM.Clients', 'IAM.Organizations'],
  } }));
  await page.route('**/bff/activity', route => route.fulfill({ status: 204 }));
  await page.route('**/api/iam/machines/roles?*', route => route.fulfill({ json: { items: [
    { id: 'report', name: '检测上报', machineSubjects: ['factoryGateway', 'device'] },
  ], total: 1 } }));
  await page.route('**/api/iam/organizations?*', route => route.fulfill({ json: { items: [
    { id: 'first', name: '一厂', kind: '工厂', enabled: true },
    { id: 'second', name: '已停用工厂', kind: '工厂', enabled: false },
    { id: 'office', name: '办公室', kind: '部门', enabled: true },
  ], total: 3 } }));
  await page.route('**/api/iam/machines?*', route => route.fulfill({ json: { items: [], total: 0 } }));
  await page.route('**/api/iam/machines', route => {
    writes.push(route.request().postDataJSON());
    return route.fulfill({ json: { secret: 'one-time' } });
  });
  await page.goto('/#/machines', { waitUntil: 'domcontentloaded' });
  const dialog = page.getByRole('dialog');
  for (const [kind, name] of [['factoryGateway', '工厂网关'], ['device', '独立设备']]) {
    await page.getByRole('button', { name: '新增' + name }).click({ timeout: 65_000 });
    await dialog.getByPlaceholder('机器名称').fill(name);
    await dialog.getByPlaceholder('客户端编号').fill(kind);
    await dialog.getByPlaceholder('客户端所属应用编码').fill('IAM');
    await dialog.getByRole('checkbox', { name: '检测上报' }).check();
    const select = dialog.getByRole('combobox');
    assert.equal(await select.count(), 1);
    await select.click();
    await page.getByText('一厂', { exact: true }).waitFor();
    assert.equal(await page.getByText('已停用工厂').count(), 0);
    assert.equal(await page.getByText('办公室').count(), 0);
    await select.press('Enter');
    await dialog.getByRole('button', { name: /保\s*存/ }).click();
    await page.getByText('one-time').waitFor();
    assert.deepEqual(writes.at(-1), {
      application: 'IAM', name, clientId: kind, kind, enabled: true, roleIds: ['report'], organizationId: 'first',
    });
    await dialog.getByRole('button', { name: '已保存密钥' }).click();
    await dialog.waitFor({ state: 'hidden' });
  }
});
