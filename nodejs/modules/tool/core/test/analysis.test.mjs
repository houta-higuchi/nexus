import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createToolCatalog, executePython } from '@nexus/tool-core';

const account = { tenantId: 'lab', subjectId: 'reader', assistantId: 'research', maxRisk: 2 };
const request = { handle: 'table-v1', code: "export({'metrics': {'total': 42}, 'rows': [1]})" };

function setup(runner, read, tenantId = 'lab') {
  const catalog = createToolCatalog();
  const user = { ...account, tenantId };
  const tool = executePython(read, runner);
  catalog.deploy(tool, runner.healthy);
  catalog.configure(tool.definition, [user]);
  const run = catalog.beginRun({
    ...user, runId: crypto.randomUUID(), maxCalls: 5,
    scope: () => ({ permissions: ['analysis.execute'], resources: ['table-v1', 'table-v2'] }),
  });
  return {
    discover: run.discover,
    invoke: (input, signal) => run.invoke(tool.definition, input, crypto.randomUUID(), signal),
  };
}

test('分析工具只解析被选中且获准的句柄，调用时重查隔离状态', async () => {
  let available = true;
  const calls = [];
  const run = setup({ healthy: () => available }, async (handle, { subjectId }) => {
    calls.push([handle, subjectId]);
    return null;
  });
  assert.deepEqual(run.discover().map(tool => tool.name), ['execute_python']);
  assert.equal((await run.invoke({ ...request, handle: 'table-v3' })).code, 'denied');
  assert.equal((await run.invoke({ ...request, rows: [{}] })).code, 'invalid_input');
  assert.equal((await run.invoke({ ...request, image: 'other' })).code, 'invalid_input');
  assert.equal((await run.invoke(request)).code, 'denied');
  available = false;
  assert.deepEqual(run.discover(), []);
  assert.equal((await run.invoke(request)).code, 'unavailable');
  assert.deepEqual(calls, [['table-v1', 'reader']]);
});

test('分析工具仅提交所选表和代码，保留可信的输入版本、镜像和代码指纹', async () => {
  const submitted = [];
  const image = 'sha256:' + 'b'.repeat(64);
  const runner = {
    healthy: () => true,
    async analyze(job) {
      submitted.push(job);
      return { reason: 'success', image, data: { metrics: { total: 42 }, rows: [1] } };
    },
  };
  const run = setup(runner, async handle => ({
    rows: [{ a: 42 }], version: handle, secret: 'never submit',
  }));
  const result = await run.invoke(request);
  assert.equal(result.status, 'success');
  assert.deepEqual(submitted, [{ tenant: 'lab', rows: [{ a: 42 }], code: request.code }]);
  assert.deepEqual(result.data.metrics, { total: 42 });
  assert.equal(result.data.version, 'table-v1');
  assert.equal(result.data.image, image);
  assert.match(result.data.codeDigest, /^sha256:[0-9a-f]{64}$/);
});

test('工具经受信管道调用独立 Runner，镜像不符时拒绝调用', {
  skip: !process.env.ANALYSIS_TEST_IMAGE,
}, async t => {
  const { mkdtemp, rm } = await import('node:fs/promises');
  const { tmpdir } = await import('node:os');
  const { join } = await import('node:path');
  const { spawn } = await import('node:child_process');
  const { once } = await import('node:events');
  const { connectAnalysisRunner } = await import('@nexus/tool-core');
  async function connect(image) {
    const home = await mkdtemp(join(tmpdir(), 'analysis-controller-'));
    const child = spawn('python3', ['analysis.py', image], {
      cwd: new URL('../../../../../fast-api/runner-probe/', import.meta.url),
      env: { PATH: process.env.PATH, HOME: home },
    });
    const exited = once(child, 'exit');
    t.after(async () => {
      child.stdin.end();
      await exited;
      await rm(home, { recursive: true });
    });
    return connectAnalysisRunner(child.stdout, child.stdin, image);
  }
  const runner = await connect(process.env.ANALYSIS_TEST_IMAGE);
  const read = async handle => handle === request.handle
    ? { version: 'v1', rows: [{ a: 37 }, { a: 5 }] } : null;
  const run = setup(runner, read);
  assert.equal(run.discover().length, 1);
  const result = await run.invoke({
    ...request,
    code: "export({'metrics': {'sum': sum(row['a'] for row in json.load(open(INPUT)))}, 'rows': [1,2]})",
  });
  assert.equal(result.status, 'success');
  assert.deepEqual(result.data.metrics, { sum: 42 });
  assert.equal(result.data.image, process.env.ANALYSIS_TEST_IMAGE);
  const bad = setup(await connect('sha256:' + '0'.repeat(64)), read);
  assert.deepEqual(bad.discover(), []);
  assert.equal((await bad.invoke(request)).code, 'unavailable');
});

test('受信侧按声明的输出契约拒绝多余字段和非法指标', async () => {
  const image = 'sha256:' + 'a'.repeat(64);
  const data = { metrics: { total: 2 }, rows: [1] };
  const runner = { healthy: () => true, analyze: async () => ({ reason: 'success', image, data }) };
  const read = async () => ({ rows: [{ a: 2 }], version: 'v1' });
  const run = setup(runner, read);
  const result = await run.invoke(request);
  const { Ajv } = await import('ajv');
  const validate = new Ajv().compile(executePython(read, runner).definition.output);
  assert.equal(validate(result.data), true);
  data.metrics.total = Infinity;
  assert.equal((await run.invoke(request)).code, 'invalid_output');
  data.metrics.total = 2;
  data.image = 'untrusted';
  assert.equal((await run.invoke(request)).code, 'invalid_output');
});
