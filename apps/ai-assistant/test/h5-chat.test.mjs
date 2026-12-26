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

test('断流前已到达的 Markdown 可读，代码和表格可以独立滚动，危险标记不执行', async t => {
  const { login } = await openAssistant(t);
  const page = await login();
  const snapshot = Promise.withResolvers();
  t.after(snapshot.resolve);
  await page.route('**/api/ai/conversations/*', async route => {
    await snapshot.promise;
    await route.continue();
  });
  const lines = [
    '## 合成样例\n\n**控制组**\n\n',
    '~~~ts\nconst message = "' + 'a'.repeat(160) + '";\n~~~\n\n',
    '|项目|内容|\n|---|---|\n|说明|' + 'b'.repeat(150) + '|\n\n',
    '<img src="/bad" onerror="document.title=123">[链接](javascript:alert(1)) ![图片](/bad)',
  ];
  await page.route('**/events', route => route.fulfill({
    contentType: 'text/event-stream',
    body: lines.map((text, i) => 'id: ' + (i + 1) + '\nevent: answer\ndata: ' +
      JSON.stringify({ state: 'Running', segment: { text, evidenceIds: [] } }) + '\n\n').join(''),
  }));
  await question(page).fill('等待合成标记');
  await button(page, '发送').tap();
  await page.getByText(/控制组/).waitFor();
  assert.equal(await page.getByRole('heading', { name: '合成样例' }).count(), 1);
  const article = page.getByRole('article');
  assert.equal(await article.locator('strong').filter({ hasText: '控制组' }).count(), 1);
  assert.equal(await article.locator('img, script, a, iframe').count(), 0);
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 375);
  for (const block of [article.locator('pre'), article.getByRole('table')]) {
    assert.ok(await block.evaluate(el => {
      el.scrollLeft = 60;
      return el.scrollLeft > 0 && el.clientWidth <= innerWidth;
    }));
  }
  snapshot.resolve();
});

test('退出时同步清除其他标签的旧回答，换号后到达的旧回复不可见', async t => {
  const { browser, base, backend } = await openAssistant(t);
  const context = await browser.newContext({ viewport: { width: 375, height: 800 }, hasTouch: true });
  const page = await context.newPage();
  await page.goto(base);
  await button(page, '林舟').click();
  await picker(page, '通用助手').tap();
  await button(page, '写作助手').tap();
  await ask(page, '准备一次临时会议');
  const old = page.url();
  const tab = await page.context().newPage();
  await tab.goto(old);
  await tab.getByText(/散会前确认/).waitFor();
  await question(page).fill('等待计划');
  await button(page, '发送').tap();
  await page.getByText('等待计划', { exact: true }).waitFor();
  await button(page, '打开菜单').tap();
  await button(page, '退出登录').tap();
  await button(page, '陈晨').click();
  await picker(page, '通用助手').waitFor();
  await tab.getByText(/散会前确认/).waitFor({ state: 'hidden', timeout: 5000 });
  backend.send('继续');
  await ask(page, '准备新会议');
  assert.doesNotMatch(await page.locator('body').textContent(), /等待计划|临时会议|可验证/);
  await page.goto(old);
  await page.getByRole('alert').filter({ hasText: '不可访问' }).waitFor();
  assert.doesNotMatch(await page.locator('body').textContent(), /等待计划|临时会议|可验证/);
  await page.goto(base);
  await picker(page, '通用助手').waitFor();
});

test('完成后切后台再撤销准入，恢复后没有旧回答和可写入口', async t => {
  const { login } = await openAssistant(t);
  const page = await login();
  await ask(page, '仅自己可见的会议');
  const visibility = hidden => page.evaluate(hidden => {
    Object.defineProperty(document, 'hidden', { configurable: true, value: hidden });
    document.dispatchEvent(new Event('visibilitychange'));
  }, hidden);
  await visibility(true);
  await page.getByText(/散会前确认/).waitFor({ state: 'hidden', timeout: 4000 });
  await page.route('**/api/ai/assistants', route => route.fulfill({ status: 403 }));
  await visibility(false);
  await page.getByRole('alert').filter({ hasText: '没有访问权限' }).waitFor();
  assert.equal(await question(page).count(), 0);
  assert.doesNotMatch(await page.locator('body').textContent(), /仅自己可见的会议|散会前确认/);
  await button(page, '打开菜单').tap();
  assert.equal(await button(page, '历史会话').count(), 0);
});

