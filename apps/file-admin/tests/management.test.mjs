import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

const id = n => (0x37f959ec + n * 2173091).toString(16) + '-9a95-4fe1-97f3-' + String(n).padStart(12, '0');
const text = (page, name) => page.getByText(name, { exact: true }).first();
const row = (page, name) => page.locator('tr.vxe-body--row').filter({ hasText: name }).first();
const button = (page, name) => page.getByRole('button', { name: new RegExp('^' + name.split('').join('\\s*') + '$') }).first();
async function openAdmin(t, path, respond) {
  const page = await openPage(t);
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.route('**/bff/user', route => route.fulfill({ json: {
    userId: id(9), username: 'alice', realName: '林晓', roles: [], permissions: ['File.Access'],
  } }));
  await page.route('**/bff/activity', route => route.fulfill({ status: 204 }));
  await page.route('/api/file/**', route => {
    const request = route.request();
    const { pathname, searchParams } = new URL(request.url());
    const method = request.method();
    if (method !== 'GET') assert.equal(request.headers()['x-nexus-csrf'], '1');
    const result = respond(pathname.slice(10), method, request.postDataJSON(), Object.fromEntries(searchParams));
    if (typeof result?.status === 'number') return route.fulfill(result);
    if (result === undefined) return route.fulfill({ status: 204 });
    return route.fulfill({ json: Array.isArray(result) ? { items: result, total: result.length } : result });
  });
  await page.goto('/#/' + path, { waitUntil: 'domcontentloaded' });
  await text(page, '切换应用').waitFor({ timeout: 120_000 });
  page.setDefaultTimeout(12000);
  return page;
}

test('操作日志可按文件查询并显示文件名、动作和来源', async t => {
  const requests = [];
  const page = await openAdmin(t, 'operations', (path, method, _, query) => {
    assert.equal(path, 'files/operations');
    requests.push(query);
    return [{ id: id(2), operation: 'Renamed', fileId: id(1), name: '检验单.pdf', occurredAt: '2026-12-24T13:00:00Z' }];
  });
  await row(page, '检验单.pdf').getByText('重命名').waitFor();
  await page.getByPlaceholder('按文件 ID 查询').fill(id(1));
  await Promise.all([page.waitForResponse(r => r.url().includes('fileId=' + id(1))), button(page, '查询').click()]);
  assert.equal(requests.at(-1).fileId, id(1));
});

async function select(page, placeholder, value) {
  await page.locator('.ant-select-selector').filter({ hasText: placeholder }).click();
  await page.locator('.ant-select-item-option-content:visible').filter({ hasText: value }).first().click();
}

test('任务按类型、状态和创建时间查询，失败明细与重试、暂停、恢复、取消独立于传输列表', async t => {
  const task = { id: id(20), type: 'BatchFiles', operation: 'Move', status: 'Failed', canRetry: true,
    canPause: false, canCancel: false, processed: 10, total: 10, failed: 1, retryCount: 2,
    creationTime: '2026-12-24T01:00:00Z', startedAt: '2026-12-24T01:00:01Z' };
  const requests = [];
  const actions = [];
  const page = await openAdmin(t, 'tasks', (path, method, _, query) => {
    if (path === 'tasks') {
      requests.push(query);
      if (query.status) return task.status === query.status ? [task] : [];
      return [task, ...['Archive', 'Recalculate', 'Thumbnail', 'MergeTags', 'Cleanup', 'UploadMerge'].map((type, i) => ({
        ...task, id: id(23 + i), type, operation: undefined, total: null, processed: [1, 1450, 1, 28, 0, 0][i],
        status: ['Completed', 'Running', 'Completed', 'Paused', 'Pending', 'Failed'][i], failed: 0,
        canRetry: false, canPause: i === 1, canCancel: false, retryCount: i % 2,
        startedAt: i === 4 ? undefined : new Date(Date.UTC(2026, 11, 24, 0, 56 - i * 7)).toISOString(),
      }))];
    }
    if (path.endsWith('/failures')) return [{ fileId: id(5), error: 'Nexus.File:ManualSourceRequired' }];
    assert.equal(method, 'POST');
    const action = path.split('/').at(-1);
    actions.push(action);
    task.status = { retry: 'Pending', pause: 'Paused', resume: 'Pending', cancel: 'Cancelled' }[action];
    task.canRetry = false;
    task.canPause = task.status === 'Pending';
    task.canCancel = task.status !== 'Cancelled';
    task.failed = 0;
  });
  await text(page, '文件操作日志').waitFor();
  const current = row(page, '批量移动');
  await current.getByText('10 / 10').waitFor();
  if (process.env.FILE_ADMIN_SCREENSHOT) await page.screenshot({ path: process.env.FILE_ADMIN_SCREENSHOT });
  await select(page, '全部类型', '批量文件操作');
  await select(page, '全部状态', '执行失败');
  await page.getByLabel('创建起始').fill('2026-12-24T00:00');
  await page.getByLabel('截止前').fill('2026-12-25T00:00');
  await Promise.all([page.waitForResponse(r => r.url().includes('status=Failed')), button(page, '查询').click()]);
  assert.deepEqual(requests.at(-1), { page: '1', pageSize: '20', type: 'BatchFiles', status: 'Failed',
    from: new Date('2026-12-24T00:00').toISOString(), to: new Date('2026-12-25T00:00').toISOString() });
  await button(current, '详情').click();
  await text(page, '需要先建立手动关联。').waitFor();
  await button(page, '关闭详情').click();
  await button(page, '重置').click();
  await text(page, '全部状态').waitFor();
  for (const label of ['重试', '暂停', '恢复', '取消']) {
    await button(current, label).click();
    if (label === '取消') {
      await page.getByText(/取消后保留已提交批次/).waitFor();
      await button(page, '确认取消').click();
    }
  }
  await current.getByText('已取消').waitFor();
  assert.deepEqual(actions, ['retry', 'pause', 'resume', 'cancel']);
  assert.equal(await page.getByRole('button', { name: '继续上传' }).count(), 0);
});

