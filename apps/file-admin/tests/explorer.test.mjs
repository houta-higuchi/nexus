import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

const id = (n) => 'f1895cb2-8df4-4e59-b493-' + String(n).padStart(12, '0');
const root = id(1);
const folder = id(2);
const destination = id(3);
const directories = [
  { id: root, name: '生产文件', parentId: null },
  { id: folder, name: '一号车间', parentId: root },
  { id: destination, name: '检验记录', parentId: null },
  { id: id(4), name: '项目归档', parentId: null },
].map((item) => ({ ...item, creationSource: 'Manual', isMaintained: false, isRuleRoot: false }));
const normal = { tagId: id(8), name: '生产文件', type: 'Normal', isEnabled: true };
const files = ['检测报告.pdf', '质量汇总.xlsx', '产线布局.png', '装配规范.docx', '检测报告.pdf', '交付清单.xlsx', '设备校验.pdf', '检验标准.docx']
  .map((fileName, i) => ({
    fileId: id(10 + i), versionId: id(30 + i), fileName, extension: fileName.slice(-fileName.split('.').at(-1).length - 1),
    version: i % 3 + 1, size: 1284560 + i * 203987, modifiedAt: new Date(Date.UTC(2026, 11, 24 - i, 2, i * 5)).toISOString(),
    tags: i % 3 === 2 ? [] : [normal],
  }));
const button = (page, name) => page.getByRole('button', { name, exact: true });
const row = (page, name) => page.getByRole('option').filter({ hasText: name });

async function openExplorer(t) {
  const page = await openPage(t);
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.route('**/bff/user', (route) => route.fulfill({ json: {
    userId: id(9), homePath: '/workspace', username: 'alice', realName: '林晓', roles: [], permissions: ['File.Access', 'File.Workbench'],
  } }));
  await page.route('**/bff/activity', (route) => route.fulfill({ status: 204 }));
  const queries = [];
  await page.route('/api/file/**', (route) => {
    const request = route.request();
    const { pathname, searchParams } = new URL(request.url());
    const query = Object.fromEntries(searchParams);
    const result = (items) => route.fulfill({ json: { items, total: items.length } });
    if (pathname === '/api/file/directories') return result(directories.filter((d) =>
      d.parentId === (query.parentId ?? null) && (!query.name || query.name === d.name)));
    if (pathname.endsWith('/path')) {
      const dir = directories.find((d) => pathname.includes(d.id));
      return route.fulfill({ json: dir.parentId ? [directories[0], dir] : [dir] });
    }
    if (pathname === '/api/file/files') {
      queries.push(query);
      return result(query.directoryId === root ? [] : files);
    }
    return route.fulfill({ status: 404 });
  });
  await page.goto('/', { waitUntil: 'domcontentloaded' });
  await page.locator('#app').getByText('切换应用').first().waitFor({ timeout: 120_000 });
  page.setDefaultTimeout(9000);
  return { page, queries };
}

test('默认全部文件按 ID 展示同名副本，工作台仍保留原入口', async (t) => {
  const { page, queries } = await openExplorer(t);
  await row(page, '检测报告.pdf').first().waitFor();
  assert.equal(await row(page, '检测报告.pdf').count(), 2);
  assert.equal(queries[0].sort, 'modified');
  assert.equal(queries.length, 1);
  await page.getByRole('link', { name: '文件工作台' }).click();
  await button(page, '查看工作台详情').waitFor();
});

test('输入虚拟路径，恢复目录与切换视图，支持前进、后退和向上', async (t) => {
  const { page, queries } = await openExplorer(t);
  const address = page.getByRole('textbox', { name: '虚拟路径' });
  await address.fill('/生产文件/一号车间');
  await address.press('Enter');
  const tree = page.getByRole('navigation', { name: '文件目录' });
  const current = tree.locator('[aria-current=location]');
  await current.getByText('一号车间').waitFor();
  assert.equal(queries.at(-1).directoryId, folder);
  await page.reload({ waitUntil: 'domcontentloaded' });
  await current.getByText('一号车间').waitFor({ timeout: 60_000 });
  assert.equal(await address.inputValue(), '/生产文件/一号车间');
  await button(page, '上一级').click();
  await row(page, '一号车间').waitFor();
  await button(page, '后退').click();
  await row(page, '质量汇总.xlsx').waitFor();
  await button(page, '前进').click();
  await row(page, '一号车间').dblclick();
  await row(page, '质量汇总.xlsx').waitFor();
  await button(page, '列表').click();
  assert.equal(await row(page, '质量汇总.xlsx').getByText('V2').isVisible(), false);
  await button(page, '大图标').click();
  const icon = row(page, '质量汇总.xlsx').locator('svg').first();
  assert.ok((await icon.boundingBox()).height >= 40);
  await button(page, '详细信息视图').click();
  await row(page, '质量汇总.xlsx').getByText('V2').waitFor();
  if (process.env.FILE_SCREENSHOT) await page.screenshot({ path: process.env.FILE_SCREENSHOT });
  await page.route('/api/file/directories/*/path', (r) => r.fulfill({ status: 404 }));
  await page.reload({ waitUntil: 'domcontentloaded' });
  await row(page, '质量汇总.xlsx').waitFor({ timeout: 60_000 });
  assert.equal(queries.at(-1).directoryId, undefined);
});

