import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

const fileId = '0f066dcb-73a9-415b-b45b-a117367b3018';
const versionId = 'bacb38d4-6130-4466-9694-25192c53fed1';
const path = `/api/file/files/${fileId}/versions/${versionId}/grants`;
const target = {
  roleId: '69d645ef-9d4e-4107-a4ae-6c249cc430be',
  scope: 'organization',
  organizationId: '4611b4d1-2c13-46d0-a4ed-7c4dc96324ee',
  purpose: 'qa',
};
const grant = { ...target, grantId: 'e130a364-6ed8-493b-ae22-a6c5909483d9', canRevoke: false };
const button = (page, name) => page.getByRole('button', { name, exact: true });

async function openGrants(t, respond, permissions = ['File.Access', 'File.VersionGrant.List']) {
  const page = await openPage(t);
  await page.route('/bff/user', route => route.fulfill({ json: {
    userId: '23cbcf77-949a-416d-840f-e04b4e47a104', username: 'alice', realName: '林晓',
    roles: ['File.VersionGrant.List'], permissions,
  } }));
  await page.route('/bff/activity', route => route.fulfill({ status: 204 }));
  await page.route('/api/file/**', route => route.fulfill(respond(route.request())));
  await page.goto('/#/version-grants', { waitUntil: 'domcontentloaded' });
  await page.getByText('切换应用', { exact: true }).first()
    .or(page.getByText('哎呀！未找到页面')).waitFor({ timeout: 120_000 });
  page.setDefaultTimeout(10_000);
  return page;
}

async function query(page) {
  await page.getByPlaceholder('文件 UUID').fill(fileId);
  await page.getByPlaceholder('版本 UUID').fill(versionId);
  await button(page, '查询许可').click();
}

test('按文件和版本查询只读许可，刷新后重新从服务端读取', async t => {
  const paths = [];
  const page = await openGrants(t, request => {
    paths.push([request.method(), new URL(request.url()).pathname]);
    return { json: { items: paths.length === 1 ? [grant] : [], canCreate: false } };
  });
  await query(page);
  const row = page.getByRole('row').filter({ hasText: target.roleId });
  await row.getByText('AI 问答').waitFor();
  await row.getByText(target.organizationId).waitFor();
  assert.equal(await button(page, '授予许可').count(), 0);
  assert.equal(await button(page, '撤回许可').count(), 0);
  await page.reload({ waitUntil: 'domcontentloaded' });
  await page.getByText('当前范围内没有许可').waitFor({ timeout: 90_000 });
  assert.deepEqual(paths, [['GET', path], ['GET', path]]);
});

test('授予指定组织的问答许可，只提交约定字段并重查', async t => {
  const writes = [];
  const page = await openGrants(t, request => {
    if (request.method() === 'GET') {
      return { json: { items: writes.length ? [grant] : [], canCreate: true } };
    }
    writes.push([request.method(), new URL(request.url()).pathname,
      request.headers()['x-nexus-csrf'], request.postDataJSON()]);
    return { status: 204 };
  });
  await query(page);
  await button(page, '授予许可').click();
  const dialog = page.getByRole('dialog');
  await button(dialog, '确认授予').click({ trial: true });
  await dialog.getByPlaceholder('角色 UUID').fill(target.roleId);
  await dialog.getByPlaceholder('授权组织 UUID').fill(target.organizationId);
  await dialog.getByText('AI 问答', { exact: true }).click();
  await button(dialog, '确认授予').click();
  await page.getByRole('row').filter({ hasText: target.roleId }).getByText('AI 问答').waitFor();
  assert.deepEqual(writes, [['POST', path, '1', target]]);
});

test('只撤回允许操作的那条许可，刷新失败时只重试读取', async t => {
  const second = { ...grant, canRevoke: true, purpose: 'preview',
    grantId: '6a1d5402-3c1a-45a8-bcef-a43c4852fc87' };
  const writes = [];
  let failed = false;
  const page = await openGrants(t, request => {
    if (request.method() !== 'GET') {
      writes.push([request.method(), new URL(request.url()).pathname,
        request.headers()['x-nexus-csrf'], request.postData()]);
      return { status: 204 };
    }
    if (writes.length && !failed) {
      failed = true;
      return { status: 503 };
    }
    return { json: { items: writes.length ? [grant] : [grant, second], canCreate: false } };
  });
  await query(page);
  const row = purpose => page.getByRole('row').filter({ hasText: purpose });
  await row('AI 问答').waitFor();
  assert.equal(await button(row('AI 问答'), '撤回许可').count(), 0);
  await button(row('在线预览'), '撤回许可').click();
  await button(page, '确认撤回').click();
  await page.getByText('操作已成功，列表刷新失败，请重试读取。').waitFor();
  await button(page, '重试读取').click();
  await row('AI 问答').waitFor();
  assert.equal(await row('在线预览').count(), 0);
  assert.deepEqual(writes, [['DELETE', path + '/' + second.grantId, '1', null]]);
});

