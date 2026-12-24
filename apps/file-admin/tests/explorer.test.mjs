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

test('扫码回车保留原值，默认搜索目录子树并可切到全部文件', async (t) => {
  const { page, queries } = await openExplorer(t);
  const address = page.getByRole('textbox', { name: '虚拟路径' });
  await address.fill('/生产文件/一号车间');
  await address.press('Enter');
  await page.getByRole('navigation', { name: '文件目录' }).locator('[aria-current=location]').waitFor();
  const scan = page.getByRole('textbox', { name: '搜索文件' });
  await scan.fill('工单:WO/2026/001');
  const request = page.waitForResponse(r => new URL(r.url()).searchParams.has('q'));
  await scan.press('Enter');
  await request;
  assert.equal(queries.at(-1).q, '工单:WO/2026/001');
  assert.equal(queries.at(-1).directoryId, folder);
  assert.equal(queries.at(-1).includeDescendants, 'true');
  await row(page, '产线布局').click();
  assert.equal(await button(page, '移除手动关联').isDisabled(), true);
  assert.equal(await button(page, '剪切').isDisabled(), true);
  await page.getByLabel('搜索范围').selectOption('all');
  const all = page.waitForResponse(r => new URL(r.url()).searchParams.has('q') && !new URL(r.url()).searchParams.has('directoryId'));
  await scan.press('Enter');
  await all;
  await button(page, '清除搜索').click();
  await button(page, '清除搜索').waitFor({ state: 'hidden' });
  await row(page, '产线布局').waitFor();
  assert.equal(queries.at(-1).directoryId, folder);
  assert.equal(queries.at(-1).q, undefined);
});

test('高级筛选提交多项标签、类型、扩展名、大小、时间和来源', async (t) => {
  const { page } = await openExplorer(t);
  await row(page, '产线布局').waitFor();
  await button(page, '高级筛选').click();
  const dialog = page.getByRole('dialog');
  // 等待打开时的重置与回填结束，避免浏览器自动填值落在禁止交互阶段。
  await dialog.locator('button:enabled').filter({ hasText: '应用筛选' }).waitFor();
  await dialog.getByPlaceholder('每行一项，如生产文件或工单:WO/01').fill('生产文件\n工单:WO/01');
  await dialog.getByText('任一满足').click();
  await dialog.getByPlaceholder('如 pdf,txt').fill('pdf,txt');
  await dialog.getByPlaceholder('如 application/pdf').fill('application/pdf');
  await dialog.getByPlaceholder('如检测报告').fill('报告');
  await dialog.getByPlaceholder('如产线 A').fill('车间');
  await dialog.getByPlaceholder('最小字节数').fill('10');
  await dialog.locator('input[type="datetime-local"]').first().fill('2026-01-01T00:00');
  const query = page.waitForRequest(r => new URL(r.url()).searchParams.has('tag'));
  await dialog.getByRole('button', { name: /应用筛选/ }).click();
  const params = new URL((await query).url()).searchParams;
  assert.deepEqual(params.getAll('tag'), ['生产文件', '工单:WO/01']);
  assert.deepEqual(params.getAll('extensions'), ['pdf', 'txt']);
  assert.equal(params.get('tagMode'), 'OR');
  assert.equal(params.get('fileName'), '报告');
  assert.equal(params.get('source'), '车间');
  assert.equal(params.get('minSize'), '10');
  assert.equal(params.get('contentType'), 'application/pdf');
  assert.match(params.get('createdFrom'), /Z$/);
});

test('批量操作区分当前页和全部匹配，关联、移动、标签及删除后查看失败明细', async (t) => {
  const { page } = await openExplorer(t);
  await row(page, '产线布局').waitFor();
  const writes = [];
  await page.route('/api/file/tasks/**', route => {
    const req = route.request();
    if (req.method() === 'POST') {
      writes.push([req.postDataJSON(), req.headers()['x-nexus-csrf']]);
      return route.fulfill({ status: 202, json: { taskId: id(99) } });
    }
    if (req.url().includes('/failures')) return route.fulfill({ json: {
      items: [{ fileId: id(77), error: 'Nexus.File:FileMissing' }], total: 1,
    } });
    const failed = writes.at(-1)[0].operation === 'Delete';
    return route.fulfill({ json: { id: id(99), status: failed ? 'Failed' : 'Completed',
      processed: 2, failed: failed ? 1 : 0 } });
  });
  const scan = page.getByLabel('搜索文件');
  await page.route('/api/file/files?*', r => r.fulfill({ json: { total: 21, items: files.slice(0, 2) } }));
  await scan.fill('工单:WO/01');
  await scan.press('Enter');
  await page.getByText(/共 21 项/).waitFor();
  const dialog = page.getByRole('dialog');
  const run = async (label, scope, extra) => {
    await button(page, '批量操作').click();
    await dialog.getByText(new RegExp('^' + scope)).click();
    await dialog.getByText(label, { exact: true }).click();
    if (extra) await extra();
    await dialog.getByRole('button', { name: '确认执行' }).click();
    await dialog.waitFor({ state: 'hidden' });
    await page.getByText(/已处理 2/).first().waitFor();
  };
  const target = () => dialog.getByPlaceholder('目标目录绝对路径').fill('/检验记录');
  await run('添加关联', '当前页', target);
  assert.deepEqual(writes.at(-1), [{ operation: 'Link', directoryId: destination, fileIds: [id(10), id(11)] }, '1']);
  await run('移动', '全部匹配', async () => {
    await dialog.getByPlaceholder('原目录绝对路径').fill('/生产文件');
    await target();
  });
  const matching = writes.at(-1)[0].matching;
  assert.equal(matching.q, '工单:WO/01');
  assert.equal(matching.page, undefined);
  assert.deepEqual(writes.at(-1)[0], { operation: 'Move', fromDirectoryId: root, directoryId: destination, matching });
  for (const [label, operation] of [['添加标签', 'AddTags'], ['移除标签', 'RemoveTags']]) {
    await run(label, '全部匹配', () => dialog.getByPlaceholder('每行一个标签或分类:原值').fill('生产文件\n工单:A/B'));
    assert.deepEqual(writes.at(-1)[0], { operation, matching, tags: [{ name: '生产文件' }, { name: '工单', value: 'A/B' }] });
  }
  await run('删除文件', '全部匹配');
  assert.deepEqual(writes.at(-1)[0], { operation: 'Delete', matching });
  await page.getByText(/Nexus.File:FileMissing/).waitFor();
  assert.equal(writes.length, 5);
});