test('Ctrl、Shift 多选，F2 重命名后读取失败仅重试列表', async (t) => {
  const { page } = await openExplorer(t);
  const first = row(page, '检测报告.pdf').first();
  await first.click();
  await row(page, '产线布局').click({ modifiers: ['ControlOrMeta'] });
  assert.equal(await page.getByRole('listbox').getByRole('option', { selected: true }).count(), 2);
  await first.click();
  await row(page, '产线布局').click({ modifiers: ['Shift'] });
  assert.equal(await page.getByRole('listbox').getByRole('option', { selected: true }).count(), 3);
  await first.click();
  await page.keyboard.press('F2');
  const dialog = page.getByRole('dialog');
  const save = dialog.getByRole('button', { name: /保\s*存/ });
  await save.click({ trial: true });
  const field = dialog.getByRole('textbox');
  assert.equal(await field.inputValue(), '检测报告.pdf');
  await field.fill('复检.pdf');
  const writes = [];
  await page.route('/api/file/files/' + id(10), route => {
    const request = route.request();
    writes.push([request.method(), request.postDataJSON(), request.headers()['x-nexus-csrf']]);
    return route.fulfill({ json: { ...files[0], fileName: '复检.pdf' } });
  });
  await page.route('/api/file/files?*', r => r.fulfill({ status: 503 }), { times: 1 });
  await save.click();
  await button(page, '重试读取').click();
  await first.waitFor();
  assert.deepEqual(writes, [['PATCH', { name: '复检.pdf' }, '1']]);
});

test('右键关联、剪切粘贴、复制标签、拖拽和移除仅调整手动来源', async (t) => {
  const { page } = await openExplorer(t);
  const source = row(page, '质量汇总');
  const address = page.getByRole('textbox', { name: '虚拟路径' });
  const tree = page.getByRole('navigation', { name: '文件目录' });
  const target = tree.getByText('检验记录');
  const open = async () => {
    await address.fill('/生产文件/一号车间');
    await address.press('Enter');
    await tree.locator('[aria-current=location]').getByText('一号车间').waitFor();
    await source.waitFor();
  };
  const base = '/api/file/files/' + id(11);
  const actions = [];
  await page.route(base + '/**', (r) => {
    const req = r.request();
    const path = new URL(req.url()).pathname.slice(base.length);
    actions.push([req.method(), path, req.postDataJSON()]);
    return path === '/copy' ? r.fulfill({ json: { ...files[1], fileId: id(80) } }) : r.fulfill({ status: 204 });
  });
  await open();
  await source.click({ button: 'right' });
  await button(page, '添加到其他目录').click();
  await target.click();
  await button(page, '粘贴').click();
  await page.getByText('已添加目录关联').waitFor();
  await open();
  await source.click();
  await page.keyboard.press('Control+x');
  await target.click();
  await button(page, '粘贴').click();
  await page.getByText('已移动手动关联').waitFor();
  await source.click();
  await page.keyboard.press('Control+c');
  await button(page, '粘贴').click();
  const dialog = page.getByRole('dialog');
  await dialog.getByText('生产文件').click();
  await dialog.getByRole('button', { name: /复\s*制/ }).click();
  await dialog.waitFor({ state: 'hidden' });
  await open();
  await source.dragTo(target);
  await page.waitForFunction(() => document.querySelectorAll('[role=option][aria-selected=true]').length === 0);
  await source.click({ button: 'right' });
  await button(page, '从目录移除').click();
  await page.getByText('已移除手动关联').waitFor();
  assert.deepEqual(actions, [
    ['PUT', '/directories/' + destination, null],
    ['POST', '/directories/' + folder + '/move', { directoryId: destination }],
    ['POST', '/copy', { directoryId: destination, tags: [{ name: '生产文件' }] }],
    ['POST', '/directories/' + folder + '/move', { directoryId: destination }],
    ['DELETE', '/directories/' + folder, null],
  ]);
});

