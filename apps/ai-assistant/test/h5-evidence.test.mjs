import test from 'node:test';
import assert from 'node:assert/strict';
import { openAssistant } from './h5.mjs';

const button = (page, name) => page.getByRole('button', { name, exact: true });

async function ask(page, text) {
  await page.getByLabel('输入问题').fill(text);
  await button(page, '发送').click();
  await page.getByText(text, { exact: true }).waitFor();
  await button(page, '重新生成').last().waitFor();
}

async function readOnPhone(t, followUp = false) {
  const { login } = await openAssistant(t, 'default');
  const desktop = await login({ width: 1280 });
  await desktop.getByLabel('合成资料范围').selectOption({ label: '仅合成设备手册 V3' });
  await ask(desktop, 'E001 上限是多少？');
  const url = desktop.url();
  if (followUp) await ask(desktop, 'E002 上限是多少？');
  const phone = await login({ url, height: 560 });
  phone.setDefaultTimeout(8000);
  const cite = button(phone, '核验引用 1').first();
  const reader = phone.getByRole('dialog', { name: '核验原文' });
  await cite.waitFor();
  return { phone, cite, reader };
}

test('T28 手机全屏核对电脑首问的原文片段，关闭后仍在原分支与原位置', async t => {
  const { phone, cite, reader } = await readOnPhone(t, true);
  await phone.getByText('E002 上限是多少？', { exact: true }).waitFor();
  const url = phone.url();
  const position = await cite.boundingBox();
  await cite.tap();
  await reader.getByText('E001 上限为 75℃。', { exact: true }).waitFor();
  assert.deepEqual(await reader.boundingBox(), { x: 0, y: 0, width: 375, height: 560 });
  assert.match(await reader.innerText(), /合成设备手册.*v3.*第 3 行/);
  assert.match(await reader.innerText(), /仅展示.*片段/);
  await button(reader, '关闭').tap();
  assert.equal(phone.url(), url);
  assert.deepEqual(await cite.boundingBox(), position);
  await cite.tap({ trial: true });
});

test('T28 重新核验引用时授权服务故障，关闭旧回答且不泄露标题、正文和下载地址', async t => {
  const { phone, cite, reader } = await readOnPhone(t);
  await cite.tap();
  await reader.getByText('E001 上限为 75℃。', { exact: true }).waitFor();
  await button(reader, '关闭').tap();
  await phone.route('**/evidence/*', route => route.fulfill({ status: 503, json: { statusCode: 503 } }));
  const failed = phone.waitForResponse(response => response.status() === 503);
  await cite.tap();
  await failed;
  await phone.getByRole('alert').filter({ hasText: /无法核验/ }).waitFor();
  assert.equal(await reader.count(), 0);
  assert.doesNotMatch(await phone.locator('body').textContent(), /75℃|E001|合成设备手册 · v3/);
  assert.equal(await phone.getByRole('link', { name: /下载/ }).count(), 0);
});

test('T28 重新生成未能复核授权时隐藏原回答，不自动改为重新分析', async t => {
  const { phone } = await readOnPhone(t);
  const intents = [];
  await phone.route('**/messages', route => {
    intents.push(route.request().postDataJSON().intent);
    return route.fulfill({ status: 503, json: { statusCode: 503 } });
  });
  await button(phone, '重新生成').tap();
  const error = phone.getByRole('alert');
  await error.waitFor();
  assert.deepEqual(intents, ['regenerate']);
  assert.doesNotMatch(await phone.locator('body').textContent(), /75℃|E001/);
  assert.match(await error.innerText(), /重新选择.*重新分析/);
});

test('T28 关闭阅读器后收到迟到的撤权或故障仍清除当前受限回答', async t => {
  const { phone, cite, reader } = await readOnPhone(t);
  for (const status of [403, 503]) {
    if (status === 503) await phone.reload();
    const pending = Promise.withResolvers();
    await phone.route('**/evidence/*', route => pending.resolve(route), { times: 1 });
    await cite.tap();
    const route = await pending.promise;
    await button(reader, '关闭').tap();
    await route.fulfill({ status });
    await phone.getByRole('alert').filter({ hasText: /无法核验/ }).waitFor({ timeout: 3000 });
    assert.doesNotMatch(await phone.locator('body').textContent(), /75℃|E001|合成设备手册 · v3/);
  }
});
