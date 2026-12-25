import test from 'node:test';
import assert from 'node:assert/strict';
import { fixture, image, output, question, firstDay, single } from './temperature-fixture.mjs';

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
  f.csv[0] += "\nE002,2026-01-01,7";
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
  const runner = await connectAnalysisRunner(child.stdout, child.stdin, image);
  const failures = ['if', "'bad' + 1"];
  const attempts = [];
  const f = await fixture(t, {
    ...runner,
    async analyze(job, signal) {
      // 仅在隔离管道的前两次提交中注入故障。成功的最终版本原样送入镜像。
      attempts.push(job.code);
      return runner.analyze({ ...job, code: failures.shift() ?? job.code }, signal);
    },
  });
  const first = await f.post();
  assert.equal(first.status, 201);
  const partial = await (await f.read((await first.json()).id)).json();
  assert.equal(partial.observedMean, 21.51);
  assert.equal(partial.image, image);
  assert.equal(partial.code, attempts[2]);
  assert.equal(new Set(attempts).size, 3);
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

test('工具返回语法和类型错误时换用受控修订，超限返回进度，隔离异常无重试', async t => {
  const f = await fixture(t, undefined, { maxRepairs: 1 });
  f.failures = ['syntax_error', 'type_error'];
  const failed = await f.post();
  assert.equal(failed.status, 409);
  assert.deepEqual((await failed.json()).progress, { reason: 'repair_limit', calls: 2, repairs: 1, completed: [] });
  assert.equal(f.calls.length, 2);
  assert.notEqual(f.calls[0].code, f.calls[1].code);
  f.failures = ['unavailable', 'type_error'];
  assert.equal((await f.post()).status, 503);
  assert.equal(f.calls.length, 3);
  const { id } = await (await f.post()).json();
  assert.equal(f.calls.length, 5);
  assert.equal((await (await f.read(id)).json()).code, f.calls[4].code);
});

test('两个日期范围只改变第二个的结束日，复用首份登记和图表', async t => {
  const f = await fixture(t);
  f.results = [output, single, single];
  const original = await f.post({ ...question, comparison: firstDay });
  assert.equal(original.status, 201);
  const a = await original.json();
  assert.equal(f.calls.length, 2);
  const chart = async id => (await f.read(id + '/chart')).json();
  const primary = await chart(a.id);
  const comparison = await chart(a.comparisonId);
  assert.deepEqual(comparison.option.series[0].data, [20.01]);
  const revised = { ...question, comparison: { ...firstDay, endExclusive: '2026-01-03' } };
  const b = await (await f.post(revised)).json();
  assert.equal(f.calls.length, 3);
  assert.equal(b.id, a.id);
  assert.notEqual(b.comparisonId, a.comparisonId);
  assert.deepEqual(await chart(b.id), primary);
  const changed = await chart(b.comparisonId);
  assert.deepEqual(changed.option.series[0].data, [20.01, null]);
  assert.notEqual(changed.resultDigest, comparison.resultDigest);
  assert.deepEqual(await (await f.post(revised)).json(), b);
  assert.equal(f.calls.length, 3);
});

test('进程退出后只恢复已复核登记，失败部分重新执行，撤权后不复用也不交付', async t => {
  const { fork } = await import('node:child_process');
  const { once } = await import('node:events');
  const { mkdtemp, rm } = await import('node:fs/promises');
  const { tmpdir } = await import('node:os');
  const { join } = await import('node:path');
  const home = await mkdtemp(join(tmpdir(), 'analysis-registry-'));
  const registryPath = join(home, 'results.sqlite');
  const child = fork(new URL('./temperature-restart.mjs', import.meta.url), [registryPath], { execArgv: [] });
  const response = once(child, 'message');
  const [status] = await once(child, 'exit');
  assert.equal(status, 0);
  const [failed] = await response;
  assert.equal(failed.status, 409);
  assert.equal(failed.calls, 3);
  const [id] = failed.progress.completed;
  assert.ok(id);
  assert.deepEqual(failed.progress, { reason: 'repair_limit', calls: 3, repairs: 1, completed: [id] });
  const f = await fixture(null, undefined, { registryPath, maxCalls: 1 });
  t.after(async () => {
    await f.close();
    await rm(home, { recursive: true, force: true });
  });
  assert.equal((await f.read(id)).status, 200);
  assert.equal((await f.read(id + '/chart')).status, 200);
  f.results = [single];
  const restored = await (await f.post({ ...question, comparison: firstDay })).json();
  assert.equal(restored.id, id);
  assert.ok(restored.comparisonId);
  assert.equal(f.calls.length, 1);
  f.allowed = false;
  assert.equal((await f.read(id + '/chart')).status, 403);
  assert.equal((await f.post()).status, 403);
  assert.equal(f.calls.length, 1);
});

test('版本、解析指纹、权限集合或主体不同均重新计算，过期清单禁止复用', async t => {
  const f = await fixture(t);
  f.output = single;
  const submit = async sub => (await (await f.post(firstDay, sub)).json()).id;
  const ids = [await submit()];
  f.version = 'v3';
  ids.push(await submit());
  f.csv[1] += '\nE002,2026-01-03,1';
  ids.push(await submit());
  f.permissions = f.permissions.filter(p => p !== 'analysis.code');
  ids.push(await submit());
  ids.push(await submit('other'));
  assert.equal(f.calls.length, 5);
  assert.equal(new Set(ids).size, 5);
  assert.equal((await f.read(ids[4])).status, 404);
  f.now = 5000;
  assert.equal((await f.post(firstDay)).status, 409);
  assert.equal(f.calls.length, 5);
});
