import { adminApi, listAll, listPages } from '#/api/admin';

interface GrantDetails {
  organizationId: string;
  reason: string;
  roleId: string;
}

export interface ScopedRole extends GrantDetails {
  id: string;
  startsAt: null | string;
  endsAt: null | string;
  source: 'Direct' | 'Temporary';
  grantedAt: string;
  grantedBy: string;
  revokedAt: null | string;
  revokedBy: null | string;
}

export interface RoleChoice {
  id: string;
  name: string;
}

export interface MyScopes {
  organizations: Record<string, string>;
  permissions: Record<string, (null | string)[]>;
}

export interface RoleGrant extends GrantDetails {
  temporary: boolean;
  startsAt?: string;
  endsAt?: string;
}

function path(userId: string) {
  return `organizations/members/${userId}/roles`;
}

export const getRoleChoices = (delegated = false) =>
  delegated ? listPages<RoleChoice>('roles/assignable') : listAll<RoleChoice>('roles');

export function getAssignmentHistory(userId: string, page = 1) {
  return adminApi<{ items: ScopedRole[]; total: number }>(
    `${path(userId)}/history?page=${page}&pageSize=5`,
  );
}

export function grantRole(userId: string, version: number, input: RoleGrant) {
  const { organizationId, roleId, reason } = input;
  const data = { organizationId, roleId, reason, version };
  if (!input.temporary) return adminApi(path(userId), 'POST', data);
  const start = Date.parse(input.startsAt ?? '');
  const end = Date.parse(input.endsAt ?? '');
  if (!(start < end)) throw new Error('结束时间必须晚于开始时间');
  return adminApi(path(userId), 'POST', {
    ...data, startsAt: new Date(start).toISOString(), endsAt: new Date(end).toISOString(),
  });
}

export function revokeRole(userId: string, assignmentId: string) {
  return adminApi(`${path(userId)}/${assignmentId}`, 'DELETE');
}

export function getMyScopes(organizationId?: string) {
  const query = organizationId ? `?organizationId=${encodeURIComponent(organizationId)}` : '';
  return adminApi<MyScopes>(`role-scopes${query}`);
}
