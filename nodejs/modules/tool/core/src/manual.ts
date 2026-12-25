import { isDeepStrictEqual } from 'node:util';
import type { Invocation, LocalTool } from './catalog.js';

const page = {
  code: 'E001', version: 'V3', page: 32, limitCelsius: 75, advice: '超限时建议复核传感器读数。',
};

export async function syntheticManual(invocation: Invocation) {
  if (!invocation.resources.includes('manual:E001:V3')) throw new Error('无手册权限');
  return { ...page };
}

export function manualQuery(read = syntheticManual): LocalTool {
  return {
    definition: {
      name: 'manual_query', version: '1', permission: 'manual.read', risk: 1,
      displayName: '合成设备手册', category: 'manual', source: 'synthetic',
      timeoutMs: 5000, cancellable: true, idempotent: true,
      description: '读取 E001 的合成手册 V3',
      parameters: { type: 'object', properties: {}, additionalProperties: false },
      output: { const: { ...page } },
    },
    check: (_, resources) => resources.includes('manual:E001:V3') ? undefined : 'denied',
    async execute(_, invocation) {
      const data = await read(invocation);
      if (!isDeepStrictEqual(data, page)) return { status: 'failed', code: 'invalid_output' };
      return {
        status: 'success', data,
        summary: '合成手册 ' + data.version + ' 第 ' + data.page + ' 页，' +
          data.code + ' 上限 ' + data.limitCelsius + '℃。' + data.advice,
      };
    },
  };
}
