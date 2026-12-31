import assert from 'node:assert/strict';
import { fork } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { once } from 'node:events';
import test from 'node:test';
import { openAssistant } from './h5.mjs';

const button = (page, name) => page.getByRole('button', { name, exact: true });
const article = page => page.getByRole('article');
const waiting = '正在解析资料，可关闭页面';
const database = { timeout: 120000, skip: !process.env.ASSISTANT_TEST_DB && '需要临时 PostgreSQL' };

async function submit(page, text, action = '发送') {
  await page.getByLabel('输入问题').fill(text);
  await button(page, action).click();
}

async function myTasks(page) {
  await button(page, '打开菜单').tap();
  await page.getByRole('button', { name: /我的任务/ }).tap();
  return page.getByRole('dialog', { name: '我的任务' });
}

test('手机从我的任务回到电脑正在等待的原消息，只展开可见的处理阶段', database, async t => {
  const env = { ...process.env, ASSISTANT_TASK_SCOPE: randomUUID() };
  const { login } = await openAssistant(t, 'tasks', env);
  const desktop = await login({ width: 1280 });
  const text = '等待读取 A 和 B';
  await submit(desktop, text);
  await article(desktop).getByText(waiting).waitFor();
  const phone = await login();
  const tasks = await myTasks(phone);
  await tasks.getByText(text).waitFor();
  await tasks.getByRole('link', { name: '返回会话' }).click();
  await article(phone).getByText(waiting).waitFor();
  assert.equal(phone.url(), desktop.url());
  const details = article(phone).getByRole('group', { name: '任务进度' });
  assert.ok(await details.count(), '等待期间应能展开任务进度');
  const step = details.getByText('资料解析中，完成后将继续回答');
  assert.equal(await step.isVisible(), false);
  await details.getByText(waiting).tap();
  await step.waitFor();
  assert.equal((await details.innerText()).trim(), waiting + '\n资料解析中，完成后将继续回答');
  await button(phone, '停止任务').tap();
  await phone.getByText('停止请求已受理').waitFor();
  for (const page of [desktop, phone]) await article(page).getByText('任务已停止').waitFor();
});

test('关页后 Worker 重复通知只出现一个未读项，手机展开获准摘要，已读后两端都能定位原消息', database, async t => {
  const env = { ...process.env, ASSISTANT_TASK_SCOPE: randomUUID() };
  const { login, base } = await openAssistant(t, 'tasks', env);
  const desktop = await login({ width: 1280 });
  await submit(desktop, '等待读取个人会议材料');
  await article(desktop).getByText(waiting).waitFor();
  const url = desktop.url();
  await desktop.close();
  const worker = fork('services/ai-api/test/task-worker.mjs', ['ready'], {
    env, cwd: new URL('../../../nodejs/', import.meta.url), execArgv: [],
  });
  t.after(() => worker.kill());
  assert.deepEqual(await once(worker, 'exit'), [0, null]);
  const phone = await login({ url: base });
  const tasks = await myTasks(phone);
  const notice = tasks.getByText('任务已完成', { exact: true });
  await notice.waitFor();
  assert.equal(await notice.count(), 1);
  const summary = '合成会议清单、合成写作提纲';
  assert.equal(await tasks.getByText(summary).isVisible(), false, '默认收起结果');
  await tasks.getByText('结果摘要').tap();
  await tasks.getByText(summary).waitFor();
  await tasks.getByRole('link', { name: '返回会话' }).tap();
  await article(phone).getByText(summary).waitFor();
  assert.equal(phone.url(), url);
  const returned = await login({ width: 1280 });
  await button(returned, '我的任务').click();
  const dialog = returned.getByRole('dialog', { name: '我的任务' });
  await dialog.getByRole('link', { name: '返回会话' }).waitFor();
  assert.equal(await dialog.getByText('任务已完成', { exact: true }).count(), 0);
  await dialog.getByRole('link', { name: '返回会话' }).click();
  await article(returned).getByText(summary).waitFor();
  assert.equal(returned.url(), url);

  await button(returned, '退出登录').click();
  await button(returned, '陈晨').click();
  await button(returned, '我的任务').click();
  await dialog.getByText('暂无后台任务').waitFor();
  assert.doesNotMatch(await returned.locator('body').innerText(), /等待读取个人会议材料|合成会议清单|任务已完成/);
  assert.equal(await dialog.getByRole('link').count(), 0);
});

