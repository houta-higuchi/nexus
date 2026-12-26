import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

test('有效权限按主体、组织和记录解释字段与操作，拒绝、未知或越界后不保留原字段', async (t) => {
  const page = await openPage(t);
  const subject = 'fd0cee3b-86e8-4b0a-9e4e-a96ad8a67ff6';
  const organization = '2700ef6f-08de-45b7-b4f6-c57e17a80e84';
  await page.route('**/bff/user', (route) => route.fulfill({ json: {
    id: '1', username: 'Operator', realName: 'Operator', roles: [],
    permissions: ['IAM.Access', 'IAM.Users', 'IAM.Roles', 'IAM.Audit'],
  } }));
  await page.route('**/api/iam/users?*', (route) => route.fulfill({ json: {
    items: [{ id: subject, userName: 'reader', name: '张三' }], total: 1,
  } }));
  await page.route('**/bff/activity', (route) => route.fulfill({ status: 204 }));
  const requests = [];
  await page.route('**/api/iam/explanations', (route) => {
    requests.push(route.request().postDataJSON());
    const revision = 'v1';
    if (requests.length === 1) return route.fulfill({ json: {
      revision, outcome: 'allow', fields: { customerPhone: 'masked', costAmount: 'hidden' },
      reasons: [{ stage: 'application', code: 'admitted' }, {
        stage: 'source', code: 'matched', assignment: '主管', source: 'assignment',
        feature: 'Browse', organization, rule: 'organization',
      }],
    } });
    if (requests.length === 2) return route.fulfill({ json: {
      revision, outcome: 'deny', fields: {}, reasons: [{ stage: 'row', code: 'outsideRange' }],
    } });
    if (requests.length === 3) return route.fulfill({ json: {
      revision: 'unavailable', outcome: 'indeterminate', fields: {}, reasons: [{ stage: 'resource', code: 'unavailable' }],
    } });
    return route.fulfill({ status: 403 });
  });

  await page.goto('/#/explanations', { waitUntil: 'domcontentloaded' });
  const user = page.getByPlaceholder('用户 UUID', { exact: true });
  await user.or(page.getByText('哎呀！未找到页面')).first().waitFor({ timeout: 120_000 });
  assert.equal(await user.count(), 1);
  await page.getByRole('button', { name: '查看用户详情' }).click();
  await page.waitForFunction(() => document.querySelector('input[placeholder="操作编码"]')?.value === 'IAM.User.Get');
  await page.getByPlaceholder('输入用户名').fill('reader');
  await page.getByRole('button', { name: '搜索用户' }).click();
  await page.getByRole('button', { name: '张三（reader）' }).click();
  await page.waitForFunction((id) => document.querySelector('input[placeholder="用户 UUID"]')?.value === id, subject);
  assert.equal(await user.inputValue(), subject);
  await page.getByRole('combobox').fill(organization);
  await page.getByPlaceholder('应用编码').fill('IAM');
  await page.getByPlaceholder('资源编码').fill('Product');
  await page.getByPlaceholder('记录标识').fill('A');
  const submit = page.getByRole('button', { name: '解释权限' });
  for (const action of ['IAM.Product.Cards', 'IAM.Product.Edit']) {
    await page.getByPlaceholder('API 编码').fill(action);
    await page.getByPlaceholder('操作编码').fill(action);
    await submit.click();
    if (action.endsWith('Cards')) {
      await page.getByText('允许', { exact: true }).waitFor();
      for (const text of ['主管', 'Browse', '应用准入通过', '脱敏', '隐藏', 'customerPhone', 'costAmount', organization])
        assert.ok((await page.locator('body').innerText()).includes(text), text);
    } else {
      await page.getByText('拒绝', { exact: true }).waitFor();
      await page.getByText('不在授权范围内').waitFor();
      assert.equal(await page.getByText('costAmount').count(), 0);
    }
    assert.deepEqual(requests.at(-1), {
      subject, organization, resource: 'Product', record: 'A', application: 'IAM', api: action, operation: action,
    });
  }
  await submit.click();
  await page.getByText('无法确定', { exact: true }).waitFor();
  await submit.click();
  await page.getByText('无权执行该操作').waitFor();
  assert.equal(await page.getByText('无法确定', { exact: true }).count(), 0);
});

test('管理权限接管后撤销审计列表权限，旧权限不能继续打开权限解释', async (t) => {
  const page = await openPage(t);
  await page.route('**/bff/user', (route) => route.fulfill({ json: {
    id: '1', username: 'Operator', realName: 'Operator', roles: [],
    permissions: ['IAM.Access', 'IAM.Users', 'IAM.Roles', 'IAM.Audit', 'IAM.Management.Active', 'IAM.Role.List'],
  } }));
  await page.route('**/bff/activity', (route) => route.fulfill({ status: 204 }));
  await page.goto('/#/explanations', { waitUntil: 'domcontentloaded' });
  const form = page.getByRole('button', { name: '解释权限' });
  await form.or(page.getByText('哎呀！未找到页面')).first().waitFor({ timeout: 120_000 });
  assert.equal(await form.count(), 0);
});
