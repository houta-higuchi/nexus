import test from 'node:test';
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { createServer } from 'vite';
import { chromium } from 'playwright-core';

test('Chrome 打开两版冲突引用，缩小范围后核验故障测量和手册原文', { timeout: 180000 }, async t => {
  const backend = spawn(process.execPath, ['services/ai-api/test/demo.mjs', '0', 'comparison'], {
    cwd: new URL('../../../nodejs/', import.meta.url), stdio: ['ignore', 'pipe', 'inherit'],
  });
  t.after(() => backend.kill());
  const url = await Promise.race([
    once(backend.stdout, 'data').then(([data]) => data.toString().trim()),
    once(backend, 'exit').then(() => { throw Error('合成宿主启动失败'); }),
  ]);
  const demo = { target: url, changeOrigin: false };
  const server = await createServer({
    server: { host: '127.0.0.1', port: 0, proxy: { '/bff': demo, '/api': demo } },
  });
  await server.listen();
  t.after(() => server.close());
  const browser = await chromium.launch({ channel: 'chrome' });
  t.after(() => browser.close());
  const page = await browser.newPage({ viewport: { width: 375, height: 800 } });
  await page.goto(server.resolvedUrls.local[0]);
  await page.getByRole('button', { name: '林舟' }).click();
  await page.getByRole('button', { name: '选择资料' }).click();
  const summary = page.getByRole('region', { name: '当前资料范围' });
  const specified = page.getByRole('radio', { name: '指定知识库' });
  assert.equal(await specified.count(), 1);
  await specified.check();
  await page.getByRole('checkbox', { name: /旧机组/ }).check();
  await page.getByRole('checkbox', { name: /新机组/ }).check();
  const latest = page.locator('.reply:not(.running)').last();
  const reader = page.getByRole('dialog', { name: '核验原文' });
  async function ask(text, target) {
    await page.getByLabel('输入问题').fill(text);
    await page.getByRole('button', { name: '发送' }).click();
    await latest.filter({ hasText: target }).waitFor();
  }
  async function cite(number, location, excerpt) {
    const references = latest.getByRole('button', { name: '核验引用 ' + number });
    assert.equal(await references.count(), 2);
    await references.last().click();
    await reader.locator('mark').waitFor();
    assert.match(await reader.innerText(), location);
    assert.match(await reader.locator('mark').textContent(), excerpt);
    await reader.getByRole('button', { name: '关闭' }).click();
  }
  assert.equal(await page.getByRole('checkbox', { name: /旧机组/ }).count(), 1);
  await page.getByRole('button', { name: '完成' }).click();
  assert.match(await summary.innerText(), /旧机组.*新机组/);
  await ask('比较两版手册的 E001 上限', '无法确认哪一版更权威');
  await cite(1, /v2.*第 2 行/, /旧机组.*70℃/);
  await cite(2, /v3.*第 3 行/, /新机组.*75℃/);
  await page.getByRole('button', { name: '选择资料' }).click();
  await page.getByRole('checkbox', { name: /旧机组/ }).uncheck();
  await page.getByRole('button', { name: '完成' }).click();
  assert.match(await summary.innerText(), /指定知识库.*新机组/);
  assert.doesNotMatch(await summary.innerText(), /旧机组/);
  await ask('核对 E001 故障上报与手册', '仍需现场核实');
  await page.reload();
  await latest.filter({ hasText: '仍需现场核实' }).waitFor();
  assert.doesNotMatch(await latest.innerText(), /旧机组|v2|上限为 70℃/);
  await cite(1, /v3.*第 3 行/, /新机组.*75℃/);
  await cite(2, /合成设备上报.*E001.*2026-01-01/, /76℃[\s\S]*缺失 2 条/);
});
