import assert from 'node:assert/strict';

export async function publishSkill(page) {
  const link = page.getByRole('link', { name: '技能管理' });
  assert.equal(await link.count(), 1);
  const retry = page.getByRole('button', { name: /^重\s*试$/ });
  const received = Promise.withResolvers();
  const release = Promise.withResolvers();
  let attempts = 0;
  await page.route('**/api/ai-admin/skills', async route => {
    if (++attempts === 1) return route.fulfill({ status: 503 });
    received.resolve();
    await release.promise;
    await route.continue();
  }, { times: 2 });
  await link.click();
  await retry.click();
  await received.promise;
  try { assert.equal(await retry.isDisabled(), true); }
  finally { release.resolve(); }
  const click = name => page.getByRole('button', { name, exact: true }).click();
  await click('复制 fault-check');
  await page.getByLabel('绑定 repair').check();
  await page.getByLabel('必需工具').fill('device_query');
  assert.equal(await page.getByLabel('可选工具').count(), 1);
  await page.getByLabel('可选工具').fill('manual_query');
  await page.getByLabel('自动匹配').fill('复核');
  await page.getByLabel('互斥组').fill('diagnosis');
  await click('保存草稿');
  await click('测试草稿');
  await page.getByText('依赖检查通过').waitFor();
  await click('发布草稿');
  await page.getByText('生效版本 1').waitFor();
  await page.getByLabel('自动匹配').fill('检查');
  await click('保存草稿');
  await click('测试草稿');
  await click('发布草稿');
  await page.getByText('生效版本 2').waitFor();
  await click('回滚到版本 1');
  await page.getByText('生效版本 1').waitFor();
  assert.equal(await page.getByLabel('自动匹配').inputValue(), '复核');
  await click('紧急停用');
  await page.getByRole('heading', { name: '已停用' }).waitFor();
  await page.getByText(/admin · 紧急停用 · v1/).waitFor();
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 375);
  await page.getByRole('link', { name: '能力目录' }).click();
}
