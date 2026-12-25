import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

test('商品列、空值与行操作随每条记录变化，详情按独立请求展示', async (t) => {
  const page = await openPage(t);
  const detail = 'IAM.Product.Card';
  const items = [
    { name: 'A', costAmount: 3000, customerPhone: '138****5678', allowedActions: [detail] },
    { name: 'B', customerPhone: '139****6789', allowedActions: [detail] },
    { name: 'D', costAmount: null, customerPhone: null, allowedActions: [detail, 'IAM.Product.Edit'] },
  ];
  let restricted = false;
  await page.route('**/api/iam/products/cards?*', route => route.fulfill({ json: restricted
    ? { items: [items[1]], total: 1 } : { items, total: 3 } }));
  await page.route('**/api/iam/products/cards/A', route => route.fulfill({ json: {
    name: 'A', allowedActions: [],
  } }));
  await page.route('**/api/iam/products/edit/D', route => route.fulfill({ status: 403 }));
  const response = await page.goto('/tests/products.html', { waitUntil: 'domcontentloaded' });
  assert.ok(response.ok());
  const row = name => page.locator('tr').filter({ has: page.getByText(name, { exact: true }) });
  await row('A').getByText('3000').waitFor({ timeout: 120_000 });
  assert.match(await row('A').innerText(), /138\*{4}5678/);
  assert.doesNotMatch(await row('B').innerText(), /3000|空值|编辑/);
  assert.match(await row('D').innerText(), /空值/);
  await row('A').getByRole('button', { name: /详\s*情/ }).click();
  const panel = page.getByRole('region', { name: '商品详情' });
  await panel.getByText('A', { exact: true }).waitFor();
  assert.doesNotMatch(await panel.innerText(), /成本|手机|3000/);
  await row('D').getByRole('button', { name: /编\s*辑/ }).click();
  await page.getByText('无权执行该操作').waitFor();
  restricted = true;
  await page.getByRole('button', { name: /重读列表/ }).click();
  await row('A').waitFor({ state: 'hidden' });
  await page.getByText('成本金额', { exact: true }).waitFor({ state: 'hidden' });
  assert.match(await row('B').innerText(), /139\*{4}6789/);
});

test('商品导出只展示本次用途可选列，提交重新鉴权且文件只含所选结果', async (t) => {
  const page = await openPage(t);
  await page.route('**/api/iam/products/cards?*', route => route.fulfill({ json: {
    total: 2, items: [{ name: 'A', costAmount: 3000, allowedActions: [] }, { name: 'B', allowedActions: [] }],
  } }));
  /** @satisfies {import('./products/api').ProductExport} */
  const file = { fields: ['name', 'customerPhone'], total: 1, items: [{ name: 'A', customerPhone: '138****5678' }] };
  let revoked = true;
  const requests = [];
  await page.route('**/api/iam/products/export?*', route => {
    const query = new URL(route.request().url()).searchParams;
    if (query.get('options') === 'true') {
      return route.fulfill({ json: { fields: file.fields, total: 0, items: [] } });
    }
    requests.push(query.getAll('field'));
    return route.fulfill(revoked ? { status: 403 } : { json: file });
  });
  await page.goto('/tests/products.html', { waitUntil: 'domcontentloaded' });
  await page.getByText('3000', { exact: true }).waitFor({ timeout: 120_000 });
  const downloads = [];
  page.on('download', download => downloads.push(download));
  await page.getByRole('button', { name: '导出商品' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('checkbox', { name: '商品名称' }).check();
  await dialog.getByRole('checkbox', { name: '联系手机' }).check();
  assert.equal(await dialog.getByRole('checkbox', { name: '成本金额' }).count(), 0);
  const submit = dialog.getByRole('button', { name: '下载文件' });
  await submit.click();
  await dialog.getByText('无权执行该操作').waitFor();
  assert.equal(downloads.length, 0);
  revoked = false;
  const pending = page.waitForEvent('download');
  await submit.click();
  const download = await pending;
  assert.equal(download.suggestedFilename(), 'products.json');
  const { json } = await import('node:stream/consumers');
  assert.deepEqual(await json(await download.createReadStream()), file);
  assert.deepEqual(requests, [file.fields, file.fields]);
});

test('查询项随本次成本能力展示，撤销后重读不再带入原值条件', async (t) => {
  const page = await openPage(t);
  /** @satisfies {import('./products/api').ProductCardPage} */
  const report = {
    total: 1, costQueries: ['filter', 'aggregate'],
    items: [{ name: 'A', costAmount: 3000, allowedActions: [] }],
  };
  const calls = [];
  await page.route('**/api/iam/products/cards?*', route => {
    const query = new URL(route.request().url()).searchParams;
    calls.push(Object.fromEntries(query));
    if (calls.length === 1) return route.fulfill({ json: report });
    if (calls.length === 2) return route.fulfill({ json: { ...report, costTotal: 3000, costGroupCount: 1 } });
    if (calls.length === 3) return route.fulfill({ status: 403 });
    return route.fulfill({ json: { total: 1, costQueries: ['sort'], items: report.items } });
  });
  await page.goto('/tests/products.html', { waitUntil: 'domcontentloaded' });
  await page.getByText('3000', { exact: true }).waitFor({ timeout: 120_000 });
  const cost = page.getByPlaceholder('最低成本');
  await cost.waitFor();
  assert.equal(await page.getByText('成本升序').count(), 0);
  await cost.fill('1000');
  await page.getByText('成本合计', { exact: true }).click();
  await page.getByText('成本分组数', { exact: true }).click();
  await page.getByRole('button', { name: /查\s*询/ }).click();
  await page.getByText('合计 3000，分组数 1').waitFor();
  assert.deepEqual(calls[1], { skip: '0', take: '20', minCost: '1000', aggregate: 'costAmount', group: 'costAmount' });
  await page.getByRole('button', { name: /查\s*询/ }).click();
  await page.getByText('无权执行该操作').waitFor();
  await cost.waitFor({ state: 'hidden' });
  assert.equal(await page.getByText('合计 3000，分组数 1').count(), 0);
  await page.getByRole('button', { name: '重读列表' }).click();
  await page.getByText('成本升序').waitFor();
  assert.deepEqual(calls[3], { skip: '0', take: '20' });
  assert.equal(await page.getByText('成本合计', { exact: true }).count(), 0);
});
