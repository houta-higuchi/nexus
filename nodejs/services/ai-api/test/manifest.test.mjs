import test from 'node:test';
import assert from 'node:assert/strict';
import { createAssistantApp } from '@nexus/ai-api';
import { computeMembership, tableParser } from '@nexus/knowledge-core';

const cutoff = Date.parse('2026-01-01T00:00:00Z');
function fixture() {
  const base = {
    id: 'line', name: '测温', policy: 'current', include: [], exclude: [],
    rules: ['east', 'west'].map(id => ({ id, revision: 1, directory: { id, subtree: false } })),
  };
  const files = ['a', 'b'].map(fileId => ({
    fileId, directories: fileId === 'a' ? [['east'], ['west']] : [['west']],
    type: 'csv', tags: [], origin: 'file', current: 'v1', versions: ['v1'],
  }));
  const csv = new Map([['a:v1', 'E001,75'], ['b:v1', 'E001,76'], ['b:v2', 'E001,0']]);
  let inputs;
  const source = {
    now: () => cutoff,
    allows: async () => true,
    async open() {
      inputs = computeMembership(base, files).map(({ fileId, versionId, sources }) =>
        ({ fileId, versionId, matches: sources.length }));
      return { id: 'frozen', cutoff, expiresAt: cutoff + 60000, total: inputs.length };
    },
    async page(id, offset) {
      if (offset === 0) {
        files[1].versions.push('v2');
        files[1].current = 'v2';
      }
      return { id, offset, items: inputs.slice(offset, offset + 1), end: offset + 1 === inputs.length };
    },
    async read({ fileId, versionId }, signal) {
      const bytes = Buffer.from('设备,温度(℃)\n' + csv.get(fileId + ':' + versionId));
      return tableParser.parse({ fileId, versionId, type: 'text/csv', title: fileId, bytes }, signal);
    },
  };
  return { source, csv };
}

async function connect(t, source) {
  const app = await createAssistantApp({
    session: async sub => ({ sub, permissions: ['Assistant.Access'] }),
    statistics: source && ((sub, id) => sub === 'lin' && id === 'line' ? source : undefined),
  });
  await app.listen(0, '127.0.0.1');
  t.after(() => app.close());
  const url = await app.getUrl() + '/api/ai/knowledge-bases/line/temperature-statistics';
  return (sub = 'lin') => fetch(url, { method: 'POST', headers: { authorization: 'Bearer ' + sub } });
}

test('两个目录共享文件只计算一次，翻页中上传新版本只影响下次统计', async t => {
  const { source } = fixture();
  const request = await connect(t, source);
  const response = await request();
  assert.equal(response.status, 200);
  const result = await response.json();
  assert.equal(result.cutoff, cutoff);
  assert.equal(result.status, 'complete');
  assert.deepEqual(result.inputs, [
    { fileId: 'a', versionId: 'v1', status: 'success' },
    { fileId: 'b', versionId: 'v1', status: 'success' },
  ]);
  assert.deepEqual(result.rule, { id: 'synthetic-temperature-v1', operator: '>', limitCelsius: 75 });
  assert.deepEqual(result.coverage, {
    matched: 3, duplicates: 1, total: 2, unique: 2, success: 2, failed: 0, excluded: 0, missing: 0, ratio: 1,
  });
  assert.equal(result.overallExceeded, 1);
  const next = await (await request()).json();
  assert.equal(next.inputs[1].versionId, 'v2');
  assert.equal(next.overallExceeded, 0);
});

