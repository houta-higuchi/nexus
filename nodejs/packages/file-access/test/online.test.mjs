import assert from 'node:assert/strict';
import test from 'node:test';
import { onlineFileReader } from '@nexus/file-access';

const fileId = 'a538afcf-db61-419a-8143-daf85781a223';
const versionId = '0b8fdb18-218b-47ba-9c21-830f74fab2d4';
const session = { userToken: 'login-token', selection: [{ fileId, versionId }] };
const config = {
  authority: 'https://iam.test', file: 'https://file.test',
  credential: 'a'.repeat(48), sourceRevision: 'r1', targetRevision: 'r3',
};

test('only the selected version crosses the online delegation boundary, without the login token', async () => {
  let calls = 0;
  const reader = onlineFileReader(config, async () => 'machine-token', async request => {
    ++calls;
    assert.equal(request.redirect, 'error');
    if (calls === 1) {
      assert.equal(request.url, 'https://iam.test/authorization/v1/file-qa-delegations');
      assert.equal(request.headers.get('x-nexus-upstream-proof'), session.userToken);
      assert.equal(request.headers.get('x-nexus-subject-proof'), 'machine-token');
      const body = await request.json();
      assert.equal(body.source.api, 'FileQa.DelegateQa');
      assert.equal(body.target.operation, 'FileRead.Content');
      const { callId } = body.call;
      assert.deepEqual(body.call, { callId, purpose: 'qa', fileId, versionId, requireCurrent: false });
      return Response.json({ callId, chainId: 'chain', expiresAt: new Date(Date.now() + 45000).toISOString() },
        { headers: { 'x-nexus-delegation-proof': 'single-use' } });
    }
    assert.equal(request.url, 'https://file.test/internal/file/files/' + fileId + '/versions/' + versionId + '/qa/content?requireCurrent=false');
    assert.equal(request.headers.get('authorization'), 'Bearer machine-token');
    assert.equal(request.headers.get('x-nexus-upstream-proof'), 'single-use');
    assert.ok(!JSON.stringify([...request.headers]).includes(session.userToken));
    return new Response('manual 3', { headers: { 'content-type': 'application/octet-stream' } });
  });
  assert.equal(await reader.content(session, { fileId, versionId: fileId }), null);
  assert.equal(calls, 0);
  const result = await reader.content(session, { fileId, versionId });
  assert.equal(await new Response(result.value).text(), 'manual 3');
  assert.equal(result.chainId, 'chain');
  assert.equal(calls, 2);
});

test('an expired or mismatched receipt stops a metadata lookup before File', async () => {
  for (const change of [{ callId: versionId }, { expiresAt: '2000-01-01T00:00:00Z' }]) {
    let calls = 0;
    const reader = onlineFileReader(config, async () => 'service', async request => {
      calls++;
      const { call } = await request.json();
      return Response.json({ callId: call.callId, chainId: 'chain', expiresAt: new Date(Date.now() + 45000).toISOString(), ...change },
        { headers: { 'x-nexus-delegation-proof': 'opaque' } });
    });
    await assert.rejects(reader.metadata(session, { fileId, versionId }), { message: 'File unavailable' });
    assert.equal(calls, 1);
  }
});

test('a worker presents the relation only to IAM and sends a bound task and call to File', async () => {
  const { workerFileReader } = await import('@nexus/file-access');
  const taskId = crypto.randomUUID();
  const callId = crypto.randomUUID();
  let steps = 0;
  const reader = workerFileReader(config, async () => 'worker-token', async request => {
    if (++steps === 1) {
      const body = await request.json();
      assert.equal(body.mode, 'onBehalfTask');
      assert.equal(body.source.api, 'FileQa.Run');
      assert.deepEqual(body.call, { callId, taskId, purpose: 'qa', fileId, versionId, requireCurrent: false });
      assert.equal(request.headers.get('x-nexus-upstream-proof'), 'relation');
      return Response.json({ callId, chainId: 'chain', expiresAt: new Date(Date.now() + 45000).toISOString() },
        { headers: { 'x-nexus-delegation-proof': 'one-call' } });
    }
    assert.equal(request.headers.get('x-nexus-upstream-proof'), 'one-call');
    assert.equal(request.headers.get('x-nexus-task-id'), taskId);
    assert.equal(request.headers.get('x-nexus-call-id'), callId);
    assert.ok(!JSON.stringify([...request.headers]).includes('relation'));
    return new Response(null, { status: 204 });
  });
  assert.ok(await reader.check({ taskId, callId, proof: 'relation', selection: session.selection }, { fileId, versionId }));
  assert.equal(steps, 2);
});

