import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

test('弹窗挂载后回填表单，校验失败不提交，修正后只有确认提交一次并关闭', async (t) => {
  const page = await openPage(t);
  await page.goto('/tests/form.html?editor');
  await page.getByRole('button', { name: '编辑文件名' }).click();

  const dialog = page.getByRole('dialog');
  const name = dialog.getByRole('textbox');
  const save = dialog.getByRole('button', { name: /保\s*存/ });
  await save.click({ trial: true });
  assert.equal(await name.inputValue(), '季度报表');
  await name.fill('表');
  await save.click();
  await dialog.getByText('文件名过短').waitFor();
  assert.deepEqual(await page.evaluate(() => window.submissions), []);

  await name.fill('年度报表');
  await name.press('Enter');
  await save.click({ clickCount: 2 });
  await dialog.waitFor({ state: 'hidden' });
  assert.deepEqual(await page.evaluate(() => window.submissions), ['确认年度报表']);
});