test('仅统计 E001，排除其他设备，任一工作表的关键行缺测时只披露核验成功的文件', async t => {
  const { source, csv } = fixture();
  const request = await connect(t, source);
  csv.set('a:v1', 'E002,90');
  const excluded = await (await request()).json();
  assert.equal(excluded.coverage.excluded, 1);
  assert.equal(excluded.coverage.ratio, 1);
  assert.equal(excluded.overallExceeded, 1);
  assert.equal(excluded.inputs[0].status, 'excluded');
  csv.set('a:v1', 'E001,90\nE001,');
  csv.set('b:v2', 'E001,76\nE001,76');
  const result = await (await request()).json();
  assert.equal(result.status, 'partial');
  assert.equal(result.reason, 'missing-input');
  assert.equal(result.observedExceeded, 2);
  assert.equal(result.observations, 2);
  assert.ok(!('overallExceeded' in result));
  assert.deepEqual(result.coverage, {
    matched: 3, duplicates: 1, total: 2, unique: 2, success: 1, failed: 1, excluded: 0, missing: 0, ratio: 0.5,
  });
  assert.equal(result.inputs[0].status, 'failed');
});

test('缺页、错页、重复版本或结束标记不可信时拒绝总体结论', async t => {
  const { source } = fixture();
  const request = await connect(t, source);
  const page = source.page;
  for (const fault of [
    () => { throw new Error('page lost'); },
    p => ({ ...p, id: 'other' }),
    p => ({ ...p, offset: 2 }),
    p => ({ ...p, items: [{ fileId: 'a', versionId: 'v2', matches: 1 }] }),
    p => ({ ...p, end: undefined }),
    p => ({ ...p, end: false }),
  ]) {
    source.page = async (id, offset) => offset ? fault(await page(id, offset)) : page(id, offset);
    const response = await request();
    assert.equal(response.status, 200);
    const result = await response.json();
    assert.equal(result.status, 'partial');
    assert.equal(result.reason, 'incomplete-manifest');
    assert.equal(result.coverage.missing, 1);
    assert.equal(result.coverage.unique, 1);
    assert.equal(result.coverage.ratio, 0.5);
    assert.ok(!('overallExceeded' in result));
  }
});

test('读取期间或交付时到期均停止总体结论，到期后不再翻页', async t => {
  const { source } = fixture();
  const request = await connect(t, source);
  const { read, page } = source;
  for (const expireOn of ['a', 'b']) {
    const pages = [];
    let now = cutoff;
    source.now = () => now;
    source.page = async (...args) => { pages.push(args[1]); return page(...args); };
    source.read = async (...args) => {
      if (args[0].fileId === expireOn) now += 60000;
      return read(...args);
    };
    const result = await (await request()).json();
    assert.equal(result.status, 'partial');
    assert.equal(result.reason, 'expired');
    assert.ok(!('overallExceeded' in result));
    assert.deepEqual(pages, expireOn === 'a' ? [0] : [0, 1]);
  }
});

test('没有清单授权、页间撤权或交付时旧版本失权不披露清单和已算数据', async t => {
  const disabled = await connect(t);
  assert.equal((await disabled()).status, 403);
  const { source } = fixture();
  const request = await connect(t, source);
  assert.equal((await request('other')).status, 403);
  const { read, page } = source;
  for (const revokeAfter of ['a', 'b']) {
    let revoked = false;
    const pages = [];
    source.allows = async (_id, files) => !revoked || !files.some(file => file.fileId === 'a');
    source.page = async (...args) => { pages.push(args[1]); return page(...args); };
    source.read = async (...args) => {
      if (args[0].fileId === revokeAfter) revoked = true;
      return read(...args);
    };
    const response = await request();
    assert.equal(response.status, 403);
    assert.doesNotMatch(await response.text(), /coverage|inputs|Exceeded|frozen/);
    assert.deepEqual(pages, revokeAfter === 'a' ? [0] : [0, 1]);
  }
  source.allows = async () => { throw new Error('secret'); };
  const response = await request();
  assert.equal(response.status, 503);
  assert.doesNotMatch(await response.text(), /secret|coverage|inputs|Exceeded|frozen/);
});

test('稳定清单缺少授权截止点、有效期、标识或总数时不接收普通分页', async t => {
  const { source } = fixture();
  const request = await connect(t, source);
  const { open } = source;
  for (const missing of ['expiresAt', 'cutoff', 'total', 'id']) {
    source.open = async () => ({ ...await open(), [missing]: undefined });
    assert.equal((await request()).status, 503);
  }
});
