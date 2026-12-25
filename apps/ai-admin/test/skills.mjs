import assert from 'node:assert/strict';

export async function publishSkill(page) {
  const link = page.getByRole('link', { name: '技能管理' });
  assert.equal(await link.count(), 1);
  await link.click();
  const click = name => page.getByRole('button', { name, exact: true }).click();
  await click('复制 fault-check');
  await page.getByLabel('绑定 repair').check();
  await page.getByLabel('必需工具').fill('device_query');
  await click('保存草稿');
  await click('测试草稿');
  await page.getByText('依赖检查通过').waitFor();
  await click('发布草稿');
  await page.getByText('生效版本 1').waitFor();
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 375);
  await page.getByRole('link', { name: '能力目录' }).click();
}
