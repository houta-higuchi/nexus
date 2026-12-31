import assert from 'node:assert/strict';
import test from 'node:test';
import { createToolCatalog, deviceQuery } from '@nexus/tool-core';

test('设备工具对缺失两份输入的回答仅陈述已测数据、固定规则、覆盖口径和缺口', async () => {
  const catalog = createToolCatalog();
  const tool = deviceQuery();
  const subject = { subjectId: 'sample', assistantId: 'general', tenantId: 'demo' };
  catalog.deploy(tool);
  catalog.configure(tool.definition, [{ ...subject, maxRisk: 1 }]);
  const run = catalog.beginRun({
    ...subject, runId: 'run', maxCalls: 1, scope: () => ({ permissions: ['device.read'], resources: ['E001'] }),
  });
  const result = await run.invoke(tool.definition, {
    code: 'E001', from: '2026-01-01T00:00:00Z', to: '2026-01-06T00:00:00Z',
  }, 'q1');
  assert.equal(result.status, 'partial');
  assert.match(result.summary, /预期 5.*成功 3.*排除 0.*失败 2/);
  assert.match(result.summary, /缺失 2.*2026-01-04.*2026-01-05/);
  assert.match(result.summary, /仅限已测.*无法判断整个时段/);
  assert.match(result.summary, /76℃（超限）/);
  assert.doesNotMatch(result.summary, /均正常|全时段共/);
});