test('索引限全局，重查前拒绝沿用写入时已撤销的许可', async t => {
  const writes = [];
  const page = await openGrants(t, request => {
    if (request.method() === 'GET') return { json: { items: [], canCreate: writes.length === 0 } };
    writes.push(request.postDataJSON());
    return { status: 403 };
  });
  await query(page);
  await button(page, '授予许可').click();
  const dialog = page.getByRole('dialog');
  const confirm = button(dialog, '确认授予');
  await confirm.click({ trial: true });
  await dialog.getByPlaceholder('角色 UUID').fill(target.roleId);
  await dialog.getByPlaceholder('授权组织 UUID').fill(target.organizationId);
  await dialog.getByText('AI 索引', { exact: true }).click();
  await confirm.click();
  await dialog.getByText('AI 索引仅适用于全局分配的专用机器角色。').waitFor();
  assert.deepEqual(writes, []);
  await dialog.getByText('全局', { exact: true }).click();
  await confirm.click();
  await dialog.getByText('操作未获准，请关闭后重新查询许可。').waitFor();
  assert.equal(await confirm.isDisabled(), true);
  assert.equal(await dialog.getByPlaceholder('角色 UUID').inputValue(), target.roleId);
  assert.deepEqual(writes, [{ ...target, organizationId: null, scope: 'global', purpose: 'index' }]);
  await dialog.getByRole('button', { name: /取\s*消/ }).click();
  await button(page, '重试读取').click();
  await page.getByText('当前范围内没有许可').waitFor();
  assert.equal(await button(page, '授予许可').count(), 0);
});


test('只有同名角色没有查询操作，不能直接进入指定版本许可', async t => {
  const page = await openGrants(t, () => assert.fail('不应请求 File'), ['File.Access']);
  await page.getByText('哎呀！未找到页面').waitFor();
  assert.equal(await button(page, '查询许可').count(), 0);
});

test('清除旧查询，丢弃迟到响应，提示不完整时禁用写入', async t => {
  const page = await openGrants(t, () => ({ json: { items: [grant], canCreate: true } }));
  await query(page);
  await button(page, '授予许可').waitFor();
  const old = Promise.withResolvers();
  await page.route(path, route => old.resolve(route), { times: 1 });
  await button(page, '查询许可').click();
  const delayed = await old.promise;
  const newVersion = '6b21286e-ee42-40eb-b8ff-c5c8fe38d88b';
  await page.getByPlaceholder('版本 UUID').fill(newVersion);
  await page.route(path.replace(versionId, newVersion), route => route.fulfill({
    json: { items: [grant], canCreate: 'true' },
  }));
  await button(page, '查询许可').click();
  await button(page, '重试读取').waitFor();
  await delayed.fulfill({ json: { items: [grant], canCreate: true } });
  await page.getByText('版本 ' + newVersion).waitFor();
  assert.equal(await button(page, '授予许可').count(), 0);
  assert.equal(await page.getByText(target.roleId).count(), 0);
});

test('整件授权需确认未来版本，撤回后按原用户和用途重查剩余来源', async t => {
  const sources = path.replace('/grants', '/grant-sources');
  const remaining = path.replace('/grants', '/remaining-access');
  const grants = '/api/file/files/' + fileId + '/grants';
  const person = 'e1514517-e4cb-4b97-a688-f9c959440e8d';
  const writes = [];
  let active = false;
  const page = await openGrants(t, request => {
    const endpoint = new URL(request.url()).pathname;
    const source = { ...grant, principal: 'user', versionScope: 'wholeFile', canRevoke: true };
    if (endpoint === path) return { json: { items: [], canCreate: false } };
    if (endpoint === sources) return { json: { items: active ? [source] : [], allowedActions: ['GrantAll', 'Remaining'] } };
    writes.push([request.method(), endpoint, request.postData() ? request.postDataJSON() : null]);
    if (endpoint === remaining) return { json: { allowed: active, sources: active ? [{ ...source, canRevoke: false }] : [] } };
    active = request.method() === 'POST';
    return { status: 204 };
  }, ['File.Access', 'File.VersionGrant.List', 'File.VersionGrant.Sources']);
  await query(page);
  await button(page, '授予整个文件').click();
  const dialog = page.getByRole('dialog');
  await button(dialog, '确认授予').click({ trial: true });
  await dialog.getByPlaceholder('角色 UUID').fill(target.roleId);
  await dialog.getByPlaceholder('授权组织 UUID').fill(target.organizationId);
  await dialog.getByText('AI 问答', { exact: true }).click();
  await button(dialog, '确认授予').click();
  await dialog.getByText('请确认授权覆盖历史、当前和未来版本。').waitFor();
  assert.deepEqual(writes, []);
  await dialog.getByText('我确认覆盖该文件的历史、当前和未来版本').click();
  await button(dialog, '确认授予').click();
  await page.getByText('整个文件', { exact: true }).waitFor();
  await page.reload({ waitUntil: 'domcontentloaded' });
  await page.getByText('整个文件', { exact: true }).waitFor({ timeout: 90_000 });
  await page.getByPlaceholder('用户 UUID').fill(person);
  await button(page, '查询余权').click();
  await page.getByText('当前有站点资格', { exact: true }).waitFor();
  await button(page, '撤回许可').click();
  await button(page, '确认撤回').click();
  await page.getByText('当前无站点资格', { exact: true }).waitFor();
  const inspect = ['POST', remaining, { userId: person, purpose: 'qa' }];
  assert.deepEqual(writes, [['POST', grants, { ...target, versionScope: 'wholeFile' }], inspect,
    ['DELETE', grants + '/' + grant.grantId, null], inspect]);
});

test('只授予来源查看的管理员仅能看到可管记录，不能撤销或调查用户', async t => {
  const page = await openGrants(t, request => {
    assert.equal(new URL(request.url()).pathname, path.replace('/grants', '/grant-sources'));
    assert.equal(request.method(), 'GET');
    return { json: { items: [{ ...grant, principal: 'user', versionScope: 'fixed' }], allowedActions: [] } };
  }, ['File.Access', 'File.VersionGrant.Sources']);
  await query(page);
  await page.getByText(target.roleId, { exact: true }).waitFor();
  for (const action of ['授予许可', '授予整个文件', '撤回许可', '查询余权']) {
    assert.equal(await button(page, action).count(), 0);
  }
});
