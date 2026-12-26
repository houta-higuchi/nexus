import test from 'node:test';
import assert from 'node:assert/strict';
import { openAssistant } from './h5.mjs';

const button = (page, name) => page.getByRole('button', { name, exact: true });
const link = (page, name) => page.getByRole('link', { name, exact: true });
const search = page => page.getByLabel('搜索会话');
async function ask(page, text) {
  await page.getByLabel('输入问题').fill(text);
  await button(page, '发送').click();
  await page.getByRole('article').getByText(text, { exact: true }).waitFor();
  await button(page, '发送').waitFor();
}

test('抽屉直接显示按时间分组的个人历史，可搜正文、改名、置顶、归档和删除', async t => {
  const { login } = await openAssistant(t, 'default');
  const page = await login({ width: 320 });
  await ask(page, '准备质量会议');
  const old = page.url();
  const menu = () => button(page, '打开菜单').tap();
  await menu();
  await page.getByText('今天', { exact: true }).waitFor();
  await link(page, '准备质量会议').waitFor();
  await button(page, '＋ 新建会话').tap();
  await ask(page, '制定检查计划');
  await menu();
  await link(page, '制定检查计划').waitFor();
  await search(page).fill('负责人');
  await page.getByText(/散会前确认负责人/).waitFor();
  assert.equal(await link(page, '制定检查计划').count(), 0);
  const manage = name => button(page, '管理会话，' + name).tap();
  await manage('准备质量会议');
  await button(page, '重命名').tap();
  await page.getByLabel('新标题').fill('车间周会');
  await button(page, '保存').tap();
  await manage('车间周会');
  await button(page, '置顶').tap();
  await page.getByText('已置顶', { exact: true }).waitFor();
  await manage('车间周会');
  await button(page, '归档').tap();
  await page.getByText('没有找到相关会话').waitFor();
  await page.reload();
  await menu();
  await link(page, '制定检查计划').waitFor();
  assert.equal(await link(page, '车间周会').count(), 0);
  await button(page, '已归档').tap();
  await search(page).fill('车间');
  await page.getByText('已置顶', { exact: true }).waitFor();
  await link(page, '车间周会').tap();
  await page.getByText('准备质量会议', { exact: true }).waitFor();
  await menu();
  await button(page, '已归档').tap();
  await manage('车间周会');
  await button(page, '删除').tap();
  const release = Promise.withResolvers();
  t.after(release.resolve);
  let deletions = 0;
  await page.route('**/api/ai/conversations/*', async route => {
    if (route.request().method() !== 'DELETE') return route.continue();
    deletions++;
    await release.promise;
    await route.continue();
  });
  const pending = page.waitForRequest(request => request.method() === 'DELETE');
  await button(page, '确认删除').dblclick();
  await pending;
  await button(page, '关闭菜单').tap();
  release.resolve();
  await page.getByRole('heading', { name: '今天想聊点什么？' }).waitFor();
  assert.equal(deletions, 1);
  await page.reload();
  await menu();
  await button(page, '已归档').tap();
  await search(page).fill('车间');
  await page.getByText('没有找到相关会话').waitFor();
  await page.goto(old);
  await page.getByRole('alert').filter({ hasText: '不可访问' }).waitFor();
  assert.doesNotMatch(await page.locator('body').textContent(), /车间周会|准备质量会议/);
});

