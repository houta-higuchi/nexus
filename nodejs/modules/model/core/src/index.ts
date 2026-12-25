import {
  isModelSelection, ModelUnavailable, type Capability, type DataLevel, type ModelNotice, type ModelPart,
  type ModelPurpose, type ModelSelection, type ModelSession,
} from '@nexus/model-contracts';

export interface Deployment {
  id: string;
  provider: string;
  model: string;
  zone: 'external' | 'private' | 'dedicated';
  levels: DataLevel[];
  capabilities: Capability[];
  maxInputBytes: number;
  toolProtocol?: string;
  indexSpace?: string;
}

export interface Route {
  purpose: ModelPurpose;
  selection: ModelSelection;
  deployments: string[];
}

export interface ModelAttempt {
  revision: string;
  purpose: ModelPurpose;
  provider: string;
  model: string;
  deployment: string;
  indexSpace?: string;
  parts: Omit<ModelPart, 'level'>[];
}

export interface ModelOptions<T> {
  revision: string;
  purpose: ModelPurpose;
  selection: ModelSelection;
  routes: readonly Route[];
  deployments: readonly Deployment[];
  notify(notice: ModelNotice): void;
  authorized(deployment: string): boolean;
  send(request: ModelAttempt, signal?: AbortSignal): Promise<T>;
}

function permits(target: Deployment, { level }: ModelPart): boolean {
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

function matches(a: ModelSelection, b: ModelSelection) {
  return typeof a === 'string' ? a === b : typeof b === 'object' && a.model === b.model;
}

export function createModelSession<T>(options: ModelOptions<T>): ModelSession<T> {
  const { revision, purpose, routes, deployments } = options;
  const selection = structuredClone(options.selection);
  const route = isModelSelection(selection) && routes.find(r => r.purpose === purpose && matches(selection, r.selection));
  const candidates = structuredClone(route ? route.deployments.map(id => deployments.find(d => d.id === id)) : []);
  let current: Deployment | undefined;

  return {
    async invoke(input, signal) {
      signal?.throwIfAborted();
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
        if (!Number.isSafeInteger(target.maxInputBytes) ||
            Buffer.byteLength(JSON.stringify(request.parts)) > target.maxInputBytes) continue;
        if (current && current.id !== target.id) {
          options.notify({ type: 'model-switched', message: '原部署不再适用，已切换到获准的兼容部署。' });
        }
        signal?.throwIfAborted();
        current = target;
        return options.send(request, signal);
      }
      const error = new ModelUnavailable();
      options.notify({ type: 'model-unavailable', message: error.message });
      throw error;
    },
  };
}
