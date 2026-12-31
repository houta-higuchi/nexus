import test from 'node:test';
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { createInterface } from 'node:readline';
import { createServer } from 'vite';
import { chromium } from 'playwright-core';

test('维修助手选择已发布方法一次，通过对应的查询引用核对故障', { timeout: 180_000 }, async t => {
  const backend = spawn(process.execPath, ['services/ai-api/test/demo.mjs', '0', 'managed', '0'], {
    cwd: new URL('../../../nodejs/', import.meta.url), stdio: ['ignore', 'pipe', 'inherit'],
  });
  t.after(() => backend.kill());
  const urls = createInterface({ input: backend.stdout })[Symbol.asyncIterator]();
  const admin = (await urls.next()).value;
  const target = (await urls.next()).value;
  const browser = await chromium.launch({ channel: 'chrome' });
  t.after(() => browser.close());
  const page = await browser.newPage();
  page.setDefaultTimeout(30_000);
  await page.goto(admin + '/bff/login');
  const login = page.waitForResponse(r => r.url() === admin + '/bff/login');
  await page.getByRole('button', { name: '管理账号' }).click();
  await login;
  const path = admin + '/api/ai-admin/skills';
  const directory = await page.request.get(path);
  assert.equal(directory.status(), 200);
  const { name, files } = (await directory.json()).builtins[0];
  const draft = { files, required: ['device_query'], assistantIds: ['repair'] };
  for (const [revision, action] of ['save', 'test', 'publish'].entries()) {
    const response = await page.request.post(path, {
      headers: { Origin: admin, 'X-Nexus-CSRF': '1' },
      data: { action, name, revision, draft: action === 'save' ? draft : undefined },
    });
    assert.equal(response.status(), 200);
  }
  const proxy = { target, changeOrigin: false };
  const vite = await createServer({ server: {
    host: '127.0.0.1', port: 0, strictPort: false, proxy: { '/api': proxy, '/bff': proxy },
  } });
  await vite.listen();
  t.after(() => vite.close());
  await page.goto(vite.resolvedUrls.local[0]);
  await page.getByRole('button', { name: '林舟' }).click();
  await page.getByLabel('选择助手').selectOption('repair');
  const selector = page.getByLabel('本轮技能');
  await selector.selectOption(name);
  await page.getByLabel('输入问题').fill('核对 E001 故障');
  await page.getByRole('button', { name: '发送' }).click();
  await page.getByRole('button', { name: '核验引用 1' }).click();
  await page.getByRole('dialog').getByText(/76℃/).waitFor();
  assert.equal(await selector.inputValue(), '');
});
