import type { FeatureRule } from './role-features';

import { adminApi } from './admin';

export interface ApiEntry {
  code: string;
  name: string;
  operation: string;
  group?: string;
  description?: string;
  contractRef?: string;
  mode: string;
  subjects: string[];
  enabled: boolean;
  linkedFeatures?: FeatureRule;
  requiredFeatures?: FeatureRule;
  routes: { method: string; path: string; parameterTypes?: Record<string, string> }[];
}

export interface ApiCatalog {
  revision: string;
  moduleVersion: string;
  apis: ApiEntry[];
  roles: Record<string, string[]>;
  features: Record<string, string>;
  declaredSubjects: Record<string, string[]>;
}

export interface BatchOverride {
  revision: string;
  codes: string[];
  disabled?: boolean;
  subjects?: string[];
  linkedFeatures?: FeatureRule | null;
}

export interface ModuleKey {
  application: string;
  module: string;
}

function path({ application, module }: ModuleKey) {
  return `applications/${encodeURIComponent(application)}/modules/${encodeURIComponent(module)}/manifest`;
}

export function getApiCatalog(key: ModuleKey) {
  return adminApi<ApiCatalog>(path(key) + '/apis');
}

export function updateApiCatalog(key: ModuleKey, input: BatchOverride) {
  return adminApi<{ revision: string }>(path(key) + '/overrides', 'PUT', input);
}
