import assert from 'node:assert/strict';
import { once } from 'node:events';
import { createServer } from 'node:http';
import test from 'node:test';
import { createModelSession } from '@nexus/model-core';

async function receiver(t) {
  const requests = [];
  const server = createServer(async (request, response) => {
    let body = '';
    request.setEncoding('utf8');
    for await (const chunk of request) body += chunk;
    requests.push({ target: request.url.slice(1), body: JSON.parse(body) });
    response.end('ok');
  });
  server.listen(0, '127.0.0.1');
  await once(server, 'listening');
  t.after(() => new Promise(resolve => server.close(resolve)));
  return {
    requests,
    async send({ deployment, ...payload }, signal) {
      const response = await fetch('http://127.0.0.1:' + server.address().port + '/' + deployment, {
        method: 'POST', body: JSON.stringify(payload), signal,
      });
      return response.text();
    },
  };
}

const indexSpace = 'embed-v3/768/cosine';
const publicPart = { kind: 'user', level: 'Public', content: 'E001' };
const secret = { kind: 'document', level: 'Restricted', content: '受限标记-731' };
const capabilities = ['text', 'embedding', 'rerank', 'vision', 'ocr'];
const base = {
  provider: 'synthetic', model: 'demo', zone: 'dedicated', capabilities,
  levels: ['Public', 'Restricted'], indexSpace, maxInputBytes: 4096,
};
function session(send, purpose, deployments) {
  return createModelSession({
    revision: 'r1', purpose, selection: 'auto', authorized: () => true, notify() {}, send,
    routes: [{ purpose, selection: 'auto', deployments: deployments.map(d => d.id) }],
    deployments,
  });
}

test('各用途实际请求仅在专用且匹配能力的端点出现受限标记', async t => {
  const { send, requests } = await receiver(t);
  const purposes = ['inference', 'summary', 'embedding', 'rerank', 'vision', 'ocr'];
  for (const purpose of purposes) {
    const model = session(send, purpose, [
      { ...base, id: 'outside', zone: 'external' },
      { ...base, id: 'unsupported', capabilities: [] },
      { ...base, id: 'approved' },
    ]);
    const space = purpose === 'embedding' ? { indexSpace } : {};
    await model.invoke({ ...space, parts: [publicPart] });
    const kind = ['vision', 'ocr'].includes(purpose) ? 'media' : 'document';
    await model.invoke({ ...space, parts: [publicPart, { ...secret, kind }] });
  }
  assert.equal(requests.length, purposes.length * 2);
  for (const purpose of purposes) {
    const hits = requests.filter(r => r.body.purpose === purpose);
    assert.deepEqual(hits.map(r => r.target), ['outside', 'approved']);
    assert.equal(hits[1].body.parts[1].content, secret.content);
  }
  assert.doesNotMatch(JSON.stringify(requests.filter(r => r.target !== 'approved')), /受限标记/);
});

test('向量请求指定完整索引空间，无匹配空间即使有其他可用部署也不发送', async t => {
  const { send, requests } = await receiver(t);
  const other = { ...base, id: 'legacy', indexSpace: 'embed-v2/768/cosine' };
  const model = session(send, 'embedding', [other, { ...base, id: 'active' }]);
  await model.invoke({ indexSpace, parts: [secret] });
  assert.deepEqual(requests.map(r => r.target), ['active']);
  assert.equal(requests[0].body.indexSpace, indexSpace);
  await assert.rejects(model.invoke({ parts: [secret] }), { code: 'MODEL_UNAVAILABLE' });
  await assert.rejects(session(send, 'embedding', [other]).invoke({ indexSpace, parts: [secret] }),
    { code: 'MODEL_UNAVAILABLE' });
  assert.equal(requests.length, 1);
});
