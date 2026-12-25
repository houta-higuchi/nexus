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