test('online preview binds both ends and refuses a widened, malformed or oversized response', async () => {
  const target = { fileId, versionId };
  let output = { first: 3, lines: ['# 温度', '', '上限'] };
  const reader = onlineFileReader(config, async () => 'machine-token', async request => {
    const body = await request.json();
    if (request.url.startsWith(config.authority)) {
      assert.equal(body.source.api, 'FileQa.DelegatePreview');
      assert.equal(body.target.api, 'FileRead.Lines');
      const { callId } = body.call;
      assert.deepEqual(body.call, { callId, fileId, versionId, purpose: 'preview', first: 3, last: 5 });
      return Response.json({ callId, chainId: 'chain', expiresAt: new Date(Date.now() + 45000).toISOString() },
        { headers: { 'x-nexus-delegation-proof': 'single-use' } });
    }
    assert.equal(request.url, config.file + '/internal/file/files/' + fileId + '/versions/' + versionId + '/preview/lines');
    assert.deepEqual(body, { first: 3, last: 5 });
    return Response.json(output);
  });
  const open = () => reader.lines(session, target, 3, 5);
  assert.deepEqual((await open()).value, output);
  for (const bad of [{ ...output, first: 2 }, { ...output, content: 'file' },
    { first: 3, lines: ['a', '', 'b', 'extra'] }, { first: 3, lines: ['a\nb', '', 'b'] },
    { first: 3, lines: ['水'.repeat(22000), '', 'b'] }]) {
    output = bad;
    await assert.rejects(open(), { message: 'File unavailable' });
  }
  assert.equal(await reader.lines(session, target, 1, 101), null);
});

test('only a bound online download accepts a complete attachment with a safe name', async () => {
  const target = { fileId, versionId };
  const headers = { 'content-type': 'application/octet-stream', 'content-length': '3',
    'content-disposition': "attachment; filename*=UTF-8''%E6%B3%B5.txt" };
  let extra = {};
  const reader = onlineFileReader(config, async () => 'machine-token', async request => {
    if (request.url.startsWith(config.authority)) {
      const body = await request.json();
      assert.equal(body.source.api, 'FileQa.DelegateDownload');
      assert.equal(body.target.api, 'FileRead.Download');
      const { callId } = body.call;
      assert.deepEqual(body.call, { callId, fileId, versionId, purpose: 'download' });
      return Response.json({ callId, chainId: 'chain', expiresAt: new Date(Date.now() + 45000).toISOString() },
        { headers: { 'x-nexus-delegation-proof': 'single-use' } });
    }
    assert.equal(request.method, 'GET');
    assert.equal(request.url, config.file + '/internal/file/files/' + fileId + '/versions/' + versionId + '/download');
    return new Response('abc', { headers: { ...headers, ...extra } });
  });
  const download = () => reader.download(session, target);
  assert.equal(await reader.download(session, { fileId, versionId: fileId }), null);
  const { value } = await download();
  assert.equal(value.fileName, '泵.txt');
  assert.equal(await new Response(value.content).text(), 'abc');
  for (extra of [{ location: 'https://other.test' }, { 'content-length': '30' }, { 'content-type': 'text/html' },
    { 'content-disposition': 'inline' }, { 'content-disposition': "attachment; filename*=UTF-8''..%2Ffile" },
    { 'content-disposition': "attachment; filename*=UTF-8''evil%0A.txt" }]) {
    await assert.rejects(download(), { message: 'File unavailable' });
  }
});

test('Current is online-only, constrained to the original file and never pins an invented version', async () => {
  let calls = 0;
  const actual = crypto.randomUUID();
  const reader = onlineFileReader(config, async () => 'machine', async request => {
    if (++calls === 1) {
      const { call, target } = await request.json();
      assert.equal(target.operation, 'FileRead.Current');
      assert.deepEqual(call, { callId: call.callId, purpose: 'qa', fileId, requireCurrent: true });
      return Response.json({ callId: call.callId, chainId: 'chain', expiresAt: new Date(Date.now() + 45000).toISOString() },
        { headers: { 'x-nexus-delegation-proof': 'opaque' } });
    }
    assert.equal(request.url, 'https://file.test/internal/file/files/' + fileId + '/qa/current');
    return Response.json({ fileId, versionId: actual, fileName: 'manual.txt', version: 4, type: 'text/plain' });
  });
  assert.equal(await reader.current(session, crypto.randomUUID()), null);
  assert.equal(calls, 0);
  assert.equal((await reader.current(session, fileId)).value.versionId, actual);
  assert.equal(calls, 2);
});

