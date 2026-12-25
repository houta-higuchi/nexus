import { adminApi, listAll } from '#/api/admin';

export interface ScopedRole {
  id: string;
  organizationId: string;
  reason: string;
  roleId: string;
}

export interface RoleChoice {
  id: string;
  name: string;
}

export interface MyScopes {
  organizations: Record<string, string>;
  permissions: Record<string, (null | string)[]>;
}

export type RoleGrant = Omit<ScopedRole, 'id'>;

function path(userId: string) {
  return `organizations/members/${userId}/roles`;
}

export const getRoleChoices = () => listAll<RoleChoice>('roles');
export const getAssignments = (userId: string) => listAll<ScopedRole>(path(userId));

export function grantRole(userId: string, version: number, { organizationId, roleId, reason }: RoleGrant) {
  return adminApi(path(userId), 'POST', { organizationId, roleId, reason, version });
}

export function revokeRole(userId: string, assignmentId: string) {
  return adminApi(`${path(userId)}/${assignmentId}`, 'DELETE');
}

export function getMyScopes(organizationId?: string) {
  const query = organizationId ? `?organizationId=${encodeURIComponent(organizationId)}` : '';
  return adminApi<MyScopes>(`role-scopes${query}`);
}
