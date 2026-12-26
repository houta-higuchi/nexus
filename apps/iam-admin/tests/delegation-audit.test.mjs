import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

test('安全审计按决策和关联请求查委派链，裁剪或拒绝后不保留上次详情', async (t) => {
  const page = await openPage(t);
  await page.route('**/bff/user', route => route.fulfill({ json: {
    id: '1', username: 'Operator', realName: 'Operator', roles: [],
    permissions: ['IAM.Access', 'IAM.Audit', 'IAM.Management.Active', 'IAM.Audit.List'],
  } }));
  await page.route('**/bff/activity', route => route.fulfill({ status: 204 }));
  const decisionId = '7f82eb1cffd34c388895c8047667b25b';
  const chainId = '7f82eb1cffd34c388895c8047667b25c';
  const requestId = 'bffa5f2882f84489b44dcd30501ac012';
  const requests = [];
  await page.route('**/api/iam/audit?*', route => {
    const params = new URL(route.request().url()).searchParams;
    requests.push(Object.fromEntries(params));
    if (requests.length >= 4) return route.fulfill({ status: 403 });
    if (!params.has('decisionId') && !params.has('chainRequestId')) return route.fulfill({ json: [] });
    const detail = {
      chainId, decisionId, application: 'File', operation: 'Attachment.Read', source: 'IAM',
      sourceOperation: 'Quality.Read', sourceRevision: 'r2', revision: 'r1', authorizationVersion: 'AB12',
      result: 'UserScope', ...params.has('decisionId') && { clientId: 'quality-service', executor: 'attachments' },
    };
    return route.fulfill({ json: [{
      action: 'DelegatedCallDenied', actor: 'reader', after: JSON.stringify(detail), application: 'File',
      id: '1', requestId, time: '2026-12-20T01:00:00Z', result: '拒绝', target: 'Attachment.Download',
    }] });
  });
  await page.goto('/#/audit', { waitUntil: 'domcontentloaded' });
  const input = page.getByPlaceholder('关联请求 ID');
  await input.waitFor({ timeout: 120_000 });
  await input.fill(decisionId);
  await page.getByRole('button', { name: '按决策标识查委派链' }).click();
  await page.getByText(/quality-service/).first().waitFor();
  assert.deepEqual(requests.at(-1), { page: '1', decisionId });
  const body = await page.locator('body').innerText();
  for (const text of ['原始主体', 'reader', 'attachments', 'Quality.Read', 'Attachment.Read',
    '用户数据范围不足', '授权版本', 'AB12', chainId, decisionId]) assert.ok(body.includes(text), text);
  await input.fill(requestId);
  await page.getByRole('button', { name: '按关联请求查委派链' }).click();
  await page.getByText(/quality-service/).first().waitFor({ state: 'hidden' });
  await page.getByText(/用户数据范围不足/).first().waitFor();
  assert.deepEqual(requests.at(-1), { page: '1', chainRequestId: requestId });
  await input.press('Enter');
  await page.getByText('无权执行该操作').waitFor();
  assert.deepEqual(requests.at(-1), { page: '1', requestId });
  assert.equal(await page.getByText(/Attachment.Read/).count(), 0);
});
