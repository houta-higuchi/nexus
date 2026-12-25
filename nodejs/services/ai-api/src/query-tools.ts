import {
  createToolCatalog, deviceQuery, manualQuery, type ToolResult,
} from '@nexus/tool-core';
import type { ChatTools } from './chat-model.js';

interface SyntheticServices {
  devices?: Parameters<typeof deviceQuery>[0];
  manual?: Parameters<typeof manualQuery>[0];
}

// 只由显式启动的合成宿主装配。受控摘要来自已校验的 Local 工具，不接收模型正文。
export function syntheticChatTools(users: string[], services: SyntheticServices = {}): ChatTools {
  const catalog = createToolCatalog();
  const tenantId = 'synthetic';
  for (const tool of [deviceQuery(services.devices), manualQuery(services.manual)]) {
    catalog.deploy(tool);
    catalog.configure(tool.definition, users.map(subjectId => ({
      subjectId, tenantId, assistantId: 'general', maxRisk: 1,
    })));
  }
  return ({ userId, assistantId, runId, text }, record) => {
    const compare = /手册|说明书/.test(text) && !/(?:不要|别|无需|不用|不查).*?(?:手册|说明书)/.test(text);
    const run = catalog.beginRun({
      tenantId, subjectId: userId, assistantId, runId, maxCalls: 4,
      scope: () => ({
        permissions: compare ? ['device.read', 'manual.read'] : ['device.read'],
        resources: compare ? ['E001', 'manual:E001:V3'] : ['E001'],
      }),
    });
    return () => run.discover().map(tool => ({
      ...tool, readOnly: true,
      async execute(input, id, signal) {
        const text = await tool.execute(input, id, signal);
        const result: ToolResult = JSON.parse(text);
        if (result.status === 'failed') {
          record(result.code === 'unknown' ? '查询结果未知，请先核对。' : '本次查询未成功，请核对范围及权限。');
        } else {
          record(result.summary);
        }
        return text;
      },
    }));
  };
}