test('存储编辑不回显密钥，保留与轮换凭据，测试连接、默认切换、排空、只读和统计', async t => {
  const instance = { id: id(6), name: '归档中心', location: 'archive', provider: 'S3', status: 'Enabled',
    isDefault: false, objectCount: 1201, usedBytes: 1073741824 };
  const writes = [];
  const page = await openAdmin(t, 'storages', (path, method, data) => {
    if (method === 'GET') return [instance];
    writes.push([method, path, data]);
    if (path.endsWith('default')) instance.isDefault = true;
    if (data?.name) instance.name = data.name;
    if (data?.status) instance.status = data.status;
  });
  const dialog = page.getByRole('dialog');
  const current = row(page, '归档中心');
  await button(current, '编辑').click();
  await dialog.getByLabel('实例名称').fill('归档中心 A');
  await button(dialog, '保存').click();
  await row(page, '归档中心 A').waitFor();
  assert.deepEqual(writes[0], ['PUT', 'storages/' + instance.id, { name: '归档中心 A' }]);
  await button(current, '编辑').click();
  const fields = dialog.locator('input[type=password]');
  await fields.first().fill('new-key');
  await fields.last().fill('new-secret');
  await button(dialog, '保存').click();
  await dialog.waitFor({ state: 'hidden' });
  assert.deepEqual(writes[1][2], { name: '归档中心 A', accessKey: 'new-key', secretKey: 'new-secret' });
  await button(current, '编辑').click();
  await fields.last().waitFor();
  assert.equal(await fields.last().inputValue(), '');
  await button(dialog, '取消').click();
  await button(current, '测试连接').click();
  await text(page, '连接成功').waitFor();
  await button(current, '设为默认').click();
  await button(page, '确认切换').click();
  await text(current, '默认').waitFor();
  for (const [label, state] of [['开始排空', '排空中'], ['转为只读', '只读'], ['紧急停用', '已停用'], ['恢复读写', '可读写']]) {
    await button(current, label).click();
    await button(page, '确认变更').click();
    await text(current, state).waitFor();
  }
  assert.deepEqual(writes.slice(4).map(w => w[2].status), ['Draining', 'ReadOnly', 'Disabled', 'Enabled']);
  await text(page, '存储统计').click();
  await row(page, '归档中心').getByText('1.0 GiB').waitFor();
  await text(page, '1,201').waitFor();
});

const tags = [
  { id: id(1), name: '生产文件', type: 'Normal', isEnabled: true },
  { id: id(2), name: '工单', type: 'Category', isEnabled: true },
  { id: id(3), name: '旧文件', type: 'Normal', isEnabled: true },
];

