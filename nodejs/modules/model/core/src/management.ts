import { ModelUnavailable, isModelSelection, type ModelSelection, type ModelPurpose } from '@nexus/model-contracts';
import { createModelLedger, createModelSession, matches, permits, type Deployment, type Route, type ModelAttempt } from './session.js';
import type { Priority } from './schedule.js';

type Principal = { sub: string; permissions: readonly string[] };
interface Capacity {
  id: string;
  concurrency: number;
  tokens: number;
}
export interface ModelConfig {
  pools: Capacity[];
  deployments: (Capacity & { pool: string; inputMicros: number; outputMicros: number })[];
  routes: (Route & { priority: Priority })[];
}

export class ModelConfigError extends Error {
  constructor(readonly status: 400 | 403 | 409) { super(); }
}

function fields(value: unknown, keys: string[]): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value)
    && Object.keys(value).every(k => keys.includes(k)) && keys.every(k => Object.hasOwn(value, k));
}

function amount(value: unknown, min: number, max = Number.MAX_SAFE_INTEGER) {
  return typeof value === 'number' && Number.isSafeInteger(value) && value >= min && value <= max;
}

const purposes: ModelPurpose[] = ['inference', 'summary', 'embedding', 'rerank', 'vision', 'ocr'];
function valid(value: unknown, targets: Deployment[]): value is ModelConfig {
  if (!fields(value, ['deployments', 'pools', 'routes'])) return false;
  const { deployments, pools, routes } = value;
  if (!Array.isArray(pools) || !pools.length || pools.length > 16 ||
    !Array.isArray(deployments) || deployments.length !== targets.length ||
    !Array.isArray(routes) || !routes.length || routes.length > 32) return false;
  const capacity = ['id', 'concurrency', 'tokens'];
  const poolIds = new Set<string>();
  for (const pool of pools) {
    if (!fields(pool, capacity) || typeof pool.id !== 'string' || !/^[a-z][a-z0-9-]{0,31}$/.test(pool.id) ||
        poolIds.has(pool.id) || !amount(pool.concurrency, 1, 1000) || !amount(pool.tokens, 0)) return false;
    poolIds.add(pool.id);
  }
  const ids = new Set<string>();
  for (const item of deployments) {
    if (!fields(item, [...capacity, 'pool', 'inputMicros', 'outputMicros']) ||
        typeof item.id !== 'string' || !targets.some(t => t.id === item.id) || ids.has(item.id) ||
        typeof item.pool !== 'string' || !poolIds.has(item.pool) ||
        !amount(item.concurrency, 1, 1000) || !amount(item.tokens, 0) ||
        !amount(item.inputMicros, 0, 1000000) || !amount(item.outputMicros, 0, 1000000)) return false;
    ids.add(item.id);
  }
  const seen = new Set<string>();
  for (const route of routes) {
    if (!fields(route, ['purpose', 'selection', 'deployments', 'priority']) ||
        !purposes.some(p => p === route.purpose) || !isModelSelection(route.selection) ||
        !['interactive', 'analysis', 'index', 'backfill'].some(p => p === route.priority) ||
        !Array.isArray(route.deployments) || !route.deployments.length || route.deployments.length > 2 ||
        new Set(route.deployments).size !== route.deployments.length) return false;
    const choice = route.selection;
    for (const id of route.deployments) {
      const target = targets.find(t => t.id === id);
      if (!target || (typeof choice === 'object' && target.model !== choice.model)) return false;
    }
    const key = route.purpose + '/' + JSON.stringify(choice);
    if (seen.has(key)) return false;
    seen.add(key);
  }
  return routes.some(route => route.purpose === 'inference' && route.selection === 'auto');
}

export type ModelProbe = (request: ModelAttempt, signal: AbortSignal) => Promise<boolean>;

