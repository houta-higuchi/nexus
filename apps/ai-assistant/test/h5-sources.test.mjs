import test from 'node:test';
import assert from 'node:assert/strict';
import { openAssistant } from './h5.mjs';

const button = (page, name) => page.getByRole('button', { name, exact: true });
const choice = (page, name) => page.getByRole('radio', { name, exact: true });
const summary = page => page.getByRole('region', { name: '当前资料范围' });

async function phone(t) {
  const { login } = await openAssistant(t, 'default');
  const page = await login({ width: 320 });
  page.setDefaultTimeout(7000);
  await button(page, '切换助手，通用助手').waitFor();
  return page;
}

test('T28 新会话默认自动，加号限定已有手册后可在发送前看到版本并核验答案', async t => {
  const page = await phone(t);
  const question = page.getByLabel('输入问题');
  await question.fill('E001 上限是多少？');
  await button(page, '选择资料').tap();
  assert.ok(await choice(page, '自动').isChecked());
  await choice(page, '合成设备手册 · v3').check();
  await button(page, '完成').tap();
  assert.match(await summary(page).innerText(), /仅选中资料.*合成设备手册 · v3/);
  assert.equal(await question.inputValue(), 'E001 上限是多少？');
  await button(page, '发送').tap();
  await page.getByRole('article').getByText(/75℃/).first().waitFor();
  await button(page, '核验引用 1').first().tap();
  const reader = page.getByRole('dialog', { name: '核验原文' });
  await reader.getByText('E001 上限为 75℃。', { exact: true }).waitFor();
  assert.match(await reader.innerText(), /合成设备手册.*v3/);
  await button(reader, '关闭').tap();
  await page.reload();
  assert.match(await summary(page).innerText(), /合成设备手册 · v3/);
});

async function background(page, hidden) {
  await page.evaluate(hidden => {
    Object.defineProperty(document, 'hidden', { configurable: true, value: hidden });
    document.dispatchEvent(new Event('visibilitychange'));
  }, hidden);
}

test('T28 限定空库或未发送时撤权，保留草稿并要求重选，不能发往自动范围', async t => {
  const page = await phone(t);
  await page.getByLabel('输入问题').fill('故障记录');
  await button(page, '选择资料').tap();
  await choice(page, '指定知识库').check();
  await button(page, '完成').tap();
  assert.ok(await button(page, '发送').isDisabled());
  assert.match(await summary(page).innerText(), /选择.*知识库/);
  await button(page, '选择资料').tap();
  await page.getByRole('checkbox', { name: '检修档案' }).check();
  await button(page, '完成').tap();
  assert.match(await summary(page).innerText(), /检修档案/);
  await background(page, true);
  await page.route('**/api/ai/assistants', async route => {
    const response = await route.fetch();
    const list = await response.json();
    for (const item of list) item.knowledgeBases = item.knowledgeBases?.filter(base => base.name !== '检修档案');
    await route.fulfill({ response, json: list });
  });
  await background(page, false);
  assert.match(await summary(page).innerText(), /重新选择/);
  assert.equal(await page.getByLabel('输入问题').inputValue(), '故障记录');
  assert.ok(await button(page, '发送').isDisabled());
  await button(page, '选择资料').tap();
  assert.doesNotMatch(await page.locator('body').textContent(), /检修档案/);
  await page.getByRole('checkbox', { name: '设备手册' }).check();
  await button(page, '完成').tap();
  assert.ok(await button(page, '发送').isEnabled());
  assert.match(await summary(page).innerText(), /指定知识库.*设备手册/);
});

