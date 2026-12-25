import type { LocalTool, ToolDefinition, ToolResult } from './types.js';
import { createHash } from 'node:crypto';
import { parseDocument } from 'yaml';
import { canManage, type Manager } from './release.js';

interface ReadOperation {
  name: string;
  description: string;
  operationId: string;
  path: string;
  permission: string;
  sample: string;
  resource: string;
  limit: string;
  fields: string[];
  credentials: string[];
  timeoutMs: number;
}

export interface TrustedHttpService {
  id: string;
  origin: string;
  specPath: string;
  reads: ReadOperation[];
  issue(scope: {
    tenantId: string; subjectId: string; assistantId: string;
    credential: string; permission: string; resource: string; operationId: string;
  }, signal: AbortSignal): Promise<string | null>;
}

export class HttpToolError extends Error {
  constructor(readonly status: 400 | 403 | 409 | 503) {
    super('受信查询暂不可用');
  }
}

function requireManager(actor: Manager) {
  if (!canManage(actor)) throw new HttpToolError(403);
}

function record(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new HttpToolError(400);
  return value as Record<string, unknown>;
}

function get(value: unknown, ...keys: string[]): unknown {
  for (const key of keys) value = record(value)[key];
  return value;
}

function digest(value: unknown) {
  return createHash('sha256').update(JSON.stringify(value)).digest('hex');
}

// 唯一的网络地址来自宿主配置。忽略 OpenAPI 的 servers，不解析引用。
function endpoint(origin: string, path: string) {
  const url = new URL(origin);
  if (url.origin !== origin || (url.protocol !== 'https:' &&
      !(url.protocol === 'http:' && url.hostname === '127.0.0.1')) ||
      !/^(\/[a-zA-Z0-9_-][\w.-]*)+$/.test(path)) throw new HttpToolError(400);
  return new URL(path, origin);
}

async function bounded(response: Response, max: number) {
  if (!response.body) throw new HttpToolError(503);
  const chunks = [];
  let bytes = 0;
  for await (const chunk of response.body) {
    bytes += chunk.length;
    if (bytes > max) throw new HttpToolError(503);
    chunks.push(chunk);
  }
  return new TextDecoder('utf-8', { fatal: true }).decode(Buffer.concat(chunks));
}

async function document(service: TrustedHttpService) {
  try {
    const response = await fetch(endpoint(service.origin, service.specPath), {
      redirect: 'error', signal: AbortSignal.timeout(3000),
    });
    if (response.status !== 200) {
      await response.body?.cancel();
      throw new HttpToolError(503);
    }
    const doc = parseDocument(await bounded(response, 256 * 1024));
    if (doc.errors.length || doc.warnings.length) throw new HttpToolError(503);
    const spec = record(doc.toJS({ maxAliasCount: 0 }));
    if (typeof spec.openapi !== 'string' || !/^3\.[01]\.\d+$/.test(spec.openapi)) throw new HttpToolError(503);
    return record(spec.paths);
  } catch {
    throw new HttpToolError(503);
  }
}

