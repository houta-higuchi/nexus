import type { Deployment, ModelAttempt } from './deployment.js';
import type { Metering, ModelCall } from './usage.js';
export type { Deployment, ModelAttempt, Price } from './deployment.js';
export { createModelLedger, ModelTransientError, type Metering, type ModelCall } from './usage.js';
import {
  isModelSelection, ModelUnavailable, type Capability, type ModelNotice, type ModelPart,
  type ModelPurpose, type ModelSelection, type ModelSession,
} from '@nexus/model-contracts';

export interface Route {
  purpose: ModelPurpose;
  selection: ModelSelection;
  deployments: string[];
}

export interface ModelOptions<T> {
  revision: string;
  purpose: ModelPurpose;
  selection: ModelSelection;
  routes: readonly Route[];
  deployments: readonly Deployment[];
  notify(notice: ModelNotice): void;
  authorized(deployment: string): boolean;
  metering?: Metering;
  send(request: ModelAttempt, signal: AbortSignal | undefined, call: ModelCall): Promise<T>;
}

export function permits(target: Deployment, { level }: ModelPart): boolean {
  switch (level) {
    case 'Public':
    case 'Internal':
      return target.levels.includes(level);
    case 'Restricted':
      return target.zone === 'dedicated' && target.levels.includes(level);
    default:
      return (target.zone === 'private' || target.zone === 'dedicated') &&
        target.levels.includes(level === 'Confidential' ? level : 'Unclassified');
  }
}

export function matches(a: ModelSelection, b: ModelSelection) {
  return typeof a === 'string' ? a === b : typeof b === 'object' && a.model === b.model;
}

export function createModelSession<T>(options: ModelOptions<T>): ModelSession<T> {
  const { revision, purpose, routes, deployments } = options;
  const scope = options.metering && { ...options.metering };
  const selection = structuredClone(options.selection);
  const route = isModelSelection(selection) && routes.find(r => r.purpose === purpose && matches(selection, r.selection));
  const candidates = structuredClone(route ? route.deployments.map(id => deployments.find(d => d.id === id)) : []);
  let turns = 0;
  let current: Deployment | undefined;

  return {
    async invoke(input, signal) {
      signal?.throwIfAborted();
      const turn = ++turns;
      const { parts, indexSpace, toolProtocol, required = [] } = structuredClone(input);
      const capability = purpose === 'inference' || purpose === 'summary' ? 'text' : purpose;
      const capabilities = new Set<Capability>([capability, ...required]);
      if (purpose !== 'ocr' && parts.some(p => p.kind === 'media')) capabilities.add('vision');
      const tools = parts.some(p => p.kind === 'tools' || p.kind === 'result');
      const ordered = current ? [current, ...candidates.filter(d => d !== current)] : candidates;
      for (const target of ordered) {
        if (!target || options.authorized(target.id) !== true) continue;
        if (!current && typeof selection === 'object' && target.model !== selection.model) continue;
        if (!parts.length || !parts.every(part => permits(target, part))) continue;
        if (purpose === 'embedding' && (!indexSpace?.trim() || target.indexSpace !== indexSpace)) continue;
        if (![...capabilities].every(cap => target.capabilities.includes(cap))) continue;
        if (tools && (!target.capabilities.includes('tools') || !toolProtocol || target.toolProtocol !== toolProtocol)) continue;

        const request: ModelAttempt = {
          revision, purpose, provider: target.provider, model: target.model, deployment: target.id,
          ...(purpose === 'embedding' ? { indexSpace } : {}),
          parts: parts.map(({ kind, content }) => ({ kind, content })),
        };
        const inputBytes = Buffer.byteLength(JSON.stringify(request.parts));
        if (!Number.isSafeInteger(target.maxInputBytes) || inputBytes > target.maxInputBytes) continue;
        if (current && current.id !== target.id) {
          options.notify({ type: 'model-switched', message: '原部署不再适用，已切换到获准的兼容部署。' });
        }
        signal?.throwIfAborted();
        current = target;
        if (scope) {
          const reserveTokens = scope.maxOutputBytes === undefined ? scope.reserveTokens :
            Math.max(scope.reserveTokens, inputBytes + scope.maxOutputBytes);
          return scope.ledger.execute({ ...scope, reserveTokens }, turn, target, request, () => {
            if (options.authorized(target.id) !== true) throw new ModelUnavailable();
            signal?.throwIfAborted();
          }, call => options.send(structuredClone(request), signal, call), signal);
        }
        return options.send(request, signal, { id: crypto.randomUUID(), firstToken() {}, report() {} });
      }
      const error = new ModelUnavailable();
      options.notify({ type: 'model-unavailable', message: error.message });
      throw error;
    },
  };
}
