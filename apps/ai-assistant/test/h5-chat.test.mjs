import test from 'node:test';
import assert from 'node:assert/strict';
import { openAssistant } from './h5.mjs';

const button = (page, name) => page.getByRole('button', { name, exact: true });
const question = page => page.getByLabel('输入问题');
const picker = (page, name) => button(page, '切换助手，' + name);
async function ask(page, text) {
  await question(page).fill(text);
  await button(page, '发送').click();
  await page.getByText(text, { exact: true }).waitFor();
  await button(page, '发送').waitFor();
}

test('手机顶栏切换助手，新问题在新会话，原链接仍显示原助手和回答', async t => {
  const { login } = await openAssistant(t, 'default');
  const page = await login();
  await ask(page, '准备项目会议');
  const original = page.url();
  await picker(page, '通用助手').tap({ timeout: 5000 });
  await button(page, '写作助手').tap();
  await picker(page, '写作助手').waitFor();
  await ask(page, '撰写汇报提纲');
  const second = page.url();
  const id = url => new URL(url).searchParams.get('conversation');
  assert.ok(id(second) && id(original) && id(original) !== id(second));
  await page.reload();
  await picker(page, '写作助手').waitFor();
  await page.getByText('撰写汇报提纲', { exact: true }).waitFor();
  assert.equal(await page.getByText('准备项目会议').count(), 0);
  await page.goto(original);
  await picker(page, '通用助手').waitFor();
  await page.getByText(/散会前确认/).waitFor();
});

test('普通入口恢复本人的选择，撤销后要重选，无可用助手时禁止发送', async t => {
  const { login, base } = await openAssistant(t, 'default');
  const page = await login();
  await picker(page, '通用助手').tap();
  await button(page, '写作助手').tap();
  await picker(page, '写作助手').waitFor();
  await page.goto(base);
  await picker(page, '写作助手').waitFor({ timeout: 5000 });
  let empty = false;
  await page.route('**/api/ai/assistants', async route => {
    const response = await route.fetch();
    const list = await response.json();
    await route.fulfill({ response, json: empty ? [] : list.filter(item => item.name !== '写作助手') });
  });
  await page.reload();
  await page.getByRole('alert').filter({ hasText: '重新选择助手' }).waitFor();
  await question(page).fill('新计划');
  assert.ok(await button(page, '发送').isDisabled());
  await picker(page, '请选择助手').tap();
  await button(page, '通用助手').tap();
  await picker(page, '通用助手').waitFor();
  await question(page).fill('另一份计划');
  assert.ok(await button(page, '发送').isEnabled());
  empty = true;
  await page.reload();
  await page.getByRole('alert').filter({ hasText: '暂无可用助手' }).waitFor();
  assert.ok(await picker(page, '请选择助手').isDisabled());
  assert.ok(await button(page, '发送').isDisabled());
});

test('从手机菜单切换三种主题，跟随系统变化时仍停在同一条回答', async t => {
  const { login } = await openAssistant(t, 'default');
  const page = await login();
  await page.emulateMedia({ colorScheme: 'light' });
  await ask(page, '准备一次会议');
  const original = page.url();
  const answer = page.getByText(/散会前确认/);
  const color = () => answer.evaluate(el => getComputedStyle(el).color);
  const light = await color();
  async function theme(name) {
    await button(page, '打开菜单').tap({ timeout: 4000 });
    await page.getByText('个人设置', { exact: true }).waitFor();
    await button(page, name).tap();
    await button(page, '关闭菜单').tap();
    await button(page, '关闭菜单').waitFor({ state: 'hidden' });
    assert.equal(page.url(), original);
    return color();
  }
  const dark = await theme('深色');
  assert.notEqual(dark, light);
  await page.emulateMedia({ colorScheme: 'dark' });
  assert.equal(await theme('浅色'), light);
  assert.equal(await theme('跟随系统'), dark);
  await page.emulateMedia({ colorScheme: 'light' });
  await page.waitForFunction(({ text, light }) => Array.from(document.querySelectorAll('article *'))
    .some(el => el.innerText.includes(text) && getComputedStyle(el).color === light), { text: '散会前确认', light });
  assert.equal(await color(), light);
  await button(page, '新建会话').tap();
  await page.getByRole('heading', { name: '今天想聊点什么？' }).waitFor();
  assert.equal(await answer.count(), 0);
});