test('批量下载从已选文件或全部匹配分页发起同源版本下载', async (t) => {
  const { page } = await openExplorer(t);
  await row(page, '产线布局').waitFor();
  const rows = Array.from({ length: 21 }, (_, i) => ({
    ...files[0], fileId: id(100 + i), versionId: id(200 + i), fileName: '报告' + (i + 1) + '.pdf',
  }));
  const pages = [];
  await page.route('/api/file/files?*', r => {
    const query = new URL(r.request().url()).searchParams;
    const start = (Number(query.get('page')) - 1) * 20;
    pages.push([query.get('q'), start]);
    return r.fulfill({ json: { total: rows.length, items: rows.slice(start, start + 20) } });
  });
  const downloads = [];
  page.on('download', item => downloads.push(new URL(item.url()).pathname));
  await page.route('/api/file/files/**/download', r => {
    return r.fulfill({ headers: { 'Content-Disposition': 'attachment; filename="report.pdf"' }, body: 'test' });
  });
  const scan = page.getByLabel('搜索文件');
  await scan.fill('报告');
  await scan.press('Enter');
  await row(page, '报告2.pdf').click();
  const dialog = page.getByRole('dialog');
  const run = async all => {
    await button(page, '批量操作').click();
    if (all) await dialog.getByText(/^全部匹配/).click();
    await dialog.getByText('下载文件', { exact: true }).click();
    await dialog.getByRole('button', { name: '确认执行' }).click();
    await dialog.waitFor({ state: 'hidden' });
  };
  await Promise.all([page.waitForEvent('download', { timeout: 30_000 }), run(false)]);
  const path = f => '/api/file/files/' + f.fileId + '/versions/' + f.versionId + '/download';
  assert.deepEqual(downloads, [path(rows[1])]);
  const last = page.waitForEvent('download', { predicate: r => r.url().endsWith(path(rows[20])), timeout: 30_000 });
  await run(true);
  await last;
  await page.getByText('已发起 21 个下载').waitFor({ timeout: 30_000 });
  assert.deepEqual(downloads.slice(1), rows.map(path));
  assert.deepEqual(pages.at(-1), ['报告', 20]);
});

test('回收站批量恢复当前页与全部匹配，查询失败只重试读取', async (t) => {
  const { page } = await openExplorer(t);
  const requests = [];
  const items = files.slice(0, 2).map(f => ({ id: f.fileId, name: f.fileName, version: f.version, deletedAt: f.modifiedAt }));
  let failed = false;
  let total = 23;
  await page.route('/api/file/recycle-bin**', r => r.fulfill({ json: { items, total } }));
  await page.route('/api/file/tasks/**', r => {
    if (r.request().method() === 'POST') {
      requests.push(r.request().postDataJSON());
      return r.fulfill({ status: 202, json: { taskId: id(98) } });
    }
    if (!failed) { failed = true; return r.fulfill({ status: 503 }); }
    total = requests.length === 1 ? 21 : 0;
    return r.fulfill({ json: { status: 'Completed', processed: total ? 2 : 21, failed: 0 } });
  });
  await page.getByRole('link', { name: '回收站', exact: true }).click();
  await page.getByRole('row').filter({ hasText: '质量汇总' }).waitFor({ timeout: 30_000 });
  await button(page, '批量恢复').click();
  const dialog = page.getByRole('dialog');
  await dialog.getByText(/^当前页/).click();
  await dialog.getByRole('button', { name: '确认执行' }).click();
  await button(page, '重试读取进度').click();
  await page.getByText('共 21 项').first().waitFor();
  await button(page, '批量恢复').click();
  await dialog.getByText(/^全部匹配/).click();
  await dialog.getByRole('button', { name: '确认执行' }).click();
  await page.getByText(/已处理 21/).waitFor();
  assert.deepEqual(requests, [
    { operation: 'Restore', fileIds: [id(10), id(11)] },
    { operation: 'Restore', matching: {} },
  ]);
});
