import { adminApi } from './admin';

export type FeatureRule = string | {
  children: FeatureRule[];
  operator: 'and' | 'or';
};

export interface RoleFeatures {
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
  features: string[], scopes?: Record<string, string>, machineSubjects?: string[], reads?: Record<string, string>) {
  return adminApi(path(target), 'PUT', { features, machineSubjects, reads, revision, scopes });
}
