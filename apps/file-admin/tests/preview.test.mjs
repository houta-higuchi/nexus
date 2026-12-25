import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

const api = process.env.NEXUS_FILE_PREVIEW_API;

async function openExplorer(t) {
  const page = await openPage(t);
  await page.setViewportSize({ width: 1600, height: 940 });
  await page.route('**/bff/user', route => route.fulfill({ json: {
    userId: 'fb891192-04ca-4529-95bb-917c5ffc2094', username: 'alice', realName: 'Alice',
    roles: [], permissions: ['File.Access'],
  } }));
  await page.route('**/bff/activity', route => route.fulfill({ status: 204 }));
  return page;
}

const button = (page, name) => page.getByRole('button', { name, exact: true });
const row = (page, name) => page.getByRole('option').filter({ hasText: name });

if (api) test('通过 File API 和隔离 kkFileView 在右侧、大窗、全屏和历史版本中预览', async t => {
  assert.match(api, /^http:\/\/127\.0\.0\.1:\d+$/);
  const page = await openExplorer(t);
  await page.route('/api/file/**', async route => {
    const url = new URL(route.request().url());
    const response = await route.fetch({
      url: api + url.pathname + url.search, headers: { Authorization: 'Bearer alice' },
    });
    await route.fulfill({ response });
  });
  await page.goto('/', { waitUntil: 'domcontentloaded' });
  await row(page, 'report.png').first().waitFor({ timeout: 120_000 });
  page.setDefaultTimeout(10_000);
  await button(page, '预览窗格').click();
  const image = row(page, 'report.png').filter({ hasText: 'V2' });
  await image.click();
  await page.locator('aside[aria-label="文件预览"] img').waitFor();
  await page.waitForFunction(() => document.querySelector('aside[aria-label="文件预览"] img')?.naturalWidth > 0);
  await button(page, '预览窗格').click();
  for (const ext of ['pdf', 'docx']) {
    await row(page, 'report.' + ext).filter({ hasText: 'V2' }).dblclick();
    const dialog = page.getByRole('dialog');
    const frame = dialog.locator('iframe[title="文档预览"]');
    await frame.waitFor();
    const size = await frame.boundingBox();
    assert.ok(size.width > 900 && size.height > 500);
    await dialog.locator('button:has(.lucide-expand)').click();
    await page.waitForFunction(() => document.querySelector('iframe[title="文档预览"]')?.clientWidth > window.innerWidth - 110);
    await page.keyboard.press('Escape');
    await dialog.waitFor({ state: 'hidden' });
  }
  await button(page, '详细信息').click();
  await button(page, '历史版本').click();
  await button(page, '预览 V1').click();
  await page.getByRole('dialog').locator('iframe[title="文档预览"]').waitFor();
});

test('关闭、超时和不支持显示不同原因，保留选中、浏览和下载', async t => {
  const page = await openExplorer(t);
  const files = ['report.pdf', 'report.bin', 'photo.png'].map((fileName, i) => ({
    fileName, fileId: 'f' + i, versionId: 'v' + i, version: 1, size: 100,
    modifiedAt: '2026-12-24T01:00:00Z', extension: fileName.slice(fileName.lastIndexOf('.')), tags: [],
  }));
  let code = 'Disabled';
  await page.route('/api/file/**', route => {
    const path = new URL(route.request().url()).pathname;
    if (path.endsWith('/preview')) {
      const status = { Disabled: 503, Timeout: 504, Unsupported: 415 }[code];
      return route.fulfill({ status, json: status === 504 ? {} : { error: { code: 'Nexus.File:Preview' + code } } });
    }
    if (path.endsWith('/thumbnail')) return route.fulfill({ status: 404 });
    const items = path.endsWith('/files') ? files : [];
    return route.fulfill({ json: { items, total: items.length } });
  });
  await page.goto('/', { waitUntil: 'domcontentloaded' });
  const file = row(page, 'report.pdf');
  await file.waitFor({ timeout: 120_000 });
  page.setDefaultTimeout(9000);
  await button(page, '预览窗格').click();
  await file.click();
  await page.getByText('未启用文件预览').waitFor();
  assert.equal(await file.getAttribute('aria-selected'), 'true');
  code = 'Timeout';
  await button(page, '重试预览').click();
  await page.getByText('预览服务响应超时').waitFor();
  code = 'Unsupported';
  await row(page, 'report.bin').click();
  await page.getByText('暂不支持此文件格式').waitFor();
  assert.equal(await page.getByText('下载 V1').getAttribute('href'), '/api/file/files/f1/versions/v1/download');
  await row(page, 'photo.png').locator('svg').waitFor();
  await button(page, '关闭预览').click();
  await button(page, '刷新').click();
  await file.waitFor();
  await button(page, '上传').click();
  await page.getByRole('heading', { name: '传输列表' }).waitFor();
});

test('预览返回 401 时携带原页面地址重新登录', async t => {
  const page = await openExplorer(t);
  await page.route('/bff/login?*', route => route.fulfill({ body: '登录' }));
  await page.route('/api/file/**', route => {
    const path = new URL(route.request().url()).pathname;
    if (path.endsWith('/preview')) return route.fulfill({ status: 401 });
    const items = path.endsWith('/files') ? [{
      fileName: 'login.pdf', fileId: 'f1', versionId: 'v1', version: 1, size: 100,
      modifiedAt: '2026-12-24T01:00:00Z', extension: '.pdf', tags: [],
    }] : [];
    return route.fulfill({ json: { items, total: items.length } });
  });
  await page.goto('/', { waitUntil: 'domcontentloaded' });
  const file = row(page, 'login.pdf');
  await file.waitFor({ timeout: 120_000 });
  const { pathname, search, hash } = new URL(page.url());
  await file.dblclick();
  await page.waitForURL(url => url.pathname === '/bff/login', { timeout: 9000 });
  assert.equal(new URL(page.url()).searchParams.get('returnUrl'), pathname + search + hash);
});
