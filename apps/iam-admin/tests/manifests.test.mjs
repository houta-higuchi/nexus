import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

test('权限清单按稳定编码比较路由，展示停用、覆盖及候选冲突，不执行发布', async (t) => {
  const page = await openPage(t);
  const current = {
    application: 'Shop', module: 'Goods', revision: 'r3',
    overrides: { 'Product.List': { enabled: false, subjects: ['user'] } },
    manifest: {
      schemaVersion: '1.0', moduleVersion: '2', baseRevision: 'r2',
      features: [{ code: 'View', name: '查看' }], resources: [],
      apis: [{
        code: 'Product.List', name: '商品列表', operation: 'List', subjects: ['user'],
        enabled: true, mode: 'feature', linkedFeatures: 'View', uses: [],
        routes: [{ method: 'GET', path: '/products' }],
      }],
    },
  };
  const previous = structuredClone(current);
  previous.revision = 'r1';
  previous.manifest.moduleVersion = '1';
  previous.manifest.apis[0].routes[0].path = '/legacy';
  previous.manifest.features = [{ code: 'Previous', name: '原有功能' }];
  previous.manifest.apis[0].linkedFeatures = 'Previous';
  previous.overrides = {};
  const calls = [];
  await page.route('**/bff/user', (route) => route.fulfill({ json: {
    id: '1', username: 'Tester', realName: 'Tester', roles: [],
    permissions: ['IAM.Access', 'IAM.Applications'],
  } }));
  await page.route('**/bff/activity', (route) => route.fulfill({ status: 204 }));
  await page.route('**/api/iam/applications/Shop/modules/Goods/manifest**', (route) => {
    const request = route.request();
    const path = new URL(request.url()).pathname.split('/manifest')[1];
    calls.push(request.method() + path);
    const json = path === '/preview' ? { ...current, conflict: 'Nexus.Iam:ManifestRoute' }
      : path === '/history/r1' ? previous : current;
    return route.fulfill({ json });
  });
  await page.goto('/#/manifests', { waitUntil: 'domcontentloaded' });
  const app = page.getByPlaceholder('应用编码');
  await app.or(page.getByText('哎呀！未找到页面')).first().waitFor({ timeout: 120000 });
  assert.equal(await app.count(), 1);
  await app.fill('Shop');
  await page.getByPlaceholder('模块编码').fill('Goods');
  await page.getByPlaceholder('例如 r1').fill('r1');
  const compare = page.getByRole('button', { name: '比较清单' });
  await compare.click();
  const row = page.getByRole('row').filter({ hasText: 'Product.List' });
  await row.waitFor();
  assert.match(await row.innerText(), /变更/);
  assert.match(await row.innerText(), /GET \/legacy/);
  assert.match(await row.innerText(), /GET \/products/);
  assert.match(await row.innerText(), /已停用/);
  assert.match(await page.getByRole('row', { name: /功能 Previous/ }).innerText(), /移除/);
  assert.match(await page.getByRole('row').filter({ hasText: '查看' }).first().innerText(), /新增/);
  await page.getByPlaceholder('例如 r1').fill('');
  const candidate = structuredClone(current.manifest);
  candidate.baseRevision = 'r3';
  candidate.moduleVersion = '3';
  candidate.apis[0].routes.push({ method: 'GET', path: '/products' });
  await page.getByPlaceholder('粘贴候选清单 JSON').fill(JSON.stringify(candidate));
  await compare.click();
  await page.getByText('路由冲突，无法激活候选清单').waitFor();
  assert.deepEqual(calls.sort(), ['GET', 'GET/history/r1', 'POST/preview']);
});
