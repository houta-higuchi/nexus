import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { mkdir, mkdtemp, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';

import { chromium } from 'playwright-core';
import { openPage } from './browser.mjs';

const owner = randomUUID();
const target = randomUUID();
const fileId = randomUUID();
const button = (scope, name) => scope.getByRole('button', { name, exact: true });
const row = (page, name) => page.getByRole('listitem').filter({ hasText: name });
const session = (status, uploadId = randomUUID(), receivedParts = []) => ({
  status, uploadId, partSize: 3, receivedParts, expiresAt: '2027-02-10T10:00:00Z',
});
const result = { status: 'Completed', fileId, version: 1, fileName: 'report.pdf', size: 3 };
const json = (route, body, status = 200) => route.fulfill({ status, json: body });
const error = (route, status, code) => json(route, { error: { message: code, code: 'Nexus.File:' + code } }, status);
const empty = route => route.fulfill({ status: 204 });

async function connect(page, handle, userId = owner) {
  await page.route('**/bff/user', route => json(route, {
    userId, username: 'alice', realName: '林晓', roles: [], permissions: ['File.Access'],
  }));
  await page.route('**/bff/activity', empty);
  await page.route('/api/file/**', async route => {
    const req = route.request();
    if (req.method() !== 'GET') assert.equal(req.headers()['x-nexus-csrf'], '1');
    const { pathname, searchParams } = new URL(req.url());
    const path = pathname.slice('/api/file/'.length);
    const response = handle(route, path, req, searchParams);
    if (response) return response;
    if (path === 'files' || path === 'directories') return json(route, { items: [], total: 0 });
    if (path === 'files/' + fileId) return json(route, { ...result, tags: [], properties: {}, extension: '.pdf' });
    return error(route, 404, 'UploadMissing');
  });
}

async function visit(page, url = '/#/transfers') {
  await page.goto(url, { waitUntil: 'domcontentloaded' });
  await page.getByText('切换应用').first().waitFor({ timeout: 120_000 });
  page.setDefaultTimeout(15_000);
}

async function start(page, files, tags = '') {
  const dialog = page.getByRole('dialog');
  await page.locator(typeof files === 'string' ? 'input[webkitdirectory]' : 'input[multiple]').first().setInputFiles(files);
  if (tags) await dialog.getByPlaceholder('每行一个，例如生产文件或条码:123').fill(tags);
  await button(dialog, '开始上传').click();
}

test('文件夹在当前目录逐级精确复用与创建，统一标签，仅重试失败项', async t => {
  const page = await openPage(t);
  const base = await mkdtemp(join(tmpdir(), 'batch-'));
  t.after(() => rm(base, { recursive: true, force: true }));
  const folder = join(base, 'Reports');
  await mkdir(join(folder, 'WO', '001'), { recursive: true });
  await writeFile(join(folder, 'WO', '001', 'a.pdf'), 'abc');
  await writeFile(join(folder, 'b.pdf'), 'xyz');
  const root = { id: target, parentId: null, name: '生产文件' };
  const reports = { id: randomUUID(), parentId: target, name: 'Reports' };
  const dirs = [root, reports, { id: randomUUID(), parentId: reports.id, name: 'wo' }];
  const requests = new Map();
  const parts = [];
  const commits = [];
  await connect(page, (route, path, req, query) => {
    if (path === 'directories') {
      if (req.method() === 'POST') {
        const saved = { id: randomUUID(), ...req.postDataJSON() };
        dirs.push(saved);
        return json(route, saved);
      }
      const items = dirs.filter(d => d.parentId === query.get('parentId') && (!query.has('name') || query.get('name') === d.name));
      return json(route, { items, total: items.length });
    }
    if (path.endsWith('/path')) return json(route, [root]);
    if (path === 'uploads') {
      const initial = session('Uploading');
      requests.set(initial.uploadId, req.postDataJSON());
      return json(route, initial);
    }
    if (path.startsWith('uploads/')) {
      const [, id, action] = path.split('/');
      const name = requests.get(id).originalFileName;
      if (action === 'parts') {
        assert.equal(req.headers()['content-type'], 'application/octet-stream');
        parts.push(req.postData());
        if (name === 'a.pdf' && parts.filter(p => p === 'abc').length === 1) return error(route, 503, 'UploadUnavailable');
        return empty(route);
      }
      if (action === 'complete') {
        commits.push(name);
        return json(route, { ...result, fileId: randomUUID(), fileName: name });
      }
      return json(route, session('Uploading', id));
    }
  });
  await visit(page, '/#/explorer');
  await page.getByRole('navigation', { name: '文件目录' }).getByText('生产文件').click();
  await page.locator('[aria-current=location]').getByText('生产文件').waitFor();
  await button(page, '上传').click();
  await start(page, folder, '生产文件\n条码:Ab/C');
  await row(page, 'Reports/b.pdf').getByText('定位文件').waitFor();
  await row(page, 'Reports/WO/001/a.pdf').getByText(/UploadUnavailable/).waitFor();
  await button(page, '仅重试失败项').click();
  await row(page, 'a.pdf').getByText('定位文件').waitFor();
  assert.equal(dirs.length, 5);
  assert.deepEqual(dirs.slice(3).map(d => [d.name, d.parentId]), [['WO', reports.id], ['001', dirs[3].id]]);
  assert.equal(new Set([...requests.values()].map(r => r.metadata.requestId)).size, 2);
  for (const { originalFileName, fileSize, metadata } of requests.values()) {
    assert.equal(fileSize, 3);
    assert.ok(metadata.requestId);
    assert.equal(metadata.directoryId, originalFileName === 'a.pdf' ? dirs[4].id : reports.id);
    assert.deepEqual(metadata.tags, [{ name: '生产文件' }, { name: '条码', value: 'Ab/C' }]);
  }
  assert.deepEqual(parts.sort(), ['abc', 'abc', 'xyz']);
  assert.deepEqual(commits, ['b.pdf', 'a.pdf']);
});

const local = (name = 'report.pdf', bytes = 'abcdefghi') => ({
  name, mimeType: 'application/pdf', buffer: Buffer.from(bytes),
});

test('批量上传暂停后核实会话只补传缺片，取消独立文件，完成定位', async t => {
  const page = await openPage(t);
  const first = randomUUID();
  const second = randomUUID();
  const writes = [];
  let accepted = [];
  let hold;
  const blocked = new Promise(resolve => { hold = resolve });
  await connect(page, (route, path, req) => {
    if (path === 'uploads') return json(route, session('Uploading', req.postDataJSON().originalFileName === 'report.pdf' ? first : second));
    if (path.endsWith('/parts/1')) {
      writes.push(req.postData());
      return blocked.then(() => empty(route));
    }
    if (path.endsWith('/parts/2')) {
      writes.push(req.postData());
      return empty(route);
    }
    if (path === 'uploads/' + first) return json(route, session('Uploading', first, accepted));
    if (path === 'uploads/' + second && req.method() === 'DELETE') {
      writes.push('cancel');
      return empty(route);
    }
    if (path === 'uploads/' + second) return json(route, session('Uploading', second));
    if (path === 'uploads/' + first + '/complete') return json(route, { ...result, size: 9 });
  });
  await visit(page);
  const a = row(page, 'report.pdf');
  const b = row(page, 'other.pdf');
  const nextPart = page.waitForRequest('**/uploads/' + second + '/parts/1');
  const firstPart = page.waitForRequest('**/uploads/' + first + '/parts/1');
  await start(page, [local(), local('other.pdf', 'jkl')]);
  await firstPart;
  await button(a, '暂停').click();
  await a.getByText('已暂停').waitFor();
  await nextPart;
  await button(b, '取消').click();
  await b.getByText('已取消').waitFor();
  hold();
  accepted = [{ start: 1, end: 1 }, { start: 3, end: 3 }];
  await button(a, '继续').click();
  await a.getByText('定位文件').click();
  await page.getByRole('complementary', { name: '文件详情' }).getByText('report.pdf').first().waitFor();
  assert.ok(page.url().endsWith('/#/explorer?fileId=' + fileId));
  assert.deepEqual(writes, ['abc', 'jkl', 'cancel', 'def']);
});

test('刷新及重启后按用户恢复，拒绝同名同长不同正文，只补传缺失分片', async t => {
  const base = await openPage(t);
  const baseURL = (await base.request.get('/favicon.ico')).url();
  const profile = await mkdtemp(join(tmpdir(), 'transfer-profile-'));
  const id = randomUUID();
  const parts = [];
  let context;
  t.after(async () => {
    await context?.close();
    await rm(profile, { recursive: true, force: true });
  });
  async function launch() {
    context = await chromium.launchPersistentContext(profile, {
      baseURL, ...(process.env.CHROME_PATH ? { executablePath: process.env.CHROME_PATH } : { channel: 'chrome' }),
    });
    const page = await context.newPage();
    await connect(page, (route, path, req) => {
      if (path === 'uploads') return json(route, session('Uploading', id));
      if (path === 'uploads/' + id) return json(route, session('Uploading', id, [{ start: 1, end: 1 }]));
      if (path.includes('/parts/')) {
        parts.push(req.postData());
        if (parts.length === 2) return route.abort();
        return empty(route);
      }
      if (path.endsWith('/complete')) return json(route, { ...result, size: 9 });
    });
    await visit(page);
    return page;
  }
  let page = await launch();
  await start(page, [local()]);
  await row(page, 'report.pdf').getByText('上传失败').waitFor();
  await page.reload({ waitUntil: 'domcontentloaded' });
  await button(row(page, 'report.pdf'), '重选原文件').waitFor({ timeout: 60_000 });
  await context.close();
  page = await launch();
  const record = row(page, 'report.pdf');
  const choose = record.locator('input[type=file]');
  await choose.setInputFiles(local('report.pdf', 'abcdefxyz'));
  await record.getByText(/文件内容不符/).waitFor();
  await choose.setInputFiles(local());
  await record.getByText('定位文件').waitFor();
  assert.deepEqual(parts, ['abc', 'def', 'def', 'ghi']);
  await connect(page, () => {}, randomUUID());
  await page.reload({ waitUntil: 'domcontentloaded' });
  await button(page, '上传文件').waitFor({ timeout: 60_000 });
  assert.equal(await record.count(), 0);
});

test('追加版本等异步合并结果，冲突须确认最新基础版本后仅提交修正', async t => {
  const page = await openPage(t);
  const id = randomUUID();
  const file = { ...result, tags: [], version: 3, properties: {}, extension: '.pdf', modifiedAt: '2026-12-01T00:00:00Z' };
  let conflict = false;
  let merged = false;
  let creation;
  const writes = [];
  const merging = session('Merging', id, [{ start: 1, end: 1 }]);
  const mergedState = { ...session('Merged', id, [{ start: 1, end: 1 }]), completionError: 'Nexus.File:VersionConflict' };
  await connect(page, (route, path, req) => {
    if (path === 'files') return json(route, { items: [file], total: 1 });
    if (path === 'files/' + fileId) return json(route, { ...file, version: conflict ? 4 : 3 });
    if (path === 'uploads') {
      creation = req.postDataJSON();
      return json(route, session('Uploading', id));
    }
    if (path.includes('/parts/')) {
      writes.push(req.postData());
      return empty(route);
    }
    if (path.endsWith('/complete')) {
      writes.push('complete');
      merged = true;
      return json(route, conflict ? { ...result, version: 5 } : merging, conflict ? 200 : 202);
    }
    if (path.endsWith('/metadata')) {
      writes.push(req.postDataJSON());
      return json(route, mergedState);
    }
    if (path === 'uploads/' + id && merged) return json(route, conflict ? mergedState : merging);
  });
  await visit(page, '/#/explorer');
  await page.getByRole('option').filter({ hasText: 'report.pdf' }).click();
  await button(page, '追加版本').click();
  await page.locator('input[type=file]').first().setInputFiles(local('v4.pdf', '123'));
  const dialog = page.getByRole('dialog');
  await dialog.getByText(/report.pdf.*V3/).waitFor();
  await dialog.getByPlaceholder('本次版本说明').fill('复核');
  await button(dialog, '开始上传').click();
  const item = row(page, 'v4.pdf');
  await item.getByText('正在处理').waitFor();
  assert.equal(await item.getByText('定位文件').count(), 0);
  assert.equal(creation.originalFileName, 'v4.pdf');
  assert.equal(creation.contentType, 'application/pdf');
  assert.deepEqual(creation.metadata, { fileId, baseVersion: 3, versionDescription: '复核', requestId: creation.metadata.requestId });
  conflict = true;
  await button(item, '确认基础版本').click();
  await dialog.getByText(/V3.*V4/).waitFor();
  assert.deepEqual(writes, ['123', 'complete']);
  await button(dialog, '确认并重试').click();
  await item.getByText('定位文件').waitFor();
  await item.getByText(/V5/).waitFor();
  assert.deepEqual(writes, ['123', 'complete', { baseVersion: 4 }, 'complete']);
});

test('普通上传响应丢失按请求找回，已合并内容修正标签和目录后提交，不重传原件', async t => {
  const page = await openPage(t);
  const id = randomUUID();
  const writes = [];
  let original;
  const removed = { id: randomUUID(), parentId: null, name: '原目录' };
  await connect(page, (route, path, req) => {
    if (path === 'directories/' + removed.id + '/path') {
      return original ? error(route, 404, 'DirectoryMissing') : json(route, [removed]);
    }
    if (path === 'files' && req.method() === 'POST') {
      assert.match(req.headers()['content-type'], /^multipart\/form-data; boundary=/);
      const form = req.postData();
      original = JSON.parse(form.match(/name="metadata"\r\n\r\n(.+)\r\n/)[1]);
      assert.match(form, /name="file"; filename="report.pdf"/);
      assert.ok(original.requestId);
      assert.equal(original.directoryId, removed.id);
      writes.push('form');
      return route.abort();
    }
    if (path.startsWith('uploads/by-request/')) {
      assert.equal(path, 'uploads/by-request/' + original.requestId);
      writes.push('lookup');
      return json(route, session('Merged', id));
    }
    if (path === 'uploads/' + id) return json(route, session('Merged', id));
    if (path.endsWith('/complete')) {
      writes.push('complete');
      if (writes.length === 3) return error(route, 404, 'DirectoryMissing');
      return json(route, result);
    }
    if (path === 'directories') {
      const items = [{ name: '新目录', parentId: null, id: target }];
      return json(route, { items, total: 1 });
    }
    if (path.endsWith('/metadata')) {
      assert.equal(req.method(), 'PATCH');
      writes.push(req.postDataJSON());
      return json(route, session('Merged', id));
    }
  });
  await visit(page, '/#/transfers?directoryId=' + removed.id);
  await page.locator('input[multiple]').first().setInputFiles(local('report.pdf', 'abc'));
  const dialog = page.getByRole('dialog');
  await dialog.getByText('普通上传', { exact: true }).click();
  await button(dialog, '开始上传').click();
  const item = row(page, 'report.pdf');
  await button(item, '重试').click();
  await item.getByText(/DirectoryMissing/).waitFor();
  await button(item, '修正元数据').click();
  await dialog.getByPlaceholder('绝对虚拟路径，留空清除目录').fill('/新目录');
  await dialog.getByPlaceholder('每行一个，例如生产文件或条码:123').fill('工单:ABC:23');
  await button(dialog, '修正并重试').click();
  await item.getByText('定位文件').waitFor();
  assert.deepEqual(writes, ['form', 'lookup', 'complete', { directoryId: target, tags: [{ name: '工单', value: 'ABC:23' }] }, 'complete']);
});

test('进度和速度按确认分片显示，过期记录不复活，筛选失败项后仅重试可恢复文件', async t => {
  const page = await openPage(t);
  const id = randomUUID();
  const ids = [];
  let hold;
  const blocked = new Promise(resolve => { hold = resolve });
  await connect(page, (route, path, req) => {
    if (path === 'uploads') {
      const body = req.postDataJSON();
      ids.push(body.metadata.requestId);
      return json(route, session('Uploading', id));
    }
    if (path.endsWith('/parts/2')) return blocked.then(() => empty(route));
    if (path.endsWith('/parts/1')) return empty(route);
    if (path === 'uploads/' + id) return json(route, session('Expired', id));
  });
  await visit(page);
  await start(page, [local()]);
  const item = row(page, 'report.pdf');
  await item.getByText(/3 B.*9 B/).waitFor();
  await item.getByText(/\d+.*B\/s/).waitFor();
  await button(item, '暂停').click();
  hold();
  await button(item, '继续').click();
  await item.getByText('已过期').waitFor();
  assert.ok(await button(page, '仅重试失败项').isDisabled());
  await page.getByRole('button', { name: /^上传失败/ }).click();
  assert.equal(await item.count(), 0);
  await page.getByRole('button', { name: /^全部传输/ }).click();
  await item.getByText('已过期').waitFor();
  assert.equal(ids.length, 1);
});

test('普通追加版本使用确认的基础版本，响应已丢失时重试仅找回结果', async t => {
  const page = await openPage(t);
  let requestId;
  const requests = [];
  await connect(page, (route, path, req) => {
    if (path === 'files' && req.method() === 'POST') {
      const form = req.postData();
      const metadata = JSON.parse(form.match(/name="metadata"\r\n\r\n(.+)\r\n/)[1]);
      requestId = metadata.requestId;
      assert.ok(requestId);
      assert.deepEqual(metadata, { requestId, fileId, baseVersion: 1, versionDescription: '正式版' });
      requests.push('form');
      return route.abort();
    }
    if (path === 'uploads/by-request/' + requestId) {
      requests.push('lookup');
      return json(route, { ...result, version: 2 });
    }
  });
  await visit(page, '/#/transfers?append=' + fileId);
  await page.locator('input[type=file]').first().setInputFiles(local('v2.pdf', '123'));
  const dialog = page.getByRole('dialog');
  await dialog.getByText('普通上传', { exact: true }).click();
  await dialog.getByPlaceholder('本次版本说明').fill('正式版');
  await button(dialog, '开始上传').click();
  const item = row(page, 'v2.pdf');
  await button(item, '重试').click();
  await item.getByText('定位文件').waitFor();
  await item.getByText('V2', { exact: true }).waitFor();
  assert.deepEqual(requests, ['form', 'lookup']);
});

test('服务端异步合并时取消，停止查询且不再提交', async t => {
  const page = await openPage(t);
  const id = randomUUID();
  const writes = [];
  await connect(page, (route, path, req) => {
    if (path === 'uploads') return json(route, session('Uploaded', id));
    if (path.endsWith('/complete')) {
      writes.push('complete');
      return json(route, session('Merging', id), 202);
    }
    if (path === 'uploads/' + id && req.method() === 'DELETE') {
      writes.push('delete');
      return empty(route);
    }
    if (path === 'uploads/' + id) return json(route, session('Merging', id));
  });
  await visit(page);
  await start(page, [local('empty.pdf', '')]);
  const item = row(page, 'empty.pdf');
  await item.getByText('正在处理').waitFor();
  await button(item, '取消').click();
  await item.getByText('已取消').waitFor();
  assert.deepEqual(writes, ['complete', 'delete']);
});

test('同步执行者失租显示中文错误，手动重试后提交且不再发片', async t => {
  const page = await openPage(t);
  const id = randomUUID();
  let submits = 0;
  await connect(page, (route, path) => {
    if (path === 'uploads') return json(route, session('Uploaded', id));
    if (path.endsWith('/complete')) {
      submits++;
      return submits === 1 ? json(route, session('Merging', id), 202) : json(route, result);
    }
    if (path === 'uploads/' + id)
      return json(route, { ...session('Merging', id), completionError: 'Nexus.File:UploadUnavailable' });
  });
  await visit(page);
  await start(page, [local('empty.pdf', '')]);
  const item = row(page, 'empty.pdf');
  await button(item, '重试').waitFor();
  assert.match(await item.innerText(), /存储或上传服务暂时不可用/);
  assert.equal(submits, 1);
  await button(item, '重试').click();
  await page.getByText('定位文件').waitFor();
  assert.equal(submits, 2);
});
