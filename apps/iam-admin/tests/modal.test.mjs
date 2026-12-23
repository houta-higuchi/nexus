import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

test('无表单弹窗支持插槽与临时标题，每次打开替换上下文', async (t) => {
  const page = await openPage(t);
  await page.goto('/tests/modal.html', { waitUntil: 'domcontentloaded' });
  await page.evaluate(() => {
    window.details.setState({ title: '用户详情' });
    window.details.open({ id: 1 });
  });
  await page.getByRole('dialog', { name: '用户详情' }).getByText('独立内容').waitFor();
  assert.deepEqual(await page.evaluate(() => window.details.getData()), { id: 1 });
  await page.evaluate(() => window.details.open({ id: 2 }));
  assert.deepEqual(await page.evaluate(() => window.details.getData()), { id: 2 });
  await page.evaluate(() => window.details.open());
  assert.equal(await page.evaluate(() => window.details.getData()), undefined);
});

async function openEditor(t) {
  const page = await openPage(t);
  await page.goto('/tests/modal.html', { waitUntil: 'domcontentloaded' });
  await page.evaluate(() => window.editor.open({ id: 3 }));
  await page.getByText('编辑内容').waitFor();
  return page;
}

test('关闭被拦截后仍能操作，允许关闭后清空，过期的关闭请求不能影响新上下文', async (t) => {
  const page = await openEditor(t);
  await page.evaluate(async () => {
    window.allowClose = false;
    await window.editor.close();
  });
  assert.deepEqual(await page.evaluate(() => window.editor.getData()), { id: 3 });
  await page.evaluate(async () => {
    const guard = Promise.withResolvers();
    window.allowClose = guard.promise;
    const pending = window.editor.close();
    window.editor.open({ id: 4 });
    guard.resolve(true);
    await pending;
  });
  assert.deepEqual(await page.evaluate(() => window.editor.getData()), { id: 4 });
  await page.evaluate(() => { window.afterClose = Promise.withResolvers(); });
  await page.getByRole('button', { name: '取消' }).click();
  await page.waitForFunction(() => window.closedCount === 1);
  assert.equal(await page.evaluate(() => window.editor.getData()), undefined);
  await page.evaluate(() => {
    window.editor.open({ id: 5 });
    window.afterClose.resolve();
  });
  await page.getByText('编辑内容').waitFor();
  assert.deepEqual(await page.evaluate(() => window.editor.getData()), { id: 5 });
});

test('初始化失败可取消或重试，同一记录上一次初始化不能改标题或启用确认', async (t) => {
  const page = await openPage(t);
  await page.goto('/tests/modal.html', { waitUntil: 'domcontentloaded' });
  await page.evaluate(() => {
    window.loads = [];
    window.editor.open({ id: 3 });
  });
  const save = page.getByRole('button', { name: '保存' });
  await save.waitFor();
  assert.equal(await save.isDisabled(), true);
  await page.waitForFunction(() => window.loads.length === 1);
  await page.evaluate(() => window.editor.open(window.editor.getData()));
  await page.waitForFunction(() => window.loads.length === 2);
  await page.evaluate(() => {
    window.loads[1].reject(new Error('加载失败'));
    window.loads[0].resolve('已过期');
  });
  assert.equal(await save.isDisabled(), true);
  assert.equal(await page.getByText('编辑', { exact: true }).isVisible(), true);
  assert.equal(await page.getByRole('button', { name: '取消' }).isEnabled(), true);
  await page.evaluate(() => window.editor.open(window.editor.getData()));
  await page.waitForFunction(() => window.loads.length === 3);
  await page.evaluate(() => window.loads[2].resolve('已载入'));
  await page.getByText('已载入').waitFor();
  assert.equal(await save.isEnabled(), true);
});

test('重复确认只提交一次，异常解除等待，业务显式关闭前保持打开', async (t) => {
  const page = await openEditor(t);
  const save = page.getByRole('button', { name: '保存' });
  const cancel = page.getByRole('button', { name: '取消' });
  await save.click({ clickCount: 2 });
  assert.equal(await page.evaluate(() => window.saves.length), 1);
  assert.equal(await cancel.isDisabled(), true);
  await page.evaluate(() => window.saves[0].reject(new Error('写入失败')));
  await save.click();
  await page.evaluate(() => window.saves[1].resolve(false));
  assert.deepEqual(await page.evaluate(() => window.editor.getData()), { id: 3 });
  await save.click();
  await page.evaluate(() => window.saves[2].resolve(true));
  await page.getByRole('dialog').waitFor({ state: 'hidden' });
  assert.equal(await page.evaluate(() => window.editor.getData()), undefined);
});

test('不同实例独立操作，过期确认不能关闭或解锁新操作', async (t) => {
  const page = await openEditor(t);
  const save = page.getByRole('button', { name: '保存' });
  await save.click();
  await page.evaluate(() => window.details.open({ id: 4 }));
  await page.getByText('独立内容').waitFor();
  assert.deepEqual(await page.evaluate(() => window.details.getData()), { id: 4 });
  await page.evaluate(() => window.details.close());
  await page.getByText('独立内容').waitFor({ state: 'hidden' });
  assert.equal(await save.isDisabled(), true);
  await page.evaluate(() => window.editor.open({ id: 5 }));
  await save.click();
  assert.equal(await page.evaluate(() => window.saves.length), 2);
  await page.evaluate(() => window.saves[0].resolve(true));
  assert.equal(await page.getByRole('button', { name: '取消' }).isDisabled(), true);
  assert.deepEqual(await page.evaluate(() => window.editor.getData()), { id: 5 });
  await page.evaluate(() => window.saves[1].resolve(true));
  await page.getByRole('dialog').waitFor({ state: 'hidden' });
});

test('关闭许可刚到即打开另一条记录，旧关闭流程不能清空新数据', async (t) => {
  const page = await openEditor(t);
  await page.evaluate(async () => {
    const guard = Promise.withResolvers();
    window.allowClose = guard.promise;
    const pending = window.editor.close();
    guard.resolve(true);
    await guard.promise;
    window.editor.open({ id: 6 });
    await pending;
  });
  assert.deepEqual(await page.evaluate(() => window.editor.getData()), { id: 6 });
  await page.getByRole('button', { name: '保存' }).click();
  assert.equal(await page.evaluate(() => window.saves.length), 1);
});
