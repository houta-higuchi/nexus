// 仅显式启动的本机回环测试 BFF，使用独立 Cookie 与合成身份。
import { httpDevice } from './http-device.mjs';
import { knowledge } from './knowledge-demo.mjs';
import { randomUUID } from 'node:crypto';
import { createSkillReleases } from '@nexus/skill-core';
import { createAssistantReleases } from '@nexus/assistant-core';
import { createAdminApp, createManagedModels } from '@nexus/ai-api';
import { createToolCatalog, deviceQuery, openLocalToolRegistry } from '@nexus/tool-core';

const accounts = new Map([
  ['admin', ['AiAdmin.Access', 'AiAdmin.Models.Manage', 'AiAdmin.Tools.Read', 'AiAdmin.Tools.Manage', 'AiAdmin.Knowledge.Manage', 'AiAdmin.Assistants.Manage', 'AiAdmin.Skills.Manage']],
  ['user', ['Assistant.Access']],
]);
const sessions = new Map();
const grant = { tenantId: 'factory', subjectId: 'lin', assistantId: 'repair', maxRisk: 1 };
const registry = process.env.AI_TOOL_DEMO_DB
  ? openLocalToolRegistry(process.env.AI_TOOL_DEMO_DB, 'admin-demo')
  : undefined;
const catalog = createToolCatalog(Date.now, {
  registry,
  bindings: [{ id: 'repair-team', label: '维修助手 · 维修组', grants: [grant] }],
});
const device = deviceQuery();
if (process.argv[3] !== 'managed') device.definition.description = 'PRIVATE_CREDENTIAL';
catalog.deploy(device);
catalog.deploy(device);
catalog.configure(device.definition, [grant]);

const pending = deviceQuery();
pending.definition.version = '2';
catalog.deploy(pending);

const backup = deviceQuery();
backup.definition.name = 'device_backup';
backup.definition.displayName = '备用设备温度查询';
catalog.deploy(backup, () => false);
catalog.configure(backup.definition, [grant]);

export const models = createManagedModels();
export const assistants = createAssistantReleases();
export const skillCatalog = {
  skills: createSkillReleases(), catalog,
  context: () => ({
    tenantId: grant.tenantId, maxCalls: 4,
    scope: () => ({ permissions: ['device.read'], resources: ['E001'] }),
  }),
};
const upstream = await httpDevice();
const app = await createAdminApp({
  models,
  httpServices: [upstream.service],
  skills: skillCatalog.skills,
  assistants,
  knowledge,
  catalog,
  async session(token) {
    const row = sessions.get(token);
    if (row && row.until > Date.now()) return row;
    sessions.delete(token);
    return null;
  },
});
const server = app.getHttpAdapter().getInstance();
server.addHook('onClose', async () => upstream.close());
if (registry) {
  const heartbeat = setInterval(() => catalog.heartbeat(), 10_000);
  server.addHook('onClose', async () => {
    clearInterval(heartbeat);
    registry.close();
  });
}
server.addHook('onRequest', async (req, res) => {
  const { host, cookie, origin } = req.headers;
  if (!/^127\.0\.0\.1:\d+$/.test(host) || (req.method !== 'GET' &&
    (origin !== 'http://' + host || (req.url !== '/bff/login' && req.headers['x-nexus-csrf'] !== '1')))) {
    return res.code(403).send();
  }
  const token = /(?:^|; )aiAdminDemo=([\w-]+)/.exec(cookie ?? '')?.[1];
  req.headers.authorization = token ? 'Bearer ' + token : undefined;
});

server.get('/bff/login', async (_req, res) => {
  res.type('text/html; charset=utf-8').header('Content-Security-Policy',
    "default-src 'none'; frame-ancestors 'none'; form-action 'self'");
  return `<!doctype html><html lang="zh-CN"><meta charset="utf-8"><title>AI Admin · 合成登录</title>
    <h1>Nexus · AI Admin</h1><p>本地合成数据演示，请选择账号。</p>
    <form action="/bff/login" method="post">
      <button name="account" value="admin">管理账号</button>
      <button name="account" value="user">助手用户</button>
    </form></html>`;
});
server.post('/bff/login', async (req, res) => {
  const sub = req.body?.account;
  if (!accounts.has(sub)) return res.code(403).send();
  sessions.delete(req.headers.authorization?.slice(7));
  const token = randomUUID();
  sessions.set(token, { sub, permissions: accounts.get(sub), until: Date.now() + 1800000 });
  res.header('Set-Cookie', 'aiAdminDemo=' + token + '; HttpOnly; SameSite=Strict; Path=/; Max-Age=1800');
  return res.redirect('/', 303);
});
server.post('/bff/logout', async (req, res) => {
  sessions.delete(req.headers.authorization?.slice(7));
  res.header('Set-Cookie', 'aiAdminDemo=; HttpOnly; SameSite=Strict; Path=/; Max-Age=0');
  return res.code(204).send();
});
const port = process.argv[3] === 'managed' ? process.argv[4] : process.argv[2];
await app.listen(Number(port ?? 3002), '127.0.0.1');
console.log(await app.getUrl());
