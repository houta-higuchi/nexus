import { adminApi } from './admin';

export type FeatureRule = string | {
  children: FeatureRule[];
  operator: 'and' | 'or';
};

export type Comparison =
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
  reads?: Record<string, string>, policy?: RowPolicy, writes?: string[]) {
  return adminApi(path(target), 'PUT', { features, revision, scopes, machineSubjects, reads, policy, writes });
}
