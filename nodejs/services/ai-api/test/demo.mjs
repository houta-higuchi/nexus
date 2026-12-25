// 显式启动的回环 BFF 测试替身。独立进程、合成账号，不连接真实 IAM。
import { setTimeout as delay } from 'node:timers/promises';
import { randomUUID } from 'node:crypto';
import { createAssistantApp, syntheticChatTools } from '@nexus/ai-api';

const sessions = new Map();
const users = new Map([['lin', '林舟'], ['chen', '陈晨']]);
const app = await createAssistantApp({
  readTasks: process.argv[3] === 'tasks' ? await (await import('./task-demo.mjs')).openDemo() : undefined,
  tools: syntheticChatTools([...users.keys()]),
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
  sessions.set(token, { sub, permissions: ['Assistant.Access'], until: Date.now() + 1800000 });
  res.header('Set-Cookie', 'assistantDemo=' + token + '; HttpOnly; SameSite=Strict; Path=/; Max-Age=1800');
  return res.redirect(url.href, 303);
});
server.get('/bff/user', async (req, res) => {
  const row = sessions.get(req.headers.authorization?.slice(7));
  if (!row || row.until < Date.now()) return res.code(401).send();
  return { userId: row.sub, username: users.get(row.sub), permissions: row.permissions };
});
server.post('/bff/logout', async (req, res) => {
  sessions.delete(req.headers.authorization?.slice(7));
  return res.code(204).send();
});
await app.listen(Number(process.argv[2] ?? 3001), '127.0.0.1');
console.log(await app.getUrl());
