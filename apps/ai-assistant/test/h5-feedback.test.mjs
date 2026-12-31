import test from 'node:test';
import assert from 'node:assert/strict';
import { openAssistant } from './h5.mjs';

const button = (page, name) => page.getByRole('button', { name, exact: true });

async function ask(page, text) {
  await page.getByLabel('输入问题').fill(text);
  await button(page, '发送').click();
  await page.getByText(text, { exact: true }).waitFor();
  await button(page, '发送').waitFor();
}

test('T27 只复制点选的回答，剪贴板拒绝时清除成功提示', async t => {
  const { login } = await openAssistant(t);
  const phone = await login();
  await ask(phone, '准备会议');
  await ask(phone, '制定计划');
  const copies = [];
  await phone.exposeFunction('writeText', text => {
    if (copies.length) throw new Error('剪贴板已禁用');
    copies.push(text);
  });
  await phone.evaluate(() => Object.defineProperty(navigator, 'clipboard', {
    value: { writeText: window.writeText },
  }));
  const copy = button(phone, '复制');
  assert.equal(await copy.count(), 2);
  await copy.first().tap();
  const success = phone.getByText('已复制', { exact: true });
  await success.waitFor();
  assert.deepEqual(copies, ['先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。']);
  await copy.first().tap();
  await phone.getByText(/无法复制/).waitFor();
  assert.equal(await success.count(), 0);
});

test('T27 评价只留在本页，给第二个回答的反馈丢失回执后重试仍是同一编号', async t => {
  const { login } = await openAssistant(t);
  const desktop = await login({ width: 1280 });
  await ask(desktop, '准备会议');
  await ask(desktop, '制定计划');
  const url = desktop.url();
  const id = new URL(url).searchParams.get('conversation');
  const view = await desktop.request.get(new URL('/api/ai/conversations/' + id, url).href);
  const [first, second] = (await view.json()).turns;
  assert.ok(first.outputMessageId && second.outputMessageId);
  assert.equal(second.parentMessageId, first.outputMessageId);
  assert.equal(second.text, '制定计划');
  const phone = await login({ url });
  await phone.getByText(/按依赖顺序/).waitFor();
  const writes = [];
  phone.on('request', req => {
    if (req.method() === 'POST') writes.push(new URL(req.url()).pathname);
  });
  const rate = button(phone, '评价');
  assert.equal(await rate.count(), 2);
  await rate.first().tap();
  await phone.getByText(/评价仅在当前页面可见/).waitFor();
  await button(phone, '有帮助').tap();
  await rate.last().tap();
  const helpful = button(phone, '有帮助');
  assert.deepEqual(await helpful.evaluateAll(items => items.map(item => item.getAttribute('aria-pressed'))), ['true', 'false']);
  await button(phone, '没帮助').last().tap();
  assert.equal(await helpful.first().getAttribute('aria-pressed'), 'true');
  assert.deepEqual(writes, []);

  const target = '/api/ai/runs/' + second.runId + '/feedback';
  const lost = Promise.withResolvers();
  await phone.route('**/feedback', async route => {
    const response = await route.fetch();
    lost.resolve(await response.json());
    await route.abort();
  }, { times: 1 });
  await button(phone, '反馈问题').last().tap();
  await phone.getByLabel('错误类别').selectOption('incomplete');
  await phone.getByLabel('修正建议').fill('请补充计划的验收时间。');
  await button(phone, '提交反馈').tap();
  await phone.getByRole('alert').filter({ hasText: /请重试/ }).waitFor();
  const posted = phone.waitForResponse(response => response.url().endsWith(target));
  await button(phone, '提交反馈').tap();
  const response = await posted;
  assert.equal(response.status(), 201);
  const { requestId, ...report } = response.request().postDataJSON();
  assert.ok(requestId);
  assert.deepEqual(report, { category: 'incomplete', correction: '请补充计划的验收时间。' });
  assert.deepEqual(writes, [target, target]);
  const receipt = await response.json();
  assert.ok(receipt.feedbackId);
  assert.deepEqual(receipt, await lost.promise);
  await phone.getByRole('status').filter({ hasText: receipt.feedbackId }).waitFor();
  assert.equal(await button(phone, '反馈问题').count(), 1);
  assert.equal(await helpful.first().getAttribute('aria-pressed'), 'true');
});

test('T27 换号后旧回答反馈被拒，清除旧提问、编辑稿、反馈和回执', async t => {
  const { login } = await openAssistant(t);
  const phone = await login();
  const other = await login({ account: '陈晨' });
  await button(other, '打开菜单').waitFor();
  await ask(phone, '林舟的项目会议');
  await button(phone, '编辑提问').tap();
  await button(phone, '反馈问题').tap();
  await phone.getByLabel('错误类别').selectOption('factual');
  await phone.getByLabel('修正建议').fill('请核对会议名称。');
  await phone.context().addCookies(await other.context().cookies());
  const posted = phone.waitForResponse(response => response.url().endsWith('/feedback'));
  await button(phone, '提交反馈').tap();
  const response = await posted;
  assert.equal(response.status(), 404);
  await phone.getByRole('alert').filter({ hasText: /不可访问/ }).waitFor();
  assert.doesNotMatch(await phone.locator('body').textContent(), /林舟的项目会议|散会前确认|已提交反馈|编辑后将新建分支|feedbackId|trace|models|tools/);
  assert.equal(await phone.getByLabel('修正建议').count(), 0);
  assert.equal(await phone.getByLabel('输入问题').count(), 0);
});

test('T27 小屏展开后反馈表单可见，撤权拒绝不展示诊断信息', async t => {
  const { login } = await openAssistant(t);
  const phone = await login({ height: 560 });
  await ask(phone, '如何安排周会');
  await button(phone, '反馈问题').tap();
  const submit = button(phone, '提交反馈');
  assert.ok(await submit.evaluate(el => {
    const box = el.getBoundingClientRect();
    return document.elementFromPoint(box.x + box.width / 2, box.y + box.height / 2) === el;
  }));
  await phone.getByLabel('错误类别').selectOption('other');
  await phone.route('**/feedback', route => route.fulfill({ status: 403, json: { message: '内部诊断标记' } }));
  await submit.tap();
  await phone.getByRole('alert').filter({ hasText: '没有访问权限' }).waitFor();
  assert.doesNotMatch(await phone.locator('body').textContent(), /内部诊断标记|已提交反馈|如何安排周会|散会前确认/);
  assert.equal(await submit.count(), 0);
});
