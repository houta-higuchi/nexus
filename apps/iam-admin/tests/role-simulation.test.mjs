import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

test('角色模拟区分增减和未知，改动后重新模拟，基线冲突后禁止沿用旧结果', async (t) => {
  const page = await openPage(t);
  const role = { id: '00000000-0000-4000-8000-000000000042', name: '主管', permissions: [] };
  const subject = 'fd0cee3b-86e8-4b0a-9e4e-a96ad8a67ff6';
  const organization = '2700ef6f-08de-45b7-b4f6-c57e17a80e84';
  await page.route('**/bff/user', route => route.fulfill({ json: {
    id: '1', username: 'Tester', realName: 'Tester', roles: [],
    permissions: ['IAM.Access', 'IAM.Users', 'IAM.Roles', 'IAM.Audit'],
  } }));
  await page.route('**/bff/activity', route => route.fulfill({ status: 204 }));
  await page.route('**/api/iam/roles?*', route => route.fulfill({ json: [role] }));
  await page.route('**/api/iam/roles/permissions?*', route => route.fulfill({ json: ['IAM.Access'] }));
  const exports = 'Browse/IAM.Product.Export/Product/Export/Download';
  const list = 'Browse/IAM.Product.Cards/Product/Read/List';
  const filter = list + '/costAmount/filter';
  const saves = [];
  await page.route('**/api/iam/roles/*/features/IAM', route => {
    if (route.request().method() !== 'GET') saves.push('unexpected');
    return route.fulfill({ json: { revision: 'r1.1', available: { Browse: '查看商品', Edit: '编辑' },
      features: ['Browse'], apis: [], contributions: { [exports]: 'Browse', [list]: 'Browse' },
      queries: [filter], queryOptions: [filter],
      scopes: { [exports]: 'organization', [list]: 'organization' }, exportOptions: [exports + '/cost'], exports: [exports + '/cost'] } });
  });
  const previews = [];
  /** @satisfies {import('../src/api/explanations').Explanation} */
  const authorized = { outcome: 'allow', revision: 'v1', reasons: [], writableFields: [],
    fields: { costAmount: 'plain' }, queryFields: { costAmount: ['filter'] } };
  const verdict = outcome => ({ outcome, reasons: [], fields: outcome === 'allow' ? { cost: 'masked' } : {},
    writableFields: [], revision: 'v1' });
  await page.route('**/api/iam/simulations', route => {
    previews.push(route.request().postDataJSON());
    return route.fulfill({ json: {
      baseline: 'v' + previews.length, roles: [role, { id: '2', name: '员工' }], incomplete: true,
      members: [{ role: role.id, subject, organization, source: 'assignment' }],
      records: [
        { change: 'added', before: verdict('deny'), after: authorized },
        { change: 'removed', before: verdict('allow'), after: verdict('deny') },
        { change: 'indeterminate', before: verdict('indeterminate'), after: verdict('indeterminate') },
      ],
    } });
  });
  await page.route('**/api/iam/simulations/commit', route => {
    saves.push(route.request().postDataJSON());
    return route.fulfill(saves.length === 1 ? { status: 409, json: { message: '版本已过期' } } : { status: 204 });
  });

  await page.goto('/#/roles', { waitUntil: 'domcontentloaded' });
  const open = page.getByRole('button', { name: '业务功能' });
  await open.waitFor({ timeout: 120_000 });
  await open.click();
  const dialog = page.getByRole('dialog');
  const preview = dialog.getByRole('button', { name: '模拟影响' });
  const commit = dialog.getByRole('button', { name: '确认提交' });
  await dialog.getByRole('checkbox', { name: /查看商品/ }).waitFor();
  await dialog.getByPlaceholder('用户 UUID').fill(subject);
  await dialog.getByPlaceholder('API 编码', { exact: true }).fill('IAM.Product.Cards');
  await dialog.getByPlaceholder('资源编码').fill('Product');
  await dialog.getByPlaceholder('记录标识，多个用逗号分隔').fill('A,B,C');
  await preview.click();
  await commit.waitFor();
  assert.equal(saves.length, 0);
  assert.equal(previews[0].role, role.id);
  assert.deepEqual(previews[0].change.queries, [filter]);
  await dialog.getByText('本行查询 · costAmount · 筛选').waitFor();
  assert.deepEqual(previews[0].change.exports, [exports + '/cost']);
  assert.deepEqual(previews[0].samples.map(s => s.record), ['A', 'B', 'C']);
  for (const word of ['新增', '失去', '无法确认', '员工', 'cost', '脱敏', organization, subject])
    assert.ok((await dialog.innerText()).includes(word), word);
  await dialog.getByRole('checkbox', { name: /编辑/ }).click();
  await dialog.getByRole('checkbox', { name: /筛选 · Browse/ }).click();
  await commit.click();
  await dialog.getByText(/已重新模拟/).waitFor();
  assert.equal(saves.length, 0);
  assert.deepEqual(previews[1].change.queries, []);
  assert.deepEqual(previews[1].change.features, ['Browse', 'Edit']);
  await commit.click();
  await dialog.getByText('版本已过期').waitFor();
  await preview.waitFor();
  assert.equal(await commit.count(), 0);
  assert.deepEqual(saves[0], { baseline: 'v2', simulation: previews[1] });
  await preview.click();
  await commit.click();
  await dialog.waitFor({ state: 'hidden' });
  assert.deepEqual(saves[1], { baseline: 'v3', simulation: previews[2] });
});
