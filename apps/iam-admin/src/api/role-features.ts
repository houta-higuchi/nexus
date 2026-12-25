import type { Explanation, ExplanationInput } from './explanations';

import { adminApi } from './admin';

export type FeatureRule = string | {
  children: FeatureRule[];
  operator: 'and' | 'or';
};

export type BusinessField = 'organizationId' | 'projectId';

export type Comparison =
  | { type: 'relation'; name: 'projectMember' }
  | { type: 'comparison'; field: BusinessField; operator: 'eq'; value: string }
  | { type: 'comparison'; field: 'owner'; operator: 'eq'; binding: 'currentUser' }
  | { type: 'comparison'; field: 'organization'; operator: 'eq' | 'in'; binding: 'assignment' | 'factory' | 'primary' }
  | { type: 'comparison'; field: 'businessDate'; operator: 'eq' | 'ge' | 'le'; value: string };

export interface ConditionGroup {
  type: 'and' | 'or';
  children: (Comparison | ConditionGroup)[];
}

export interface RowPolicy {
  condition: ConditionGroup;
  name: string;
  version: number;
}

export interface RoleFeatures {
  businessOptions?: Record<string, (BusinessField | 'projectMember')[]>;
  policies?: RowPolicy[];
  apis: {
    code: string;
    enabled: boolean;
    linkedFeatures: FeatureRule;
    name: string;
    permissions: string[];
    requiredFeatures?: FeatureRule;
  }[];
  available: Record<string, string>;
  contributions?: Record<string, string>;
  features: string[];
  machineSubjects?: string[];
  readOptions?: Record<string, ('hidden' | 'masked' | 'plain')[]>;
  reads?: Record<string, string>;
  queryOptions?: string[];
  queries?: string[];
  exportOptions?: string[];
  exports?: string[];
  writeOptions?: string[];
  writes?: string[];
  scopes?: Record<string, string>;
  revision: string;
}

export interface FeatureTarget {
  application: string;
  id: string;
  name: string;
}

function path(target: FeatureTarget) {
  return `roles/${target.id}/features/${encodeURIComponent(target.application)}`;
}

export function getRoleFeatures(target: FeatureTarget) {
  return adminApi<RoleFeatures>(path(target));
}

export function updateRoleFeatures(target: FeatureTarget, revision: string,
  features: string[], scopes?: Record<string, string>, machineSubjects?: string[],
  reads?: Record<string, string>, policy?: RowPolicy, writes?: string[], exports?: string[], queries?: string[]) {
  return adminApi(path(target), 'PUT', { features, revision, scopes, machineSubjects, reads, policy, writes, exports, queries });
}

export interface BusinessOption {
  code: string;
  name: string;
}

export function searchBusinessOptions(target: FeatureTarget, scope: string,
  field: BusinessField, search: string, cursor?: string) {
  return adminApi<{ items: BusinessOption[]; nextCursor?: string }>(
    path(target) + '/options', 'POST', { scope, field, search, cursor, limit: 20 },
  );
}

export interface SimulationRequest {
  application: string;
  role: string;
  change: {
    features: string[];
    machineSubjects: string[];
    policy?: RowPolicy;
    reads?: Record<string, string>;
    revision: string;
    scopes?: Record<string, string>;
    writes?: string[];
    exports?: string[];
    queries?: string[];
  };
  samples: ExplanationInput[];
}

export interface Simulation {
  baseline: string;
  incomplete: boolean;
  roles: { id: string; name: string }[];
  members: { subject: string; role: string; organization?: string; source: string }[];
  records: {
    change: 'added' | 'removed' | 'changed' | 'unchanged' | 'indeterminate';
    before: Explanation;
    after: Explanation;
  }[];
}

export function simulateRoleFeatures(input: SimulationRequest) {
  return adminApi<Simulation>('simulations', 'POST', input);
}

export function commitRoleFeatures(simulation: SimulationRequest, baseline: string) {
  return adminApi('simulations/commit', 'POST', { simulation, baseline });
}
