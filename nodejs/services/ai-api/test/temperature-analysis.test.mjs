import test from 'node:test';
import assert from 'node:assert/strict';
import { createAssistantApp } from '@nexus/ai-api';
import { tableParser } from '@nexus/knowledge-core';

const image = 'sha256:' + 'a'.repeat(64);
const question = { question: 'E001 的平均温度？', start: '2026-01-01', endExclusive: '2026-01-04' };
const output = { metrics: { total: 4301, mean: 2151 }, rows: [1, 3] };

async function fixture(t, runner) {
  const state = {
    permissions: ['Assistant.Access', 'analysis.execute', 'analysis.read', 'analysis.code', 'analysis.inputs', 'analysis.chart'],
    allowed: true, now: 1000, calls: [], output,
    csv: ['E001,2026-01-01,20.01', 'E001,2026-01-03,23'],
  };
  const source = {
    now: () => state.now,
    allows: async (id, files) => !files.some(file => file.fileId === 'a' && file.versionId === 'v2') ||
      (id === 'frozen' && state.allowed),
    open: async () => ({ id: 'frozen', cutoff: 1000, expiresAt: 5000, total: 2 }),
    page: async (id, offset) => ({
      id, offset, end: offset === 1 && !state.truncated,
      items: [{ fileId: offset ? 'b' : 'a', versionId: 'v2', matches: offset ? 1 : 2 }],
    }),
    read: async (file, signal) => tableParser.parse({
      ...file, type: 'text/csv', title: '日温',
      bytes: Buffer.from('设备,日期,温度(℃)\n' + state.csv[file.fileId === 'a' ? 0 : 1]),
    }, signal),
  };
  const app = await createAssistantApp({
    session: async sub => ({ sub, permissions: state.permissions }),
    statistics: (_sub, id) => id === 'line' ? source : undefined,
    analysisRunner: runner ?? {
      healthy: () => true,
      analyze: async job => {
        state.calls.push(job);
        state.afterRun?.();
        return { reason: 'success', image, data: state.output };
      },
    },
  });
  await app.listen(0, '127.0.0.1');
  t.after(() => app.close());
  const url = await app.getUrl() + '/api/ai/knowledge-bases/line/temperature-analyses';
  state.post = (body = question) => fetch(url, {
    method: 'POST', body: JSON.stringify(body), headers: { authorization: 'Bearer lin', 'content-type': 'application/json' },
  });
  state.read = (path, sub = 'lin') => fetch(url + '/' + path, { headers: { authorization: 'Bearer ' + sub } });
  return state;
}

test('缺测一天只发布已观察均值，附上冻结版本、代码、来源映射和独立覆盖口径', async t => {
  const f = await fixture(t);
  const response = await f.post();
  assert.equal(response.status, 201);
  const { id } = await response.json();
  const result = await (await f.read(id)).json();
  assert.deepEqual(f.calls[0].rows, [{ id: 1, hundredths: 2001 }, { id: 3, hundredths: 2300 }]);
  assert.equal(result.status, 'partial');
  assert.equal(result.observedMean, 21.51);
  assert.equal(result.overallMean, undefined);
  assert.deepEqual(result.coverage, { expected: 3, observed: 2, missing: ['2026-01-02'], ratio: 2 / 3 });
  assert.equal(result.cutoff, 1000);
  assert.equal(result.files.matched, 3);
  assert.equal(result.files.duplicates, 1);
  assert.equal(result.conditions.offset, '+08:00');
  assert.equal(result.days[2].source.fileId, 'b');
  assert.equal(result.inputs[0].versionId, 'v2');
  assert.equal(result.image, image);
  assert.equal(result.code, f.calls[0].code);
  assert.match(result.codeDigest, /^sha256:[a-f0-9]{64}$/);
  assert.match(result.resultDigest, /^sha256:[a-f0-9]{64}$/);
});

test('漏报、重复、冒认缺失行或伪造总和与平均值均不得交付', async t => {
  const f = await fixture(t);
  for (const patch of [{ rows: [1] }, { rows: [1, 1] }, { rows: [1, 2] },
    { metrics: { total: 4302, mean: 2151 } }, { metrics: { total: 4301, mean: 2150 } }]) {
    f.output = { ...output, ...patch };
    const response = await f.post();
    assert.equal(response.status, 409);
    assert.doesNotMatch(await response.text(), /mean|4301|id/);
  }
  f.truncated = true;
  assert.equal((await f.post()).status, 409);
  assert.equal(f.calls.length, 5);
});