test('从手机补充和排队，两端按序生效，停止后迟到的回答不改变终态', async t => {
  const { login, backend } = await openAssistant(t);
  const desktop = await login({ width: 1280 });
  const started = once(backend, 'message');
  await submit(desktop, '等待会议');
  await started;
  await desktop.waitForURL(url => url.searchParams.has('branch'));
  const phone = await login({ url: desktop.url() });
  await button(phone, '停止任务').waitFor();
  await submit(phone, '换为计划', '立即补充');
  await phone.getByText('补充已受理').waitFor();
  for (const page of [phone, desktop]) {
    await article(page).getByText(/补充 · 换为计划/).waitFor();
    const progress = article(page).getByRole('group', { name: '任务进度' });
    assert.ok(await progress.count(), '执行中可以查看补充的处理状态');
    await progress.getByText('正在回答').click();
    await progress.getByText('已收到 1 条补充条件').waitFor();
  }
  await submit(phone, '等待排队的会议', '完成后发送');
  await phone.getByText('追问已排队').waitFor();
  const queued = once(backend, 'message');
  backend.send('继续');
  await queued;
  for (const page of [desktop, phone]) {
    await article(page).getByText('等待排队的会议', { exact: true }).waitFor();
    assert.match(await article(page).innerText(), /等待会议[\s\S]*可验证的结果[\s\S]*等待排队的会议/);
    assert.equal(await page.getByText('追问已排队').count(), 0, '已启动的执行不能继续显示排队回执');
  }
  await button(phone, '停止任务').tap();
  await phone.getByText('停止请求已受理').waitFor();
  for (const page of [desktop, phone]) await article(page).getByText('任务已停止').waitFor();
  backend.send('继续');
  for (const page of [desktop, phone]) {
    await page.reload();
    await article(page).getByText('任务已停止').waitFor();
    assert.doesNotMatch(await article(page).innerText(), /散会前/);
    assert.equal(await article(page).getByText('任务已停止').count(), 1);
  }
});

async function visibility(page, hidden) {
  await page.evaluate(hidden => {
    Object.defineProperties(document, {
      hidden: { configurable: true, value: hidden },
      visibilityState: { configurable: true, value: hidden ? 'hidden' : 'visible' },
    });
    document.dispatchEvent(new Event('visibilitychange'));
  }, hidden);
}

test('手机发问后旋转、离线切后台，由电脑停止，联网恢复只展示一次最终结果', async t => {
  const { login, backend } = await openAssistant(t);
  const phone = await login();
  const writes = [];
  phone.on('request', req => {
    if (req.method() === 'POST') writes.push(new URL(req.url()).pathname);
  });
  const started = once(backend, 'message');
  await submit(phone, '等待检查进度');
  await started;
  await phone.waitForURL(url => url.searchParams.has('branch'));
  const url = phone.url();
  await phone.setViewportSize({ width: 844, height: 390 });
  await button(phone, '停止任务').waitFor();
  assert.equal(phone.url(), url);
  await phone.setViewportSize({ width: 375, height: 800 });
  await visibility(phone, true);
  await article(phone).waitFor({ state: 'hidden' });
  await phone.context().setOffline(true);
  const desktop = await login({ width: 1280, url });
  await button(desktop, '停止任务').click();
  await desktop.getByText('停止请求已受理').waitFor();
  await article(desktop).getByText('任务已停止').waitFor();
  backend.send('继续');
  await visibility(phone, false);
  await phone.getByRole('status').filter({ hasText: '正在重新同步' }).waitFor();
  assert.equal(await article(phone).isVisible(), false);
  await phone.context().setOffline(false);
  await article(phone).getByText('任务已停止').waitFor();
  assert.equal(await article(phone).getByText('任务已停止').count(), 1);
  assert.doesNotMatch(await article(phone).innerText(), /散会前/);
  assert.equal(writes.filter(path => path.endsWith('/messages')).length, 1);
  assert.equal(writes.filter(path => path.endsWith('/commands')).length, 0);
});

test('同一会话双端并发，独立请求明确冲突，丢回执后原请求重试仅执行一次', async t => {
  const { login, backend } = await openAssistant(t);
  const desktop = await login({ width: 1280 });
  await submit(desktop, '第一问');
  await article(desktop).getByText(/散会前/).waitFor();
  await button(desktop, '发送').waitFor();
  const phone = await login({ url: desktop.url() });
  await article(phone).getByText(/散会前/).waitFor();

  const submissions = [];
  const accepted = once(backend, 'message');
  await desktop.route('**/messages', async route => {
    const response = await route.fetch();
    submissions.push({ request: route.request().postDataJSON(), result: await response.json() });
    if (submissions.length === 1) await route.abort('connectionreset');
    else await route.fulfill({ response });
  });
  await submit(desktop, '等待工作计划');
  await accepted;
  await desktop.getByRole('alert').waitFor();
  const conflict = phone.waitForResponse('**/messages');
  await submit(phone, '独立问题');
  assert.equal((await conflict).status(), 409);
  await phone.getByRole('alert').filter({ hasText: /会话已更新/ }).waitFor();
  assert.equal(await phone.getByLabel('输入问题').inputValue(), '独立问题');
  await button(desktop, '发送').click();
  await button(desktop, '停止任务').waitFor();
  assert.equal(submissions.length, 2);
  assert.deepEqual(submissions[0], submissions[1]);
  assert.ok(submissions[0].result.runId);
  backend.send('继续');
  await article(desktop).getByText(/可验证/).waitFor();
  await button(desktop, '发送').waitFor();
  await phone.reload();
  await article(phone).getByText(/可验证/).waitFor();
  for (const page of [desktop, phone]) {
    assert.equal(await article(page).getByText('等待工作计划', { exact: true }).count(), 1);
    assert.equal(await article(page).getByText(/可验证/).count(), 1);
    assert.equal(await article(page).getByText('独立问题').count(), 0);
  }
});

