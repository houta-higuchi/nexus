// 显式启动的回环 BFF 测试替身。独立进程、合成账号，不连接真实 IAM。
import { setTimeout as delay } from 'node:timers/promises';
import { createPersonalMemory, openPersonalMemory } from '@nexus/memory-core';
import { knowledge } from './knowledge-demo.mjs';
import { randomUUID } from 'node:crypto';
import { samples as fileSamples, sampleLaunches, openFileDemo } from './file-wait.mjs';
import { catalogToolChat, createAssistantApp, syntheticChatTools } from '@nexus/ai-api';

const sessions = new Map();
const users = new Map([['lin', '林舟'], ['chen', '陈晨']]);
const mode = process.argv[3];
const scenario = mode === 'attachments' ? await (await import('./attachments.mjs')).attachments() :
  mode === 'milestone' ? await (await import('./milestone.mjs')).milestone() : undefined;
const samples = scenario?.samples ?? fileSamples;
const launches = mode === 'file-wait' || mode === 'files' ? sampleLaunches : scenario?.launches;
const managed = mode === 'managed' ? await import('./admin-demo.mjs') : undefined;
const persistent = mode === 'memory' && process.env.ASSISTANT_TEST_DB
  ? openPersonalMemory(process.env.ASSISTANT_TEST_DB) : undefined;
if (mode === 'memory' && !persistent) throw Error('请提供隔离合成数据库 ASSISTANT_TEST_DB');
await persistent?.migrate();
const app = await createAssistantApp({
  memory: persistent ?? createPersonalMemory(),
  assistants: managed?.assistants,
  models: managed?.models,
  skillCatalog: managed?.skillCatalog,
  readTasks: mode === 'file-wait' ? (await openFileDemo()).readTasks :
    mode === 'tasks' ? await (await import('./task-demo.mjs')).openDemo() : scenario?.readTasks,
  knowledge: scenario?.knowledge ?? knowledge,
  ...mode === 'comparison' && (await (await import('./comparison-demo.mjs')).comparisonDemo()).options,
  launches,
  ...mode !== 'comparison' && { tools: managed
    ? catalogToolChat(managed.skillCatalog.catalog, managed.skillCatalog.context)
    : syntheticChatTools([...users.keys()]) },
  // 受控演示保留输入命令的时间，浏览器测试通过父进程精确放行。
  send: process.argv[3] === 'controlled' ? async (request, signal) => {
    const { text } = JSON.parse(request.parts.at(-1).content);
    if (text.startsWith('等待')) {
      if (process.send) {
        await new Promise(resolve => {
          process.once('message', resolve);
          process.send(text);
        });
      } else {
        await delay(15_000, undefined, { signal });
      }
    }
    return text.includes('计划')
      ? '把目标写成一句可验证的结果。\n按依赖顺序列出步骤，再确定本周可以完成的第一步。'
      : '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。';
  } : undefined,
  session: async token => {
    const row = sessions.get(token);
    return row && row.until > Date.now() ? row : null;
  },
});
const server = app.getHttpAdapter().getInstance();
server.addHook('onRequest', async (req, res) => {
  const { host, origin, cookie } = req.headers;
  if (!/^127\.0\.0\.1:\d+$/.test(host) || (req.method !== 'GET' &&
      (origin !== 'http://' + host || (req.url !== '/bff/login' && req.headers['x-nexus-csrf'] !== '1')))) {
    return res.code(403).send();
  }
  const token = /(?:^|; )assistantDemo=([\w-]+)/.exec(cookie ?? '')?.[1];
  req.headers.authorization = token ? 'Bearer ' + token : undefined;
});
// 隔离的来源替身以固定合成身份操作。浏览器只提交选择序号，不决定身份、应用或目标地址。
if (launches && mode !== 'attachments') {
  server.get('/bff/file-demo', async (_req, res) => {
    const nonce = randomUUID();
    res.type('text/html; charset=utf-8').header('Content-Security-Policy',
      "default-src 'none'; connect-src 'self'; frame-ancestors 'none'; script-src 'nonce-" + nonce + "'");
    return `<!doctype html><html lang="zh-CN"><meta charset="utf-8"><title>合成来源</title>
      <h1>File Admin 合成演示 · 林舟</h1>
      ${samples.map((file, i) => '<label><input type="checkbox" value="' + i + '">' +
        file.title + ' ' + file.versionId + '</label>').join('')}
      <button>询问 AI</button><p role="alert"></p>
      <script nonce="${nonce}">
        document.querySelector('button').onclick = async () => {
          const indices = Array.from(document.querySelectorAll('input:checked'), el => Number(el.value));
          const result = await fetch('/bff/file-demo', { method: 'POST',
            headers: { 'Content-Type': 'application/json', 'X-Nexus-CSRF': '1' }, body: JSON.stringify(indices) });
          if (!result.ok) document.querySelector('p').textContent = '请重新选择资料';
          else location.assign('/?launch=' + (await result.json()).launchId);
        };
      </script></html>`;
  });
  server.post('/bff/file-demo', async (req, res) => {
    const indices = req.body;
    if (!Array.isArray(indices) || !indices.length || indices.length > samples.length ||
        new Set(indices).size !== indices.length || indices.some(i => !Number.isInteger(i) || !samples[i])) {
      return res.code(400).send();
    }
    const files = indices.map(i => ({ fileId: samples[i].fileId, versionId: samples[i].versionId }));
    return { launchId: launches.issue({ sub: 'lin', source: 'File', target: 'Assistant', files }) };
  });
}
server.get('/bff/login', async (_req, res) => {
  res.type('text/html; charset=utf-8').header('Content-Security-Policy', "default-src 'none'; form-action 'self'; frame-ancestors 'none'");
  return `<!doctype html><html lang="zh-CN"><meta charset="utf-8"><title>合成登录</title>
    <h1>Nexus · 本地演示</h1><p>请选择合成账号，请勿输入真实资料。</p>
    <form method="post" action="/bff/login">
      <input name="returnUrl" type="hidden" value="${encodeURIComponent(_req.query.returnUrl ?? '/')}">
      <button name="account" value="lin">林舟</button>
      <button name="account" value="chen">陈晨</button>
    </form></html>`;
});
server.post('/bff/login', async (req, res) => {
  const sub = req.body.account;
  if (!users.has(sub)) return res.code(403).send();
  const url = new URL(decodeURIComponent(req.body.returnUrl), 'http://' + req.headers.host);
  if (url.origin !== 'http://' + req.headers.host) return res.code(400).send();
  const token = randomUUID();
  sessions.set(token, { sub, permissions: managed && sub === 'lin' ? ['Assistant.Access', 'Assistant.Repair'] : ['Assistant.Access'], until: Date.now() + 1800000 });
  res.header('Set-Cookie', 'assistantDemo=' + token + '; HttpOnly; SameSite=Strict; Path=/; Max-Age=1800');
  return res.redirect(url.href, 303);
});
server.get('/bff/user', async (req, res) => {
  const row = sessions.get(req.headers.authorization?.slice(7));
  if (!row || row.until < Date.now()) return res.code(401).send();
  return { demo: true, userId: row.sub, username: users.get(row.sub), permissions: row.permissions };
});
server.post('/bff/logout', async (req, res) => {
  sessions.delete(req.headers.authorization?.slice(7));
  return res.code(204).send();
});
await app.listen(Number(process.argv[2] ?? 3001), '127.0.0.1');
console.log(await app.getUrl());