test('完整数据复算，负半分向远离零的方向舍入，禁止提交代码或歧义问题', async t => {
  const f = await fixture(t);
  for (const patch of [{ code: 'pass' }, { question: '统计超温次数' }, { start: '2026-02-30' }]) {
    assert.equal((await f.post({ ...question, ...patch })).status, 400);
  }
  assert.equal(f.calls.length, 0);
  f.csv = ['E001,2026-01-01,-0.10', 'E001,2026-01-02,-0.11'];
  f.output = { rows: [1, 2], metrics: { total: -21, mean: -11 } };
  const { id } = await (await f.post({ ...question, endExclusive: '2026-01-03' })).json();
  const result = await (await f.read(id)).json();
  assert.equal(result.status, 'complete');
  assert.equal(result.overallMean, -0.11);
  assert.equal(result.coverage.ratio, 1);
});

test('图表只由已核验数据生成，缺日断开，拒绝脚本、外链、回调及计算侧自带的选项', async t => {
  const f = await fixture(t);
  for (const chart of [{ formatter: 'function(){}' }, { symbol: 'image://https://example.org' }, { title: '<script>' }]) {
    assert.equal((await f.post({ ...question, chart })).status, 400);
    f.output = { ...output, chart };
    assert.equal((await f.post()).status, 503);
  }
  f.output = output;
  const { id } = await (await f.post()).json();
  const chart = await (await f.read(id + '/chart')).json();
  assert.deepEqual(chart.option, {
    xAxis: { type: 'category', data: ['2026-01-01', '2026-01-02', '2026-01-03'] },
    yAxis: { type: 'value', name: '℃' },
    series: [{ type: 'line', connectNulls: false, data: [20.01, null, 23] }],
  });
  assert.equal(chart.resultDigest, (await (await f.read(id)).json()).resultDigest);
});

test('结果、方法、输入、代码与图表按当前授权交付，撤销旧版本后拒绝读取或登记', async t => {
  const f = await fixture(t);
  const { id } = await (await f.post()).json();
  assert.equal((await f.read(id, 'other')).status, 404);
  const permissions = f.permissions;
  f.permissions = ['Assistant.Access', 'analysis.read'];
  const summary = await (await f.read(id)).json();
  assert.ok(summary.method);
  assert.equal(summary.code, undefined);
  assert.equal(summary.inputs, undefined);
  assert.equal(summary.days, undefined);
  assert.equal((await f.read(id + '/chart')).status, 403);
  assert.equal((await f.post()).status, 403);
  f.permissions = permissions;
  f.allowed = false;
  for (const path of [id, id + '/chart']) {
    const response = await f.read(path);
    assert.equal(response.status, 403);
    assert.doesNotMatch(await response.text(), /image|method|observed|series|2001/);
  }
  f.allowed = true;
  f.afterRun = () => { f.allowed = false; };
  assert.equal((await f.post()).status, 403);
  f.allowed = true;
  f.now = 5000;
  assert.equal((await f.read(id)).status, 410);
  assert.equal((await f.read(id + '/chart')).status, 410);
});

test('HTTP 经独立 Runner 复算完整及缺行数据，结果关联核准镜像', {
  skip: !process.env.ANALYSIS_TEST_IMAGE,
}, async t => {
  const { mkdtemp, rm } = await import('node:fs/promises');
  const { tmpdir } = await import('node:os');
  const { join } = await import('node:path');
  const { spawn } = await import('node:child_process');
  const { once } = await import('node:events');
  const { connectAnalysisRunner } = await import('@nexus/tool-core');
  const home = await mkdtemp(join(tmpdir(), 'analysis-controller-'));
  const image = process.env.ANALYSIS_TEST_IMAGE;
  const child = spawn('python3', ['analysis.py', image], {
    cwd: new URL('../../../../fast-api/runner-probe/', import.meta.url),
    env: { PATH: process.env.PATH, HOME: home },
  });
  const exited = once(child, 'exit');
  t.after(async () => {
    child.stdin.end();
    await exited;
    await rm(home, { recursive: true });
  });
  const f = await fixture(t, await connectAnalysisRunner(child.stdout, child.stdin, image));
  const first = await f.post();
  assert.equal(first.status, 201);
  const partial = await (await f.read((await first.json()).id)).json();
  assert.equal(partial.observedMean, 21.51);
  assert.equal(partial.image, image);
  assert.equal(partial.status, 'partial');
  f.csv[0] += '\nE001,2026-01-02,-13.00';
  const { id } = await (await f.post()).json();
  const full = await (await f.read(id)).json();
  assert.equal(full.overallMean, 10);
  assert.equal(full.coverage.ratio, 1);
  assert.notEqual(full.resultDigest, partial.resultDigest);
  const chart = await (await f.read(id + '/chart')).json();
  assert.deepEqual(chart.option.series[0].data, [20.01, -13, 23]);
});