test('已读被拒后清除任务详情，重开时等待新授权，关闭后迟到的已读回执不跳转', async t => {
  const { login } = await openAssistant(t);
  const phone = await login();
  const task = {
    conversationId: randomUUID(), runId: randomUUID(), unread: true, state: 'Completed',
    text: '受限问题', result: '受限摘要', retryable: false,
  };
  await phone.route('**/api/ai/tasks', route => route.fulfill({ json: [task] }));
  const dialog = await myTasks(phone);
  const link = dialog.getByRole('link', { name: '返回会话' });
  await dialog.getByText('结果摘要').tap();
  await dialog.getByText(task.result).waitFor();
  await phone.route('**/ack', route => route.fulfill({ status: 403 }), { times: 1 });
  await link.tap();
  await dialog.getByRole('alert').waitFor();
  assert.doesNotMatch(await dialog.textContent(), /受限问题|受限摘要/);
  await button(dialog, '刷新').tap();
  await link.waitFor();
  await button(dialog, '关闭').tap();

  const loading = Promise.withResolvers();
  await phone.route('**/api/ai/tasks', route => loading.resolve(route), { times: 1 });
  await phone.getByRole('button', { name: /我的任务/ }).tap();
  const read = await loading.promise;
  assert.doesNotMatch(await dialog.textContent(), /受限问题|受限摘要/);
  await read.fulfill({ json: [task] });
  const pending = Promise.withResolvers();
  await phone.route('**/ack', route => pending.resolve(route), { times: 1 });
  await link.tap();
  const ack = await pending.promise;
  const url = phone.url();
  await button(dialog, '关闭').tap();
  const response = phone.waitForResponse('**/ack');
  await ack.fulfill({ status: 204 });
  await (await response).finished();
  await button(phone, '关闭菜单').tap();
  await button(phone, '打开菜单').tap();
  assert.equal(phone.url(), url);
});

test('旧分支不显示另一分支的命令，返回执行中的分支后才可停止', async t => {
  const { login } = await openAssistant(t);
  const desktop = await login({ width: 1280 });
  await submit(desktop, '原问题');
  await button(desktop, '重新生成').waitFor();
  const original = desktop.url();
  await button(desktop, '编辑提问').click();
  await submit(desktop, '等待新分支');
  await button(desktop, '停止任务').waitFor();

  const phone = await login({ url: original });
  await article(phone).getByText('原问题', { exact: true }).waitFor();
  assert.doesNotMatch(await article(phone).innerText(), /等待新分支/);
  for (const action of ['停止任务', '立即补充', '完成后发送']) {
    assert.equal(await button(phone, action).count(), 0, action);
  }
  await button(phone, '回到运行分支').tap();
  await article(phone).getByText('等待新分支', { exact: true }).waitFor();
  await button(phone, '停止任务').tap();
  for (const page of [phone, desktop]) await article(page).getByText('任务已停止').waitFor();
});

test('任务列表重开后，旧已读请求的迟到拒绝不清除新授权的任务', async t => {
  const { login } = await openAssistant(t);
  const phone = await login();
  let task = {
    conversationId: randomUUID(), runId: randomUUID(), unread: true, state: 'Completed',
    text: '上次打开的任务', retryable: false,
  };
  await phone.route('**/api/ai/tasks', route => route.fulfill({ json: [task] }));
  const dialog = await myTasks(phone);
  const pending = Promise.withResolvers();
  await phone.route('**/ack', route => pending.resolve(route), { times: 1 });
  await dialog.getByRole('link', { name: '返回会话' }).tap();
  const ack = await pending.promise;
  await button(dialog, '关闭').tap();
  task = { ...task, runId: randomUUID(), text: '重新授权的任务' };
  await phone.getByRole('button', { name: /我的任务/ }).tap();
  await dialog.getByText(task.text).waitFor();
  const response = phone.waitForResponse('**/ack');
  await ack.fulfill({ status: 403 });
  await (await response).finished();
  await dialog.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
  assert.match(await dialog.innerText(), /重新授权的任务/);
  assert.equal(await dialog.getByRole('alert').count(), 0);
});