export function createModelReleases(catalog: Deployment[], seed: ModelConfig, probe: ModelProbe) {
  const targets = structuredClone(catalog);
  if (!valid(seed, targets)) throw new ModelConfigError(400);
  const versions = [structuredClone(seed)];
  const disabled = new Set<string>();
  const history: { deployment?: string; actor: string; action: string; at: string; active: number; revision: number }[] = [];
  let active = 1;
  let revision = 0;
  let draft: ModelConfig | undefined;
  let tested = false;

  const ledger = createModelLedger({ perRun: { requestsPerMinute: 32 } });
  function activate(version: number) {
    const config = versions[version - 1]!;
    const limits = (items: Capacity[]) => Object.fromEntries(items.map(({ id, tokens, concurrency }) =>
      [id, { tokens, concurrency }]));
    ledger.setCapacity(limits(config.pools), limits(config.deployments));
    active = version;
    draft = undefined;
    tested = false;
  }
  activate(1);

  function manage(user: Principal) {
    if (!user.sub || !user.permissions.includes('AiAdmin.Access') ||
        !user.permissions.includes('AiAdmin.Models.Manage')) throw new ModelConfigError(403);
  }

  async function verify(config: ModelConfig) {
    const signal = AbortSignal.timeout(5000);
    for (const route of config.routes) {
      const { purpose, selection } = route;
      for (const id of route.deployments) {
        const target = targets.find(t => t.id === id)!;
        const session = createModelSession({
          revision: 'preview', purpose, selection, deployments: [target], routes: [{ ...route, deployments: [id] }],
          authorized: candidate => !disabled.has(candidate), notify() {}, send: request => probe(request, signal),
        });
        const passed = await session.invoke({
          parts: [purpose === 'vision' || purpose === 'ocr'
            ? { kind: 'media', content: 'sample-page', level: target.levels[0] }
            : { kind: 'user', content: JSON.stringify({ text: '会议' }), level: target.levels[0] }],
          required: purpose === 'inference' ? ['stream', 'tools'] : [], indexSpace: target.indexSpace,
        }, signal);
        signal.throwIfAborted();
        if (passed !== true) throw new ModelConfigError(409);
      }
    }
  }

  return {
    ledger,
    allows(selection: ModelSelection) {
      const route = versions[active - 1]!.routes.find(r => r.purpose === 'inference' && matches(r.selection, selection));
      return !!route?.deployments.some(id => !disabled.has(id) && permits(targets.find(t => t.id === id)!,
        { kind: 'user', content: '', level: 'Restricted' }));
    },
    bind(purpose: ModelPurpose, selection: ModelSelection, revision = 'models-' + active) {
      const version = Number(revision.slice(7));
      const config = versions[version - 1];
      if (!config || revision !== 'models-' + version) throw new ModelUnavailable();
      const route = config.routes.find(r => r.purpose === purpose && matches(r.selection, selection));
      const deployments = route?.deployments.map(id => {
        const target = targets.find(t => t.id === id)!;
        const { pool, inputMicros, outputMicros } = config.deployments.find(t => t.id === id)!;
        return { ...target, pool, price: { revision: 'price-' + version, inputMicros, outputMicros } };
      }) ?? [];
      return {
        revision, routes: structuredClone(route ? [route] : []),
        deployments: structuredClone(deployments), priority: route?.priority,
        authorized: (id: string) => !disabled.has(id) && deployments.some(t => t.id === id),
      };
    },
    directory(user: Principal) {
      manage(user);
      return structuredClone({
        usage: ledger.records().map(({ userId, ...entry }) => entry),
        revision, active, disabled: [...disabled], tested, history, versions, draft, config: versions[active - 1]!,
        targets: targets.map(({ id, provider, model, zone, levels, capabilities }) =>
          ({ id, provider, model, zone, levels, capabilities })),
      });
    },
    async change(user: Principal, body: unknown) {
      manage(user);
      const keys = ['action', 'revision'];
      const action = body && typeof body === 'object' && 'action' in body ? body.action : undefined;
      if (action === 'rollback') keys.push('version');
      if (action === 'disable' || action === 'enable') keys.push('deployment');
      if (!fields(body, action === 'save' ? [...keys, 'config'] : keys) ||
          !amount(body.revision, 0)) throw new ModelConfigError(400);
      if (body.revision !== revision) throw new ModelConfigError(409);
      let deployment: string | undefined;
      switch (action) {
        case 'enable':
        case 'disable':
          if (typeof body.deployment !== 'string' || !targets.some(t => t.id === body.deployment)) throw new ModelConfigError(400);
          deployment = body.deployment;
          if (disabled.has(deployment) === (action === 'disable')) throw new ModelConfigError(409);
          tested = false;
          if (action === 'disable') disabled.add(deployment);
          else disabled.delete(deployment);
          break;
        case 'save':
          if (!valid(body.config, targets)) throw new ModelConfigError(400);
          draft = structuredClone(body.config);
          tested = false;
          break;
        case 'test':
          if (!draft) throw new ModelConfigError(409);
          tested = false;
          try { await verify(draft); } catch { throw new ModelConfigError(409); }
          if (body.revision !== revision) throw new ModelConfigError(409);
          tested = true;
          break;
        case 'publish':
          if (!draft || !tested) throw new ModelConfigError(409);
          activate(versions.push(draft));
          break;
        case 'rollback':
          if (typeof body.version !== 'number' || !amount(body.version, 1)) throw new ModelConfigError(400);
          if (!versions[body.version - 1] || active === body.version) throw new ModelConfigError(409);
          activate(body.version);
          break;
        default: throw new ModelConfigError(400);
      }
      history.push({ deployment, actor: user.sub, action, at: new Date().toISOString(), active, revision: ++revision });
      return { revision };
    },
  };
}
export type ModelReleases = ReturnType<typeof createModelReleases>;