function inspect(paths: Record<string, unknown>, read: ReadOperation) {
  const { path, operationId, fields, credentials, resource, limit } = read;
  const route = record(paths[path]);
  const op = record(route.get);
  if (route.parameters || route.$ref || op.operationId !== operationId || op.requestBody || op.$ref ||
      !Array.isArray(op.parameters) || op.parameters.length !== 2) throw new HttpToolError(400);
  const parameters = op.parameters.map(record);
  const query = (name: string) => record(parameters.find(p => p.name === name && p.in === 'query')?.schema);
  const count = query(limit);
  if (query(resource).type !== 'string' || count.type !== 'integer') throw new HttpToolError(400);
  const minimum = Math.max(1, Number(count.minimum ?? 1));
  const maximum = Math.min(20, Number(count.maximum ?? 20));
  if (!Number.isSafeInteger(minimum) || !Number.isSafeInteger(maximum) || maximum < minimum) throw new HttpToolError(400);
  const schema = get(op, 'responses', '200', 'content', 'application/json', 'schema');
  const array = get(schema, 'properties', 'items');
  if (get(schema, 'type') !== 'object' || get(schema, 'properties', 'device', 'type') !== 'string' ||
      get(array, 'type') !== 'array' || get(array, 'items', 'type') !== 'object') throw new HttpToolError(400);
  const properties = record(get(array, 'items', 'properties'));
  const types = new Map<string, string>();
  for (const field of fields) {
    if (!/^[a-zA-Z]\w{0,31}$/.test(field) || field in Object.prototype || !Object.hasOwn(properties, field)) continue;
    const type = get(properties[field], 'type');
    if (typeof type === 'string' && ['string', 'boolean', 'number', 'integer'].includes(type)) types.set(field, type);
  }
  return {
    types,
    view: { operationId, resource, limit, minimum, maximum, credentials, fields: [...types.keys()], schema: digest(op) },
  };
}

export function createHttpTools(services: TrustedHttpService[], catalog: { deploy(tool: LocalTool): void; list(): ToolDefinition[] }) {
  const trusted = services.map(({ issue, ...settings }) => ({ ...structuredClone(settings), issue }));
  function lookup(id: string) {
    const service = trusted.find(s => s.id === id);
    if (!service) throw new HttpToolError(400);
    return service;
  }
  return {
    async register(actor: Manager, id: string, body: unknown) {
      requireManager(actor);
      const service = lookup(id);
      const data = record(body);
      const { version, operationId, credential, fields, count, schema } = data;
      const read = service.reads.find(candidate => candidate.operationId === operationId);
      if (!read || Object.keys(data).length !== 6 ||
          typeof version !== 'string' || !/^[a-zA-Z0-9_.-]{1,32}$/.test(version) ||
          typeof credential !== 'string' || !read.credentials.includes(credential) ||
          !Array.isArray(fields) || !fields.length || fields.length > 8 || new Set(fields).size !== fields.length ||
          typeof count !== 'number' || !Number.isSafeInteger(count) || typeof schema !== 'string') throw new HttpToolError(400);
      const { view, types } = inspect(await document(service), read);
      if (schema !== view.schema) throw new HttpToolError(409);
      if (count < view.minimum || count > view.maximum || !fields.every(field => types.has(field))) throw new HttpToolError(400);
      const projection = Object.fromEntries(fields.map(field => [field, types.get(field)!]));
      const tool = httpRead(service, read, { version, credential, count, projection, schema });
      try { catalog.deploy(tool); }
      catch { throw new HttpToolError(409); }
      return { name: read.name, version };
    },
    list(actor: Manager) {
      requireManager(actor);
      return trusted.map(s => s.id);
    },
    async preview(actor: Manager, id: string) {
      requireManager(actor);
      const service = lookup(id);
      const paths = await document(service);
      const registered = catalog.list();
      return service.reads.map(read => {
        const versions = registered.filter(tool => tool.name === read.name && tool.category === 'http');
        try {
          const { view } = inspect(paths, read);
          const changedVersions = versions.filter(tool => record(tool.output).schema !== view.schema).map(t => t.version);
          return { ...view, available: true, changedVersions };
        } catch {
          return { operationId: read.operationId, available: false, changedVersions: versions.map(t => t.version) };
        }
      });
    },
  };
}

interface Selection {
  version: string;
  credential: string;
  count: number;
  projection: Record<string, string>;
  schema: string;
}

function project(value: unknown, projection: Selection['projection'], token: string) {
  const row = record(value);
  return Object.fromEntries(Object.entries(projection).map(([field, type]) => {
    const item = row[field];
    const valid = type === 'integer' ? Number.isSafeInteger(item)
      : type === 'number' ? Number.isFinite(item)
      : type === 'boolean' ? typeof item === 'boolean'
      : typeof item === 'string' && Buffer.byteLength(item) <= 128 && !item.includes(token);
    if (!valid) throw new HttpToolError(400);
    return [field, item];
  }));
}

