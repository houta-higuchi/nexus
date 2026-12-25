import test from 'node:test';
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { createServer } from 'vite';
import { chromium } from 'playwright-core';

test('隔离来源带两个版本经合成登录进入助手，桌面和小屏固定提问范围，失效时要求重选', { timeout: 180_000 }, async t => {
  const backend = spawn(process.execPath, ['services/ai-api/test/demo.mjs', '0', 'files'], {
    cwd: new URL('../../../nodejs/', import.meta.url), stdio: ['ignore', 'pipe', 'inherit'],
  });
  t.after(() => backend.kill());
  const target = await Promise.race([
    once(backend.stdout, 'data').then(([data]) => data.toString().trim()),
    once(backend, 'exit').then(() => { throw Error('合成宿主启动失败'); }),
  ]);
  const server = await createServer({
    server: { host: '127.0.0.1', port: 0, proxy: { '/bff': { target }, '/api': { target } } },
  });
  await server.listen();
  t.after(() => server.close());
  const base = server.resolvedUrls.local[0];
  const browser = await chromium.launch({ channel: 'chrome' });
  t.after(() => browser.close());
  const page = await browser.newPage({ viewport: { width: 1280, height: 800 } });
  const start = await page.goto(base + 'bff/file-demo');
  assert.equal(start.status(), 200);
  await page.getByLabel('设备手册 v3').check();
  await page.getByLabel('维修记录 v1').check();
  await page.getByRole('button', { name: '询问 AI' }).click();
  await page.waitForURL('**/bff/login?*');
  const path = new URL(page.url()).searchParams.get('returnUrl');
  assert.match(path, /^\/\?launch=[a-f0-9-]{36}$/);
  await page.getByRole('button', { name: '林舟' }).click();
  const scope = page.getByRole('region', { name: '仅选中资料' });
  const checkSelection = async width => {
    await scope.getByText('设备手册 · v3').waitFor();
    await scope.getByText('维修记录 · v1').waitFor();
    assert.equal(await page.getByLabel('合成资料范围').count(), 0);
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), width);
    const rect = await scope.boundingBox();
    assert.ok(rect.y >= 0 && rect.y + rect.height < 800);
  };
  await checkSelection(1280);
  assert.ok(!page.url().includes('launch='));
  await page.setViewportSize({ width: 375, height: 800 });
  await page.reload();
  await checkSelection(375);
  await page.getByLabel('输入问题').fill('准备会议');
  const sent = page.waitForRequest(r => r.url().endsWith('/messages'));
  await page.getByRole('button', { name: '发送' }).click();
  assert.deepEqual((await sent).postDataJSON().scope, { mode: 'selectedOnly', files: [
    { fileId: 'manual', versionId: 'v3' }, { fileId: 'log', versionId: 'v1' },
  ] });
  await page.locator('.reply:not(.running)').waitFor();
  await page.reload();
  await checkSelection(375);

  const other = await browser.newPage();
  await other.goto(new URL(path, base).href);
  await other.getByRole('button', { name: '陈晨' }).click();
  await other.getByRole('alert').filter({ hasText: '重新选择' }).waitFor();
  assert.equal(await other.getByLabel('输入问题').count(), 0);
  assert.doesNotMatch(await other.locator('body').textContent(), /设备手册|维修记录/);
  for (const invalid of ['?launch=', '?launch=forged', path + '&fileId=other', '?fileId=manual&versionId=v3']) {
    await page.goto(new URL(invalid, base).href);
    await page.getByRole('alert').filter({ hasText: '重新选择' }).waitFor({ timeout: 5000 });
    assert.equal(await page.getByLabel('输入问题').count(), 0);
  }
});
