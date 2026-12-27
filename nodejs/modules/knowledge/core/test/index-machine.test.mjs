import test from 'node:test';
import assert from 'node:assert/strict';
import { createIndexReader } from '@nexus/knowledge-core';

const config = {
  issuer: 'https://sso.example.org', origin: 'https://index.example.org',
  clientId: 'version-index', secret: 'example-secret', maxBytes: 50,
};
const version = {
  fileId: '181f5886-d8bd-4218-86ea-09f19afa6743',
  versionId: '6e21c795-31b5-451f-821f-f88cfd22ff29',
};
test('索引机器拒绝调用者指定身份、用途、地址和无效版本', async () => {
  let calls = 0;
  const read = createIndexReader(config, async () => { calls++; throw Error(); });
  for (const extra of [{ actor: 'user' }, { purpose: 'qa' }, { url: 'https://example.org/' }, { fileId: '' }])
    assert.deepEqual(await read({ ...version, ...extra }), { status: 'denied' });
  assert.equal(calls, 0);
});

test('只提交 File 受众，按固定版先取元数据再取正文，撤权或响应不完整时不交付任何资料', async () => {
  const metadata = { ...version, fileName: 'manual.txt', version: 3, type: 'text/plain' };
  const base = config.origin + '/api/file/files/' + version.fileId + '/versions/' + version.versionId + '/index/';
  let data = metadata;
  let response = () => new Response('V3', { headers: { 'Content-Type': 'application/octet-stream' } });
  const calls = [];
  const read = createIndexReader(config, async request => {
    assert.equal(request.redirect, 'error');
    assert.equal(request.credentials, 'omit');
    if (request.url === config.issuer + '/connect/token') {
      assert.equal((await request.formData()).get('target_application'), 'File');
      return Response.json({ token_type: 'Bearer', access_token: 'machine' });
    }
    assert.equal(request.headers.get('authorization'), 'Bearer machine');
    calls.push(request.url);
    if (request.url !== base + 'metadata') return response();
    return data instanceof Response ? data : Response.json(data);
  });
  const result = await read(version);
  assert.deepEqual(calls, [base + 'metadata', base + 'content']);
  assert.equal(result.status, 'ok');
  assert.deepEqual(result.value.metadata, metadata);
  assert.equal(result.value.content.toString(), 'V3');
  response = () => new Response('secret', { status: 404 });
  assert.deepEqual(await read(version), { status: 'denied' });
  response = () => new Response('x'.repeat(51), { headers: { 'Content-Type': 'application/octet-stream' } });
  assert.deepEqual(await read(version), { status: 'unavailable' });
  const before = calls.length;
  data = { ...metadata, versionId: version.fileId };
  assert.deepEqual(await read(version), { status: 'unavailable' });
  assert.equal(calls.length, before + 1);
  data = new Response('{"versionId":"other",' + JSON.stringify(metadata).slice(1),
    { headers: { 'content-type': 'application/json' } });
  assert.deepEqual(await read(version), { status: 'unavailable' });
  assert.equal(calls.length, before + 2);
});
