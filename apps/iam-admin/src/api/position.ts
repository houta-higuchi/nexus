import type { Membership } from '#/api/organization';

import { adminApi, listPages } from '#/api/admin';

export interface Position {
  enabled: boolean;
  id: string;
  name: string;
  organizationId: string;
  roleIds: string[];
  version: number;
}

export type PositionFormValues = Pick<Position, 'name' | 'organizationId' | 'roleIds'>;

const path = 'organizations/positions';

export const getPositions = () => listPages<Position>(path);

export function createPosition({ name, organizationId, roleIds }: PositionFormValues) {
  return adminApi(path, 'POST', { name: name.trim(), organizationId, roleIds });
}

export function setPositionRoles({ id, version }: Position, roleIds: string[]) {
  return adminApi(`${path}/${id}/roles`, 'PUT', { roleIds, version });
}

export function disablePosition({ id, version }: Position) {
  return adminApi(`${path}/${id}/disable`, 'PUT', { version });
}

export function transferMember(userId: string, membership: Membership, positionIds: string[]) {
  return adminApi(`organizations/members/${userId}/transfer`, 'PUT', { membership, positionIds });
}
