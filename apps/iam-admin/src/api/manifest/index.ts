import { adminApi } from '#/api/admin';

export interface Entry {
  code: string;
  name: string;
  enabled?: boolean;
  routes?: { method: string; path: string }[];
}
export interface Manifest {
  moduleVersion: string;
  features: Entry[];
  apis: Entry[];
  resources: Entry[];
}
export interface Catalog {
  application: string;
  module: string;
  revision: string;
  manifest: Manifest;
  conflict?: null | string;
  overrides: Record<string, { enabled?: boolean; subjects?: string[] }>;
}

function path(application: string, module: string) {
  return `applications/${encodeURIComponent(application)}/modules/${encodeURIComponent(module)}/manifest`;
}

export function getManifest(application: string, module: string, revision?: string) {
  const suffix = revision ? `/history/${encodeURIComponent(revision)}` : '';
  return adminApi<Catalog>(path(application, module) + suffix);
}

export function previewManifest(application: string, module: string, candidate: Manifest) {
  return adminApi<Catalog>(path(application, module) + '/preview', 'POST', candidate);
}