test('当前版条件绑定每次在线和任务委派，并出现在实际版本路径', async () => {
  const { workerFileReader } = await import('@nexus/file-access');
  for (const job of [false, true]) {
    const read = (job ? workerFileReader : onlineFileReader)(config, async () => 'machine', async request => {
      if (request.url.startsWith('https://iam.test')) {
        const { call } = await request.json();
        assert.equal(call.versionId, versionId);
        assert.equal(call.requireCurrent, true);
        return Response.json({ callId: call.callId, chainId: 'chain', expiresAt: new Date(Date.now() + 45000).toISOString() },
          { headers: { 'x-nexus-delegation-proof': 'opaque' } });
      }
      assert.equal(request.url, 'https://file.test/internal/file/files/' + fileId + '/versions/' + versionId + '/qa/check?requireCurrent=true');
      return new Response(null, { status: 204 });
    });
    const actor = job ? { taskId: crypto.randomUUID(), callId: crypto.randomUUID(), proof: 'task', selection: session.selection } : session;
    assert.equal((await read.check({ ...actor, requireCurrent: true }, { fileId, versionId })).value, true);
    if (job) assert.equal(read.current, undefined);
  }
});

test('page preview binds one physical page and refuses originals, concatenation or download headers', async () => {
  const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/a6kAAAAASUVORK5CYII=', 'base64');
  let output = png;
  const reader = onlineFileReader(config, async () => 'machine-token', async request => {
    const body = await request.json();
    if (request.url.startsWith(config.authority)) {
      const { callId } = body.call;
      assert.equal(body.source.api, 'FileQa.DelegatePreview');
      assert.equal(body.target.api, 'FileRead.Page');
      assert.deepEqual(body.call, { callId, fileId, versionId, purpose: 'preview', page: 32 });
      return Response.json({ callId, chainId: 'chain', expiresAt: new Date(Date.now() + 45000).toISOString() },
        { headers: { 'x-nexus-delegation-proof': 'single-use' } });
    }
    assert.equal(request.url, config.file + '/internal/file/files/' + fileId + '/versions/' + versionId + '/preview/page');
    assert.deepEqual(body, { page: 32 });
    return new Response(output ?? png, { headers: { 'content-type': 'image/png', ...!output && { 'content-disposition': 'attachment' } } });
  });
  const open = (page = 32) => reader.page(session, { fileId, versionId }, page);
  assert.deepEqual((await open()).value, png);
  for (output of [Buffer.from('%PDF-1.7'), Buffer.concat([png, png]), Buffer.concat([png, Buffer.from('abc')]), null])
    await assert.rejects(open(), { message: 'File unavailable' });
  assert.equal(await open(0), null);
});

test('委派按状态和受控错误码区分明确拒绝与执行器或依赖不可用', async () => {
  for (const [status, code, denied] of [[401, 'Subject', true], [403, 'Operation', true],
    [401, 'Caller'], [409, 'Revision'], [403, 'Subject'], [401, 'Other'], [401, null]]) {
    const reader = onlineFileReader(config, async () => 'service', async () =>
      Response.json(code ? { code, correlationId: 'test' } : { code: 'Subject' }, { status }));
    const result = reader.check(session, { fileId, versionId });
    if (denied) assert.equal(await result, null);
    else await assert.rejects(result, { message: 'File unavailable' });
  }
});

test('委派回执和版本信息有重复键时均不交付', async () => {
  for (const target of ['receipt', 'metadata']) {
    const reader = onlineFileReader(config, async () => 'service', async request => {
      const receipt = request.method === 'POST';
      const valid = receipt
        ? { callId: (await request.json()).call.callId, chainId: 'chain', expiresAt: new Date(Date.now() + 45000).toISOString() }
        : { fileId, versionId, version: 3, type: 'text/plain', fileName: 'sample.txt' };
      const raw = JSON.stringify(valid);
      const key = receipt ? 'chainId' : 'versionId';
      return new Response((receipt ? 'receipt' : 'metadata') === target ? '{"' + key + '":"other",' + raw.slice(1) : raw,
        { headers: { 'content-type': 'application/json', 'x-nexus-delegation-proof': 'single-use' } });
    });
    await assert.rejects(reader.metadata(session, { fileId, versionId }), { message: 'File unavailable' });
  }
});