function partialCoverage(value: unknown, succeeded: number, count: number) {
  const { expected, failed, excluded, missing } = record(value);
  if (typeof expected !== 'number' || typeof failed !== 'number' || typeof excluded !== 'number' ||
      ![expected, failed, excluded].every(Number.isSafeInteger) || !succeeded || expected > count ||
      expected !== succeeded + failed + excluded || failed < 1 || excluded < 0 ||
      !Array.isArray(missing) || missing.length !== failed || new Set(missing).size !== failed ||
      !missing.every(i => Number.isInteger(i) && i > 0 && i <= expected)) throw new HttpToolError(400);
  return { expected, succeeded, failed, excluded, missing: missing.map(String) };
}

function httpRead(service: TrustedHttpService, read: ReadOperation, selection: Selection): LocalTool {
  const { version, credential, count, projection } = selection;
  const { operationId, permission, timeoutMs, description } = read;
  const target = endpoint(service.origin, read.path);
  const source = { service: service.id, operation: operationId, version };
  return {
    definition: {
      name: read.name, version, description, displayName: description, category: 'http',
      source: 'HTTP · ' + service.id, permission, risk: 1, timeoutMs, cancellable: true, idempotent: true,
      parameters: {
        type: 'object', additionalProperties: false, required: ['code'],
        properties: { code: { type: 'string', pattern: '^[A-Za-z0-9_-]{1,32}$' } },
      },
      // 目录按完整定义拒绝同版本覆盖。登记文件中不保存请求地址和凭据。
      output: { projection, count, schema: selection.schema, revision: digest([target.href, read, selection]) },
    },
    sample: { input: { code: read.sample }, resources: [read.sample] },
    check(input, resources) {
      if (!resources.includes((input as { code: string }).code)) return 'denied';
    },
    async execute(input, invocation): Promise<ToolResult> {
      const { tenantId, subjectId, assistantId, signal } = invocation;
      const { code } = input as { code: string };
      const token = await service.issue({
        tenantId, subjectId, assistantId, resource: code, permission, credential, operationId,
      }, signal).catch(() => null);
      if (!token || signal.aborted) return { status: 'failed', code: 'denied' };
      const url = new URL(target);
      url.searchParams.set(read.resource, code);
      url.searchParams.set(read.limit, String(count));
      const response = await fetch(url, {
        signal, redirect: 'error', headers: { authorization: 'Bearer ' + token },
      }).catch(() => null);
      if (!response || ![200, 206].includes(response.status)) {
        await response?.body?.cancel();
        return { status: 'failed', code: response && [401, 403].includes(response.status) ? 'denied' : 'unavailable' };
      }
      try {
        const result = record(JSON.parse(await bounded(response, 64 * 1024)));
        if (result.device !== code || !Array.isArray(result.items) || result.items.length > count) {
          return { status: 'failed', code: 'invalid_output' };
        }
        const items = result.items.map(item => project(item, projection, token));
        const data = { source: { ...source, code }, items };
        const lines = [
          [service.id, operationId, 'v' + version, code].join(' · '),
          ...items.map(item => Object.entries(item).map(([field, value]) => field + ' = ' + value).join('，')),
        ];
        if (!items.length) lines.push('指定范围没有记录。');
        if (response.status === 206) {
          const coverage = partialCoverage(result.coverage, items.length, count);
          const { expected, succeeded, failed, excluded, missing } = coverage;
          lines.push('预期 ' + expected + ' 条，成功 ' + succeeded + ' 条，失败 ' + failed +
            ' 条，排除 ' + excluded + ' 条，缺失 ' + missing.join('、') + '。');
          return { status: 'partial', summary: lines.join('\n'), data, coverage };
        }
        if (result.coverage !== undefined) return { status: 'failed', code: 'invalid_output' };
        return { status: 'success', summary: lines.join('\n'), data };
      } catch {
        return { status: 'failed', code: 'invalid_output' };
      }
    },
  };
}
