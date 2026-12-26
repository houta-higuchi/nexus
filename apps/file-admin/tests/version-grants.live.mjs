import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

const button = (page, name) => page.getByRole('button', { name, exact: true });

test('隔离 File 站点授予、刷新、撤回并重新授予指定版本的组织问答许可', async t => {
  const { FILE_VERSION_GATEWAY, FILE_ID, VERSION_ID, ROLE_ID, ORGANIZATION_ID } = process.env;
  const gateway = new URL(FILE_VERSION_GATEWAY);
  assert.equal(gateway.protocol, 'http:');
  assert.equal(gateway.hostname, '127.0.0.1');
  assert.ok(FILE_ID && VERSION_ID && ROLE_ID && ORGANIZATION_ID);
  const page = await openPage(t);
  const forward = async route => {
    const { pathname, search } = new URL(route.request().url());
    const response = await route.fetch({
      url: gateway.href.replace(/\/$/, '') + pathname + search,
      maxRedirects: 0,
    });
    await route.fulfill({ response });
  };
  await page.route('/bff/**', forward);
  await page.route('/api/**', forward);

  const row = page.getByRole('row').filter({ hasText: ROLE_ID }).filter({ hasText: ORGANIZATION_ID });
  const empty = page.getByText('当前范围内没有许可');
  async function grant() {
    await button(page, '授予许可').click();
    const dialog = page.getByRole('dialog');
    const confirm = button(dialog, '确认授予');
    await confirm.click({ trial: true });
    await dialog.getByPlaceholder('角色 UUID').fill(ROLE_ID);
    await dialog.getByPlaceholder('授权组织 UUID').fill(ORGANIZATION_ID);
    await dialog.getByText('AI 问答', { exact: true }).click();
    await confirm.click();
    await row.getByText('AI 问答').waitFor();
  }

  await page.goto('/#/version-grants', { waitUntil: 'domcontentloaded' });
  await page.getByPlaceholder('文件 UUID').fill(FILE_ID, { timeout: 120_000 });
  await page.getByPlaceholder('版本 UUID').fill(VERSION_ID);
  await button(page, '查询许可').click();
  await empty.waitFor();
  await grant();
  await page.reload({ waitUntil: 'domcontentloaded' });
  await row.getByText('AI 问答').waitFor({ timeout: 90_000 });
  await button(row, '撤回许可').click();
  await button(page, '确认撤回').click();
  await empty.waitFor();
  await grant();
});