test('手机中文选词和回车换行均不提交，连点发送仍只有一条提问', async t => {
  const { login } = await openAssistant(t);
  const page = await login();
  const writes = [];
  page.on('request', request => {
    if (request.url().endsWith('/messages')) writes.push(request.postDataJSON().text);
  });
  const input = question(page);
  await input.fill('怎样准备会议');
  await input.dispatchEvent('compositionstart');
  await input.dispatchEvent('keydown', { key: 'Enter', isComposing: true });
  await input.dispatchEvent('compositionend', { data: '会议' });
  await input.press('Enter');
  assert.equal(await input.inputValue(), '怎样准备会议\n');
  await page.keyboard.insertText('谁负责记录？');
  assert.deepEqual(writes, []);
  await button(page, '发送').dblclick();
  await page.getByText(/散会前确认/).waitFor();
  assert.deepEqual(await page.locator('.question').allTextContents(), ['怎样准备会议\n谁负责记录？']);
  assert.deepEqual(writes, ['怎样准备会议\n谁负责记录？']);
});

test('前台复核后新会话的模型、已有会话的技能被撤销时须重新选择', async t => {
  const { login } = await openAssistant(t, 'default');
  const page = await login();
  let fast = true;
  let skill = true;
  await page.route('**/api/ai/assistants', async route => {
    const response = await route.fetch();
    const assistants = await response.json();
    for (const item of assistants) {
      if (!fast) item.models = ['auto'];
      item.skills = skill ? [{ name: 'fault-check', version: 1, description: '检查故障' }] : [];
    }
    await route.fulfill({ response, json: assistants });
  });
  await page.reload();
  async function restore() {
    for (const hidden of [true, false]) await page.evaluate(hidden => {
      Object.defineProperty(document, 'hidden', { configurable: true, value: hidden });
      document.dispatchEvent(new Event('visibilitychange'));
    }, hidden);
    await question(page).waitFor();
    assert.ok(await button(page, '发送').isDisabled());
    assert.match(await page.getByRole('alert').innerText(), /重新选择/);
  }
  await question(page).fill('新的草稿');
  await button(page, '打开菜单').tap();
  await page.getByLabel('模型模式').selectOption('fast');
  fast = false;
  await restore();
  await button(page, '打开菜单').tap();
  await page.getByLabel('模型模式').selectOption('auto');
  await button(page, '关闭菜单').tap();
  await ask(page, '新的草稿');
  await question(page).fill('已有会话追问');
  await button(page, '打开菜单').tap();
  await page.getByLabel('本轮技能').selectOption('fault-check');
  skill = false;
  await restore();
  await button(page, '打开菜单').tap();
  await page.getByLabel('本轮技能').selectOption({ label: '不指定' });
  await button(page, '关闭菜单').tap();
  assert.ok(await button(page, '发送').isEnabled());
  assert.equal(await question(page).inputValue(), '已有会话追问');
});

test('打开个人会话时等授权快照载入再接受输入，快速追问不会被清空', async t => {
  const { login } = await openAssistant(t);
  const page = await login({ width: 1280 });
  await ask(page, '原会话的第一问');
  const snapshot = '**/api/ai/conversations/*';
  const gate = Promise.withResolvers();
  await page.route(snapshot, async route => {
    await gate.promise;
    await route.continue();
  }, { times: 1 });
  const restoring = page.waitForRequest(snapshot);
  await page.reload();
  await restoring;
  try {
    assert.ok(await question(page).isDisabled(), '读取会话时必须避免覆盖刚输入的文字');
    assert.ok(await button(page, '准备一次项目会议').isDisabled());
  } finally {
    gate.resolve();
  }
  await ask(page, '尽快补充的追问');
  await page.getByRole('article').getByText('原会话的第一问', { exact: true }).waitFor();
});