test('标签合并保留启用和停用规则冲突，分类可新增和停用子标签', async t => {
  const values = [];
  const page = await openAdmin(t, 'tags', (path, method, data) => {
    if (path === 'archive-rules') return [];
    if (method === 'GET') return path === 'tags' ? tags : values;
    if (path.includes('merge')) {
      assert.equal(path, 'tags/' + id(3) + '/merge/' + id(1));
      return { status: 409, json: { error: { message: '合并冲突', code: 'Nexus.File:TagMergeConflict', data: { conflicts: [
        { id: id(51), name: '正在使用', isEnabled: true }, { id: id(52), name: '历史目录', isEnabled: false },
      ] } } } };
    }
    if (method === 'POST') {
      assert.equal(path, 'tags/' + id(2) + '/values');
      values.push({ id: id(4), tagId: id(2), value: data.value, isEnabled: true });
    } else Object.assign(values[0], data);
    return values[0];
  });
  await button(row(page, '旧文件'), '合并').click();
  const dialog = page.getByRole('dialog');
  await select(page, '选择目标普通标签', '生产文件');
  await button(dialog, '确认合并').click();
  await dialog.getByText('正在使用（启用）').waitFor();
  await dialog.getByText('历史目录（停用）').waitFor();
  await button(dialog, '取消').click();
  await button(row(page, '工单'), '子标签').click();
  await button(page, '新增子标签').click();
  await page.getByLabel('子标签值').fill('WO/2026/001');
  await button(dialog, '保存').click();
  const value = row(page, 'WO/2026/001');
  await button(value, '停用').click();
  await text(value, '已停用').waitFor();
  assert.equal(values[0].isEnabled, false);
  await text(page, '目录配置').click();
  await page.getByRole('heading', { name: '目录配置' }).waitFor();
});

test('规则编辑保留标签顺序，启停携带修订号，刷新失败只重读，归档异常关联规则、文件和任务', async t => {
  const rule = { id: id(10), name: '车间工单', rootDirectoryId: id(9), tagIds: [id(2), id(1)], isEnabled: true, revision: 2 };
  const folder = { id: id(9), name: '检测' };
  const writes = [];
  let fail = false;
  const page = await openAdmin(t, 'rules', (path, method, data) => {
    if (path === 'tags') return tags;
    if (path === 'directories') return [folder];
    if (path.endsWith('/path')) return { status: 200, json: [folder] };
    if (path.endsWith('exceptions')) return [{ ruleId: id(10), fileId: id(15), revision: 5, tagRevision: 7,
      error: 'MultipleCategories', taskId: id(60) }];
    if (method === 'PUT') {
      assert.equal(path, 'archive-rules/' + rule.id);
      writes.push(data);
      Object.assign(rule, data, { revision: rule.revision + 1 });
      fail = writes.length === 1;
      return rule;
    }
    if (fail) {
      fail = false;
      return { status: 503, json: { error: { message: '暂时不可用' } } };
    }
    return [rule];
  });
  const current = row(page, '车间工单');
  await text(current, '工单 → 生产文件').waitFor();
  await button(current, '停用').click();
  await button(page, '重试读取').click();
  await button(current, '启用').click();
  await text(current, '已启用').waitFor();
  await button(current, '编辑').click();
  await page.getByLabel('规则名称').fill('检测工单');
  await button(page, '保存').click();
  await row(page, '检测工单').waitFor();
  assert.deepEqual(writes.map(x => [x.isEnabled, x.revision]), [[false, 2], [true, 3], [true, 4]]);
  assert.deepEqual(writes[2].tagIds, [id(2), id(1)]);
  await text(page, '归档异常').click();
  const exception = row(page, '多个分类同时存在多个值');
  await exception.getByText(id(60)).waitFor();
  await exception.getByText(id(10)).waitFor();
  assert.match(await exception.getByRole('link').getAttribute('href'), /explorer.*000000000015/);
});

test('新增规则只提交根目录和按选择顺序排列的一级标签 ID', async t => {
  const rules = [];
  const page = await openAdmin(t, 'rules', (path, method, data) => {
    if (path === 'tags') return tags;
    if (path === 'directories') return [{ id: id(7), name: '产线' }];
    if (path.endsWith('/path')) return { status: 200, json: [{ id: id(7), name: '产线' }] };
    if (method === 'POST') {
      rules.push({ ...data, id: id(20), revision: 1 });
      return rules[0];
    }
    return rules;
  });
  await button(page, '新增规则').click();
  await page.getByLabel('规则名称').fill('工单归档');
  await page.getByLabel('根目录').fill('/产线');
  await select(page, '按路径顺序选择标签', '工单');
  await page.locator('.ant-select-item-option-content:visible').filter({ hasText: '生产文件' }).click();
  await page.getByLabel('规则名称').click();
  await button(page, '保存').click();
  await row(page, '工单归档').waitFor();
  assert.deepEqual(rules[0], { id: id(20), revision: 1, name: '工单归档', rootDirectoryId: id(7),
    tagIds: [id(2), id(1)], isEnabled: true });
});