test('T28 追问提交时已撤权或授权服务失效，隐藏来源和旧回答并要求重选', async t => {
  const page = await phone(t);
  await button(page, '选择资料').tap();
  await choice(page, '合成设备手册 · v3').check();
  await button(page, '完成').tap();
  await page.getByLabel('输入问题').fill('E001 上限？');
  await button(page, '发送').tap();
  await button(page, '重新生成').waitFor();
  const denied = [];
  for (const status of [403, 503]) {
    await page.getByRole('article').getByText(/75℃/).first().waitFor();
    await page.route('**/messages', route => {
      denied.push(route.request().postDataJSON().scope);
      return route.fulfill({ status });
    }, { times: 1 });
    await page.getByLabel('输入问题').fill('继续');
    await button(page, '发送').tap();
    const error = await page.getByRole('alert').innerText();
    assert.match(error, /重新选择/);
    assert.doesNotMatch(await page.locator('body').textContent(), /E001|75℃|合成设备手册/);
    assert.equal(await button(page, '发送').count(), 0);
    if (status === 403) await page.reload();
  }
  assert.deepEqual(denied.map(scope => scope.mode), ['selectedOnly', 'selectedOnly']);
});

test('T28 启动会话恢复时无法确认原版本，不允许改选其他范围或继续提问', async t => {
  const { base, login } = await openAssistant(t, 'files');
  const page = await login();
  await page.goto(base + 'bff/file-demo');
  await page.getByLabel('设备手册 v3').check();
  await button(page, '询问 AI').tap();
  for (const denied of [false, true]) {
    if (denied) await page.reload();
    await page.getByRole('region', { name: '仅选中资料' }).getByText('设备手册 · v3').waitFor();
    assert.equal(await button(page, '选择资料').count(), 0);
    await background(page, true);
    await page.route('**/api/ai/conversations/*', async route => {
      if (denied) return route.fulfill({ status: 403 });
      // 只返回普通会话字段，已无法确认启动范围。
      const response = await route.fetch();
      const { launchFiles, ...view } = await response.json();
      await route.fulfill({ response, json: view });
    }, { times: 1 });
    await background(page, false);
    await page.getByRole('alert').filter({ hasText: '重新选择' }).waitFor({ timeout: 8000 });
    assert.equal(await button(page, '选择资料').count(), 0);
    assert.equal(await button(page, '发送').count(), 0);
    assert.doesNotMatch(await page.locator('body').textContent(), /设备手册/);
  }
});

test('T28 个人站点不显示选材入口，也不能接收仅演示获准的启动上下文', async t => {
  const page = await phone(t);
  await page.route('**/bff/user', async route => {
    const response = await route.fetch();
    const { userId, username, permissions } = await response.json();
    await route.fulfill({ response, json: { userId, username, permissions } });
  });
  await page.reload();
  await button(page, '切换助手，通用助手').waitFor();
  assert.equal(await button(page, '选择资料').count(), 0);
  const writes = [];
  page.on('request', req => {
    if (req.method() === 'POST') writes.push(req.url());
  });
  await page.goto(new URL('/?launch=4403beae-b447-44f4-b2a7-b1ed308870bf', page.url()).href);
  await page.getByRole('alert').filter({ hasText: '重新选择' }).waitFor();
  assert.deepEqual(writes, []);
});

test('T28 电脑新增追问后手机编辑草稿仍按原分支和已选手册提交', async t => {
  const { login } = await openAssistant(t, 'default');
  const desktop = await login({ width: 1280 });
  async function ask(text) {
    await desktop.getByLabel('输入问题').fill(text);
    await button(desktop, '发送').click();
    await desktop.getByText(text, { exact: true }).waitFor();
    await button(desktop, '发送').waitFor();
  }
  await ask('第一条原问题');
  const phone = await login({ url: desktop.url() });
  phone.setDefaultTimeout(5000);
  await button(phone, '编辑提问').tap();
  await phone.getByLabel('输入问题').fill('E001 上限是多少？');
  await button(phone, '选择资料').tap();
  await choice(phone, '合成设备手册 · v3').check();
  await button(phone, '完成').tap();
  await background(phone, true);
  await ask('电脑另一条追问');
  await background(phone, false);
  assert.equal(await phone.getByLabel('输入问题').inputValue(), 'E001 上限是多少？');
  assert.equal(await button(phone, '取消编辑').count(), 1);
  assert.match(await summary(phone).innerText(), /合成设备手册 · v3/);
  await button(phone, '发送').tap();
  await phone.getByRole('article').getByText(/75℃/).first().waitFor();
  assert.doesNotMatch(await phone.getByRole('article').innerText(), /第一条原问题|电脑另一条追问/);
});
