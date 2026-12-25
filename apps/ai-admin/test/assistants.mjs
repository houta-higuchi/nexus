import assert from 'node:assert/strict';

export async function exerciseEditor(page) {
  const click = name => page.getByRole('button', { name, exact: true }).click();
  await page.getByRole('link', { name: '助手管理' }).click();
  await click('新建助手');
  await page.getByLabel('助手标识').fill('notes');
  await page.getByLabel('助手名称').fill('纪要助手');
  await page.getByLabel('提示词').fill('请提供写作提纲。');
  await click('保存草稿');
  await click('测试草稿');
  await page.getByText(/一句话点明结论/).waitFor();
  await click('发布草稿');
  await page.getByText('当前生效版本 1').waitFor();
  await page.getByLabel('提示词').fill('请提供帮助。');
  await page.getByLabel('准入范围').selectOption('repair');
  await page.getByLabel('快速').uncheck();
  await click('保存草稿');
  await click('测试草稿');
  await page.getByText(/合成演示环境/).waitFor();
  await click('发布草稿');
  await page.getByText('当前生效版本 2').waitFor();
  await click('回滚至版本 1');
  await page.getByText(/admin · 回滚 · 生效版本 1/).waitFor();
  assert.equal(await page.getByLabel('提示词').inputValue(), '请提供写作提纲。');
  assert.equal(await page.getByLabel('准入范围').inputValue(), 'all');
  assert.ok(await page.getByLabel('快速').isChecked());
  await click('紧急停用');
  await page.getByText('已停用', { exact: true }).waitFor();
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 375);
}