test('Delete 移到回收站，快捷入口和菜单共用回收站，可恢复原文件', async (t) => {
  const { page } = await openExplorer(t);
  const actions = [];
  let deleted = false;
  await page.route('/api/file/recycle-bin**', r => {
    if (r.request().method() === 'POST') {
      actions.push(['POST', new URL(r.request().url()).pathname]);
      deleted = false;
      return r.fulfill({ status: 204 });
    }
    const items = deleted ? [{ id: id(10), name: files[0].fileName, version: 1, deletedAt: files[0].modifiedAt }] : [];
    return r.fulfill({ json: { items, total: items.length } });
  });
  await page.route('/api/file/files/' + id(10), r => {
    deleted = true;
    actions.push([r.request().method(), new URL(r.request().url()).pathname]);
    return r.fulfill({ status: 204 });
  });
  await row(page, '检测报告').first().click();
  await page.keyboard.press('Delete');
  await button(page, '移入回收站').click();
  await page.getByText('已移入回收站').waitFor();
  await page.getByRole('link', { name: '回收站', exact: true }).click();
  await page.getByRole('row').filter({ hasText: '检测报告' }).waitFor({ timeout: 30_000 });
  assert.ok(page.url().endsWith('#/recycle-bin'));
  await button(page, '恢复文件').click();
  await page.getByText('回收站为空').filter({ visible: true }).first().waitFor();
  assert.deepEqual(actions, [['DELETE', '/api/file/files/' + id(10)], ['POST', '/api/file/recycle-bin/' + id(10) + '/restore']]);
});

test('详情按需读取位置、操作记录和历史版本，固定版本下载并按当前版本恢复', async (t) => {
  const { page } = await openExplorer(t);
  const file = files[1];
  const base = '/api/file/files/' + file.fileId;
  const old = id(90);
  const calls = [];
  await page.route(base + '**', route => {
    const req = route.request();
    const path = new URL(req.url()).pathname.slice(base.length);
    calls.push([path, req.method(), req.postDataJSON()]);
    if (!path) return route.fulfill({ json: { ...file, description: '复核记录', properties: { device: '设备01' }, creationTime: file.modifiedAt } });
    if (path.endsWith('/restore')) return route.fulfill({ json: { ...file, version: 3, versionId: id(91) } });
    const pages = {
      '/history': [{ id: id(92), operation: 'TagAdded', occurredAt: file.modifiedAt }],
      '/sources': [{ directoryId: root, directoryName: '生产文件', sourceType: 'Manual' }],
      '/versions': [{ version: 1, versionId: old, description: '第一版说明', size: 3, creationTime: file.modifiedAt, originalFileName: '原文件.xlsx' }],
    };
    return route.fulfill({ json: { items: pages[path], total: pages[path].length } });
  });
  await row(page, '质量汇总').click();
  await button(page, '详细信息').click();
  await page.getByText('复核记录').waitFor();
  await page.getByText('设备01', { exact: false }).waitFor();
  assert.deepEqual(calls, [['', 'GET', null]]);
  await button(page, '操作记录').click();
  await page.getByText('添加标签').waitFor();
  await button(page, '历史版本').click();
  await page.getByText('第一版说明').waitFor();
  assert.equal(await page.getByRole('link', { name: '下载 V1' }).getAttribute('href'), base + '/versions/' + old + '/download');
  await button(page, '恢复 V1').click();
  await button(page, '生成新版本').click();
  await page.getByText('已恢复为新版本').waitFor();
  assert.deepEqual(calls.find(c => c[1] === 'POST'), ['/versions/' + old + '/restore', 'POST', { baseVersion: 2 }]);
});

test('内部链接沿用登录后入口，可定位非当前页文件与打开所在位置', async t => {
  const { page, queries } = await openExplorer(t);
  const file = { ...files[0], fileId: id(89), fileName: '归档单.pdf', properties: {}, creationTime: files[0].modifiedAt };
  await page.route('/api/file/files/' + file.fileId, r => r.fulfill({ json: file }));
  await page.route('/api/file/files/' + file.fileId + '/sources**', r => r.fulfill({ json: { total: 1,
    items: [{ directoryName: '检验记录', directoryId: destination, sourceType: 'Manual' }] } }));
  await page.goto('/#/explorer?fileId=' + file.fileId);
  const panel = page.getByRole('complementary', { name: '文件详情' });
  await panel.getByText('归档单.pdf').waitFor({ timeout: 12_000 });
  assert.equal(await panel.getByRole('link', { name: '内部链接' }).getAttribute('href'), '#/explorer?fileId=' + file.fileId);
  await button(page, '所属目录').click();
  await panel.getByText('手动关联').waitFor();
  await panel.getByText('检验记录').click();
  await page.getByRole('navigation', { name: '文件目录' }).locator('[aria-current=location]').getByText('检验记录').waitFor();
  await row(page, '质量汇总').waitFor();
  assert.equal(queries.at(-1).directoryId, destination);
});
