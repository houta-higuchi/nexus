import { createAssistantApp, iamSession } from '@nexus/ai-api';
import { openReadTasks } from '@nexus/assistant-core';

const operation = (name, allows) => ({
  operation: 'History.' + name, permission: 'Assistant.History', allows,
});

const routes = {
  'GET /api/ai/assistants': operation('List'),
  'GET /api/ai/conversations': operation('Search'),
  'POST /api/ai/conversations': operation('Create', body => !!body && body.launchId === undefined),
  'GET /api/ai/conversations/:id': operation('Read'),
  'DELETE /api/ai/conversations/:id': operation('Delete'),
  'POST /api/ai/conversations/:id/changes': operation('Change'),
  'POST /api/ai/conversations/:id/messages': operation('Ask', body =>
    body?.intent === 'ask' ? body.scope?.mode === 'auto' && body.skill === undefined :
      ['regenerate', 'reanalyze'].includes(body?.intent) && body.scope === undefined && body.skill === undefined),
  'GET /api/ai/runs/:id/events': operation('Events'),
  'GET /api/ai/tasks': operation('Tasks'),
};

// 用已批准的合成回答区分实际到达模型的祖先，避免记录原始模型请求。
async function send({ parts }) {
  if (parts.some(part => part.kind === 'tools')) throw Error('会话不应装配工具');
  const turns = parts.filter(part => part.kind === 'user').map(part => JSON.parse(part.content).text);
  if (turns.includes('临时问题') && turns.length !== 1) throw Error('临时会话包含其他输入');
  if (turns.includes('共同起点 甲')) {
    if (turns.includes('原稿') && !turns.includes('修订稿')) {
      return '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。';
    }
    if (turns.includes('修订稿') && !turns.includes('原稿')) {
      return '先用一句话点明结论。\n接着列出两项支持材料。\n最后写清希望读者采取的行动。';
    }
  }
  return '这里是合成演示环境。\n我可以示范如何准备会议、制定计划或整理写作提纲。';
}

export default async function start({ settings, https }) {
  if (!settings.database) throw Error('缺少隔离会话数据库');
  const store = openReadTasks(settings.database);
  await store.migrate();
  // 仅创建一个合成等待项供原用户返回会话，不接入任务执行器或文件服务。
  const share = crypto.randomUUID();
  const readTasks = {
    store,
    plan: ({ text }) => text === '等待示例' ? [{
      id: 'sample', fileId: 'pending', versionId: '1', stage: 'index', toolVersion: '1', share,
    }] : undefined,
    visible: async task => task.calls.length === 1 && task.calls[0].share === share,
  };
  return createAssistantApp({ session: iamSession({ ...settings, routes }), https, send, readTasks });
}
