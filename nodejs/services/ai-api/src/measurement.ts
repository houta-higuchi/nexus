import { createToolCatalog, deviceQuery, type ToolResult } from '@nexus/tool-core';
import type { Measurements, Question } from '@nexus/assistant-core';

// 与自动范围隔离。只能查询演示故障和已知时段，不接受模型指定的设备或时间参数。
export function measurementTool(question: Question) {
  const { userId, assistantId, runId, allowsDevice, text } = question;
  const query = { code: 'E001', from: '2026-01-01T00:00:00Z', to: '2026-01-06T00:00:00Z' };
  if (!/\bE001\b/i.test(text) || !/上报|实测|测量/.test(text) || /不要|无需|不查|不用/.test(text) ||
      !allowsDevice?.(query.code)) return;
  const catalog = createToolCatalog();
  const tool = deviceQuery();
  const identity = { subjectId: userId, assistantId, tenantId: 'synthetic' };
  catalog.deploy(tool);
  catalog.configure(tool.definition, [{ ...identity, maxRisk: 1 }]);
  const run = catalog.beginRun({
    ...identity, runId, maxCalls: 1,
    scope: () => allowsDevice(query.code) ? { permissions: ['device.read'], resources: [query.code] } : null,
  });
  const [device] = run.discover();
  if (!device) return;
  return {
    ...device,
    description: '查验合成设备 E001 在 2026 年 1 月 1 至 5 日的上报。',
    parameters: { type: 'object', properties: {}, additionalProperties: false },
    async execute(_input: unknown, id: string, signal: AbortSignal) {
      question.verifyKnowledge?.();
      const result: ToolResult = JSON.parse(await device.execute(query, id, signal));
      if (result.status === 'failed' || !allowsDevice(query.code)) throw new Error('无法核实设备上报');
      const { records } = result.data as Pick<Measurements, 'records'>;
      const source = question.evidence.registerMeasurements(id, {
        deviceId: query.code, from: query.from, to: query.to, records, excerpt: result.summary,
      });
      return JSON.stringify({ ...source, status: result.status });
    },
  };
}
