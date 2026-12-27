import test from 'node:test';
import assert from 'node:assert/strict';
import { fork } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { once } from 'node:events';
import { createServer } from 'vite';
import { chromium } from 'playwright-core';

async function setup(t, mode) {
  const backend = fork('services/ai-api/test/demo.mjs', ['0', mode], {
    env: { ...process.env, ASSISTANT_TASK_SCOPE: randomUUID() }, execArgv: [],
    cwd: new URL('../../../nodejs/', import.meta.url), stdio: ['ignore', 'pipe', 'inherit', 'ipc'],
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
  return { browser, base, backend };
}

test('未接通受控附件时不能选择、拖放或粘贴文件，普通问题仍可发送', { timeout: 180_000 }, async t => {
  const { browser, base } = await setup(t, 'default');
  for (const width of [1280, 375]) {
    const page = await browser.newPage({ viewport: { width, height: 800 } });
    await page.goto(base);
    await page.getByRole('button', { name: '林舟' }).click();
    const question = page.getByLabel('输入问题');
    await question.fill('准备会议');
    assert.equal(await page.locator('input[type=file]').count(), 0);
    assert.equal(await page.getByText('附件上传暂未开放').count(), 1);
    const writes = [];
    page.on('request', req => {
      if (req.method() === 'POST') writes.push(req.postData());
    });
    if (width === 375) {
      await page.getByRole('button', { name: '选择资料' }).click();
      const picker = page.getByRole('dialog', { name: '选择资料' });
      await picker.waitFor();
      assert.doesNotMatch(await picker.innerText(), /上传|拍照|相册|语音|扫码/);
      assert.equal(await page.locator('input[type=file], [capture]').count(), 0);
      await picker.getByRole('button', { name: '完成' }).click();
      await picker.waitFor({ state: 'hidden' });
      const blocked = await question.evaluate(el => {
        const image = new DataTransfer();
        image.items.add(new File(['合成图片'], '现场.png', { type: 'image/png' }));
        const paste = () => !el.dispatchEvent(new ClipboardEvent('paste', {
          bubbles: true, cancelable: true, clipboardData: image,
        }));
        const onlyImage = paste();
        image.setData('text/plain', '现场说明');
        return [onlyImage, paste()];
      });
      assert.deepEqual(blocked, [true, true]);
      assert.doesNotMatch(await page.locator('body').textContent(), /现场.png|现场说明/);
    }
    assert.deepEqual(await transfer(question), [true, true, true, false]);
    assert.equal(await question.inputValue(), '准备会议');
    assert.deepEqual(writes, []);
    await page.getByRole('button', { name: '发送' }).click();
    await page.locator('.reply:not(.running)').waitFor();
    assert.doesNotMatch(JSON.stringify(writes), /private|附件正文|现场|合成图片/);
    await page.close();
  }
});

function transfer(question, action) {
  return question.evaluate((el, action) => {
    const data = new DataTransfer();
    data.setData('text/plain', '附件正文');
    data.items.add(new File(['合成附件\nE001 上限为 69℃。'], 'private.txt', { type: 'text/plain' }));
    const init = { bubbles: true, cancelable: true, dataTransfer: data, clipboardData: data };
    const text = new DataTransfer();
    text.setData('text/plain', '准备会议');
    return [
      new DragEvent('dragover', init),
      new DragEvent('drop', init),
      new ClipboardEvent('paste', init),
      new ClipboardEvent('paste', { ...init, clipboardData: text }),
    ].filter(event => !action || (action === event.type && event.clipboardData !== text)).map(event => !el.dispatchEvent(event));
  }, action);
}

// 仅测试进程提供受控 File 回调。演示和部署入口均无文件传输路由。
test('三种方式添加的合成私有附件只对本人可见，过期后不能核验或复用', {
  skip: !process.env.ASSISTANT_TEST_DB && '需要隔离 PostgreSQL', timeout: 180000,
}, async t => {
  const { browser, base, backend } = await setup(t, 'attachments');
  const page = await browser.newPage();
  page.setDefaultTimeout(30000);
  async function step(action) {
    const result = once(backend, 'message', { signal: AbortSignal.timeout(30000) });
    backend.send(action);
    return (await result)[0];
  }
  await page.goto(base);
  await page.getByRole('button', { name: '林舟' }).click();
  await page.getByLabel('输入问题').waitFor();
  const sample = '合成附件\nE001 上限为 69℃。';
  await page.exposeFunction('attachSample', (name, text) => {
    assert.equal(name, 'private.txt');
    assert.equal(text, sample);
    return step({ create: text });
  });
  for (const action of ['choose', 'drop', 'paste']) {
    await page.goto(base + 'test/attachment-input.html');
    const target = page.getByLabel('私有附件');
    assert.equal(await target.count(), 1);
    if (action === 'choose') {
      await target.setInputFiles({ name: 'private.txt', mimeType: 'text/plain', buffer: Buffer.from(sample) });
    } else {
      assert.deepEqual(await transfer(target, action), [true]);
    }
    await page.getByText('private.txt · v1').waitFor();
    await page.getByLabel('输入问题').fill('E001 上限？');
    const sent = page.waitForResponse(r => r.url().endsWith('/messages'));
    await page.getByRole('button', { name: '发送', exact: true }).click();
    const response = await sent;
    assert.equal(response.status(), 202);
    await step('process');
    await page.getByRole('button', { name: '核验引用 1' }).click();
    await page.getByRole('dialog').getByText('E001 上限为 69℃。').waitFor();
    await page.getByRole('dialog').getByText('private.txt · v1 · 第 2 行').waitFor();
    if (action !== 'paste') continue;

    const { runId } = await response.json();
    const scope = response.request().postDataJSON().scope;
    assert.equal(scope.mode, 'selectedOnly');
    const [version] = scope.files;
    assert.equal(version.versionId, 'v1');
    const api = base + 'api/ai/';
    const conversation = new URL(page.url()).searchParams.get('conversation');
    const run = api + 'runs/' + runId;
    const { segments } = await (await page.request.get(run)).json();
    const paths = [api + 'conversations/' + conversation, run, run + '/events',
      run + '/evidence/' + segments[0].citations[0].evidenceId];
    async function hidden(client, status) {
      for (const path of paths) {
        const res = await client.request.get(path);
        assert.equal(res.status(), status, path);
        assert.doesNotMatch(await res.text(), /private|69℃/);
      }
      for (const path of ['tasks', 'conversations?q=69']) {
        const result = await client.request.get(api + path);
        assert.equal(result.status(), 200);
        assert.ok(!(await result.json()).some(row => row.conversationId === conversation));
      }
    }

    const other = await browser.newPage();
    await other.goto(base);
    await other.getByRole('button', { name: '陈晨' }).click();
    await other.getByLabel('输入问题').waitFor();
    await hidden(other, 404);
    const launchId = await step({ reuse: version });
    const reuse = client => client.request.post(api + 'conversations', {
      headers: { origin: new URL(base).origin, 'X-Nexus-CSRF': '1' },
      data: { assistantId: 'general', requestId: randomUUID(), launchId },
    });
    assert.equal((await reuse(other)).status(), 403);
    const reused = await reuse(page);
    assert.equal(reused.status(), 201);
    const next = api + 'conversations/' + (await reused.json()).conversationId;
    assert.equal((await page.request.get(next)).status(), 200);
    assert.equal(await step({ download: version, user: 'lin' }), sample);
    assert.equal(await step({ download: version, user: 'chen' }), null);
    assert.equal(await step({ download: { ...version, versionId: 'v2' }, user: 'lin' }), null);
    assert.deepEqual(await step('membership'), [{ fileId: 'public', versionId: 'v1' }]);
    await step({ expire: version });
    assert.equal(await step({ download: version, user: 'lin' }), null);
    assert.equal((await reuse(page)).status(), 403);
    assert.equal((await page.request.get(next)).status(), 403);
    await hidden(page, 403);
  }
});
