import { createServer } from 'node:http';
import { once } from 'node:events';

export async function httpDevice() {
  const requests = [];
  const credentials = [];
  const fields = { temperature: { type: 'number' }, unit: { type: 'string' }, note: { type: 'string' } };
  const operation = {
    operationId: 'readings',
    parameters: [
      { in: 'query', name: 'deviceId', required: true, schema: { type: 'string' } },
      { in: 'query', name: 'count', schema: { type: 'integer', minimum: 1, maximum: 10 } },
    ],
    responses: {
      200: { description: '合成读数', content: { 'application/json': { schema: {
        type: 'object', properties: {
          device: { type: 'string' },
          items: { type: 'array', items: { type: 'object', properties: fields } },
        },
      } } } },
    },
  };
  const spec = {
    openapi: '3.0.3', info: { title: '设备服务', version: '1' },
    servers: [{ url: 'https://untrusted.invalid' }],
    paths: {
      '/measurements': { get: operation, post: { operationId: 'write', responses: { 204: { description: '保存' } } } },
      '/other': { get: { ...operation, operationId: 'other' } },
    },
  };
  const state = {
    reply: { device: 'E001', items: [{ temperature: 73, unit: 'C', note: 'PRIVATE' }] },
    status: 200, token: 'synthetic', spec, fields, requests, credentials,
  };
  const server = createServer((req, res) => {
    res.setHeader('content-type', 'application/json');
    if (req.url === '/openapi') {
      res.statusCode = state.specStatus ?? 200;
      res.setHeader('location', '/other');
      return res.end(JSON.stringify(spec));
    }
    requests.push({ method: req.method, url: req.url, auth: req.headers.authorization });
    if (state.hang) return;
    res.statusCode = state.status;
    res.setHeader('location', '/other');
    res.end(JSON.stringify(state.reply));
  });
  server.listen(0, '127.0.0.1');
  await once(server, 'listening');
  state.close = () => { server.close(); server.closeAllConnections(); };
  state.service = {
    id: 'factory', origin: 'http://127.0.0.1:' + server.address().port, specPath: '/openapi',
    reads: [{
      operationId: 'readings', path: '/measurements', name: 'http_readings', description: '查询近期设备读数',
      resource: 'deviceId', limit: 'count', permission: 'device.read', sample: 'E001',
      fields: ['temperature', 'unit'], credentials: ['reader'], timeoutMs: 1000,
    }],
    async issue(scope) {
      credentials.push(scope);
      return state.token && state.token + '-' + scope.subjectId + '-' + scope.resource;
    },
  };
  return state;
}
