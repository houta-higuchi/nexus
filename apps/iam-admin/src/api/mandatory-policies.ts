import { adminApi } from './admin';

export interface ResourceKey {
  application: string;
  module: string;
  resource: string;
}

export interface PolicyValues {
  companyId: string;
  executor: string;
  maximumLevel: number;
}

export interface MandatoryPolicy {
  companyId?: null | string;
  executor?: null | string;
  executors: string[];
  maximumLevel?: null | number;
  version: number;
}

function path({ application, module, resource }: ResourceKey) {
  return `applications/${encodeURIComponent(application)}/modules/${encodeURIComponent(module)}/mandatory-policies/${encodeURIComponent(resource)}`;
}

export function getMandatoryPolicy(key: ResourceKey) {
  return adminApi<MandatoryPolicy>(path(key));
}

export function updateMandatoryPolicy(key: ResourceKey, version: number, values: PolicyValues) {
  const { companyId, executor, maximumLevel } = values;
  return adminApi(path(key), 'PUT', { version, companyId, executor, maximumLevel });
}
