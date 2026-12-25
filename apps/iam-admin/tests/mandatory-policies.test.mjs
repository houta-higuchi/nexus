import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

test('强制策略按资源回填，冲突保留输入并显式重读，保存使用当前版本', async (t) => {
  const page = await openPage(t);
  await page.route('**/bff/user', (route) => route.fulfill({ json: {
    id: '1', username: 'Operator', realName: 'Operator', roles: [],
    permissions: ['IAM.Access', 'IAM.MandatoryPolicies'],
  } }));
  await page.route('**/bff/activity', (route) => route.fulfill({ status: 204 }));
  const state = {
    version: 1, executors: ['Clearance'], executor: 'Clearance',
    maximumLevel: 1, companyId: '37d88b6f-874c-4d02-b5bd-a636ae24d45c',
  };
  const writes = [];
  await page.route('**/api/iam/applications/IAM/modules/Goods/mandatory-policies/Product', async (route) => {
    const req = route.request();
    if (req.method() === 'GET') return route.fulfill({ json: state });
    assert.equal(req.method(), 'PUT');
    writes.push(req.postDataJSON());
    state.version++;
    if (writes.length === 1) {
      return route.fulfill({ status: 409, json: { message: '版本已变更' } });
    }
    state.maximumLevel = 2;
    return route.fulfill({ status: 204 });
  });
  await page.goto('/#/mandatory-policies', { waitUntil: 'domcontentloaded' });
  const app = page.getByPlaceholder('应用编码');
  await app.or(page.getByText('哎呀！未找到页面')).first().waitFor({ timeout: 120000 });
  assert.equal(await app.count(), 1);
  await app.fill('IAM');
  await page.getByPlaceholder('模块编码').fill('Goods');
  await page.getByPlaceholder('资源编码').fill('Product');
  await page.getByRole('button', { name: '读取策略' }).click();
  const level = page.getByRole('spinbutton');
  async function edit() {
    await page.getByRole('button', { name: '修改策略' }).click();
    await page.waitForFunction((id) => document.querySelector('input[placeholder="公司 UUID"]')?.value === id, state.companyId);
    await level.fill('2');
    await page.getByRole('button', { name: '保存策略' }).click();
  }
  await edit();
  await page.getByText('版本已变更').waitFor();
  assert.equal(await level.inputValue(), '2');
  await page.getByRole('button', { name: '放弃修改并重新读取' }).click();
  await page.getByText(/策略版本 2/).waitFor();
  await edit();
  await page.getByText(/策略版本 3/).waitFor();
  const expected = { companyId: state.companyId, executor: 'Clearance', maximumLevel: 2 };
  assert.deepEqual(writes, [{ ...expected, version: 1 }, { ...expected, version: 2 }]);
});
