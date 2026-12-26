import test from 'node:test';
import assert from 'node:assert/strict';
import { openAssistant } from './h5.mjs';

const send = page => page.getByRole('button', { name: '发送', exact: true });
const input = page => page.getByLabel('输入问题');

test('小屏模拟软键盘开合和安全区，中文问题与发送控件可见可点', async t => {
  const { login } = await openAssistant(t);
  const page = await login();
  const cdp = await page.context().newCDPSession(page);
  await cdp.send('Emulation.setSafeAreaInsetsOverride', { insets: { top: 24, bottom: 34 } });
  await input(page).fill('准备一次项目会议');
  for (const [offset, height] of [[56, 340], [0, 800]]) {
    await page.evaluate(([offset, height]) => {
      Object.defineProperties(visualViewport, {
        height: { value: height, configurable: true },
        offsetTop: { value: offset, configurable: true },
      });
      visualViewport.dispatchEvent(new Event('resize'));
    }, [offset, height]);
    for (const control of [input(page), send(page)]) {
      await control.tap({ trial: true });
      const box = await control.boundingBox();
      assert.ok(box.y >= offset + 24 && box.y + box.height <= offset + height - 34, JSON.stringify(box));
    }
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 375);
  }
  await send(page).tap();
  await page.getByText('准备一次项目会议', { exact: true }).waitFor();
});

test('电脑已追问，手机合成登录回到原消息，横屏与分屏保持定位', async t => {
  const { login } = await openAssistant(t);
  const desktop = await login({ width: 1280 });
  async function ask(text) {
    await input(desktop).fill(text);
    await send(desktop).click();
    await desktop.getByText(text, { exact: true }).waitFor();
    await send(desktop).waitFor();
  }
  await ask('首次会议');
  const url = desktop.url();
  await ask('跟进本周计划');
  const phone = await login({ url });
  const message = phone.getByText('首次会议', { exact: true });
  await phone.getByText('跟进本周计划', { exact: true }).waitFor();
  for (const [width, height] of [[375, 800], [844, 390], [512, 768], [320, 640]]) {
    await phone.setViewportSize({ width, height });
    await message.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
    assert.equal(phone.url(), url);
    assert.equal(await phone.evaluate(() => document.documentElement.scrollWidth), width);
    assert.ok(await message.evaluate(el => {
      const { x, y, width, height } = el.getBoundingClientRect();
      return el.contains(document.elementFromPoint(x + width / 2, y + height / 2));
    }), '原消息应可见 ' + width);
  }
});

async function visibility(page, hidden) {
  await page.evaluate(hidden => {
    Object.defineProperties(document, {
      hidden: { configurable: true, value: hidden },
      visibilityState: { configurable: true, value: hidden ? 'hidden' : 'visible' },
    });
    document.dispatchEvent(new Event('visibilitychange'));
  }, hidden);
}

test('切后台后重读身份和授权快照，断流续订不重复提问和中文回答', async t => {
  const { login, backend } = await openAssistant(t);
  const page = await login();
  await input(page).fill('等待计划');
  const writes = [];
  const cursors = [];
  const reads = [];
  page.on('request', req => {
    if (req.method() === 'POST') writes.push(new URL(req.url()).pathname);
    if (req.url().endsWith('/bff/user')) reads.push('身份');
    if (/\/api\/ai\/conversations\/[^/]+$/.test(req.url())) reads.push('会话');
  });
  await page.route('**/events', async route => {
    cursors.push(route.request().headers()['last-event-id']);
    if (cursors.length !== 2) return route.continue();
    const frame = 'id: 2\nevent: answer\ndata: {"state":"Running","segment":{"text":"临时片段","evidenceIds":[]}}\n\n';
    await route.fulfill({ contentType: 'text/event-stream', body: frame.repeat(2) });
  });
  const active = page.waitForRequest('**/events');
  await send(page).click();
  await active;
  await visibility(page, true);
  await page.getByText('等待计划', { exact: true }).waitFor({ state: 'hidden', timeout: 4000 });
  const resumed = page.waitForRequest(req => req.url().endsWith('/events') && cursors.length >= 2);
  await visibility(page, false);
  await resumed;
  assert.deepEqual(cursors.slice(0, 2), ['0', '1']);
  assert.deepEqual(reads, ['身份', '会话', '会话']);
  backend.send('继续');
  const answer = '把目标写成一句可验证的结果。\n按依赖顺序列出步骤，再确定本周可以完成的第一步。';
  await page.getByText(answer, { exact: true }).waitFor();
  assert.equal(await page.getByText(answer, { exact: true }).count(), 1);
  assert.deepEqual(cursors, ['0', '1', '1']);
  assert.equal(writes.filter(path => path.endsWith('/messages')).length, 1);
  assert.equal(writes.filter(path => path.endsWith('/commands')).length, 0);
});

test('手动回看中间消息，切后台、旋转及回答完成后保持阅读位置', async t => {
  const { login, backend } = await openAssistant(t);
  const page = await login({ height: 520 });
  for (const text of ['第一条会议', '正在回看的会议', '另一份计划', '等待最后的计划']) {
    await input(page).fill(text);
    await send(page).click();
    await page.getByText(text, { exact: true }).waitFor();
    if (!text.startsWith('等待')) await send(page).waitFor();
  }
  await page.getByText('正在回答', { exact: true }).waitFor();
  const message = page.getByText('正在回看的会议', { exact: true });
  await message.evaluate(el => el.scrollIntoView({ block: 'start' }));
  async function position() {
    return message.evaluate(el => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(() => {
      const { x, y, width, height } = el.getBoundingClientRect();
      resolve(el.contains(document.elementFromPoint(x + width / 2, y + height / 2)) ? y : null);
    }))));
  }
  const before = await position();
  assert.notEqual(before, null);
  await visibility(page, true);
  await message.waitFor({ state: 'hidden' });
  await visibility(page, false);
  assert.equal(await position(), before);
  await page.setViewportSize({ width: 844, height: 390 });
  assert.notEqual(await position(), null);
  await page.setViewportSize({ width: 375, height: 520 });
  assert.equal(await position(), before);
  backend.send('继续');
  await send(page).waitFor();
  assert.equal(await position(), before);
});
