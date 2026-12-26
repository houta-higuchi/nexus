import { adminApi, listPages } from '#/api/admin';

export interface Organization {
  enabled: boolean;
  id: string;
  kind: string;
  name: string;
  parentId: null | string;
  version: number;
}

export interface Membership {
  organizationIds: string[];
  primaryId: null | string;
  version: number;
}

export const getOrganizations = () => listPages<Organization>('organizations');

export function createOrganization({ name, kind, parentId }: Pick<Organization, 'kind' | 'name' | 'parentId'>) {
  return adminApi('organizations', 'POST', { kind, name, parentId });
}

export function moveOrganization({ id, version }: Organization, parentId: null | string) {
  return adminApi(`organizations/${id}/parent`, 'PUT', { parentId, version });
}

export function disableOrganization({ id, version }: Organization) {
  return adminApi(`organizations/${id}/disable`, 'PUT', { version });
}

export function getMembership(userId: string) {
  return adminApi<Membership & { positionIds: string[] }>(`organizations/members/${userId}`);
}

export function setMembership(userId: string, { organizationIds, primaryId, version }: Membership) {
  return adminApi(`organizations/members/${userId}`, 'PUT', { organizationIds, primaryId, version });
}
