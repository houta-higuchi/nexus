import { createAssistantApp, personalSession } from '@nexus/ai-api';

export default ({ settings, https }) => createAssistantApp({
  session: personalSession(settings), https,
  send: async () => '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。',
});