test('电脑编辑后，手机经合成登录、直达和搜索返回原分支，失效定位不会落到另一条消息', async t => {
  const { login } = await openAssistant(t, 'default');
  const desktop = await login({ width: 1280 });
  await ask(desktop, '准备周三会议');
  const original = desktop.url();
  await button(desktop, '编辑提问').click();
  await ask(desktop, '制定另一份计划');
  await desktop.getByLabel('会话分支').waitFor();

  const phone = await login({ url: original });
  async function verify() {
    await button(phone, '切换助手，通用助手').waitFor();
    await phone.getByRole('article').getByText(/散会前确认/).waitFor();
    assert.equal(phone.url(), original);
    assert.equal(await phone.getByRole('article').getByText('制定另一份计划').count(), 0);
    await phone.getByRole('article').locator(':focus').getByText('准备周三会议', { exact: true }).waitFor();
  }
  await verify();
  await button(phone, '切换助手，通用助手').tap();
  await button(phone, '写作助手').tap();
  await ask(phone, '制定写作计划');
  const other = new URL(phone.url());
  await phone.goto(original);
  await verify();
  await phone.goto(other.href);
  await button(phone, '切换助手，写作助手').waitFor();
  await button(phone, '打开菜单').tap();
  await search(phone).fill('散会前确认');
  await phone.getByText(/散会前确认/).waitFor();
  await link(phone, '准备周三会议').tap();
  await verify();

  const mismatch = new URL(original);
  mismatch.searchParams.set('branch', other.searchParams.get('branch'));
  await phone.goto(mismatch.href);
  await phone.getByRole('alert').filter({ hasText: '不可访问' }).waitFor();
  assert.equal(await phone.getByRole('article').count(), 0);
  assert.equal(await phone.getByLabel('输入问题').count(), 0);
});

test('搜索被拒后清空受限消息、标题和搜索词，迟到的旧结果及个人链接都不能恢复它们', { timeout: 180_000 }, async t => {
  const { login } = await openAssistant(t, 'default');
  const page = await login();
  await ask(page, '设备甲组会议');
  const original = page.url();
  await button(page, '打开菜单').tap();
  await link(page, '设备甲组会议').waitFor();
  const held = Promise.withResolvers();
  const release = Promise.withResolvers();
  t.after(release.resolve);
  await page.route('**/api/ai/conversations?*', async route => {
    if (new URL(route.request().url()).searchParams.get('q') !== '负责人') return route.fulfill({ status: 403 });
    const response = await route.fetch();
    held.resolve();
    await release.promise;
    await route.fulfill({ response });
  });
  await search(page).fill('负责人');
  await held.promise;
  await page.route('**/api/ai/conversations/*', route => route.fulfill({ status: 403 }));
  await search(page).fill('设备甲组');
  await page.getByText(/无法读取会话/).waitFor();
  const delayed = page.waitForResponse(response => new URL(response.url()).searchParams.get('q') === '负责人');
  release.resolve();
  await (await delayed).finished();
  assert.equal(await search(page).inputValue(), '');
  assert.doesNotMatch(await page.locator('body').textContent(), /设备甲组|散会前确认/);
  await page.goto(original);
  await page.getByRole('alert').waitFor();
  assert.doesNotMatch(await page.locator('body').textContent(), /设备甲组|散会前确认/);
});

test('从抽屉个人设置切换主题，退出换号后历史、搜索和旧地址均无原账号内容', async t => {
  const { login, base } = await openAssistant(t, 'default');
  const page = await login();
  await ask(page, '仓库丙组会议');
  const original = page.url();
  await page.goto(base);
  await button(page, '打开菜单').tap();
  await link(page, '仓库丙组会议').waitFor();
  const settings = page.getByRole('region', { name: '个人设置' });
  await button(settings, '深色').tap();
  assert.equal(await button(settings, '深色').getAttribute('aria-pressed'), 'true');
  await button(page, '退出登录').tap();
  await button(page, '陈晨').click();
  await button(page, '打开菜单').tap();
  await page.getByText('暂无会话').waitFor();
  await search(page).fill('仓库');
  await page.getByText('没有找到相关会话').waitFor();
  assert.doesNotMatch(await page.locator('body').textContent(), /仓库丙组|散会前确认/);
  await page.goto(original);
  await page.getByRole('alert').filter({ hasText: '不可访问' }).waitFor();
  assert.doesNotMatch(await page.locator('body').textContent(), /仓库丙组|散会前确认/);
});
