import type { User } from './user';

import { adminApi, listAll, listPages } from './admin';
import { getOrganizations } from './organization';
import { getUserList } from './user';

export interface Delegation {
  userIds: string[];
  organizationIds: string[];
  roleIds: string[];
  assignableRoleIds: string[];
  applications: string[];
  policyIds: string[];
  startsAt: null | string;
  endsAt: null | string;
  version: number;
}

export type DelegationFields = Omit<Delegation, 'version'>;

async function staff() {
  const result: User[] = [];
  for (let page = 1; ; page++) {
    const data = await getUserList({ page, pageSize: 100, userName: '' });
    result.push(...data.items);
    if (!data.items.length || result.length >= data.total) return result;
  }
}

export async function loadDelegation(id: string) {
  const [value, users, roles, organizations, applications, policies] = await Promise.all([
    adminApi<Delegation>(`delegations/${id}`),
    staff(),
    listAll<{ id: string; name: string; permissions: string[] }>('roles'),
    getOrganizations(),
    listAll<{ code: string; name: string }>('applications'),
    listPages<{ application: string; id: string; name: string }>('delegations/policies'),
  ]);
  const candidates = roles.filter(role => role.name !== '系统管理员');
  const options = {
    users: users.filter(user => user.id !== id && user.roles && !user.roles.includes('系统管理员')),
    roles: candidates,
    assignable: candidates.filter(role =>
      !role.permissions.some(p => p.startsWith('IAM.') && p !== 'IAM.Access')),
    organizations: organizations.filter(org => org.enabled),
    applications,
    policies,
  };
  return { options, value };
}

export type DelegationOptions = Awaited<ReturnType<typeof loadDelegation>>['options'];

export function saveDelegation(id: string, version: number, fields: DelegationFields) {
  const { userIds, organizationIds, roleIds, assignableRoleIds, applications, policyIds, startsAt, endsAt } = fields;
  if (!!startsAt !== !!endsAt) throw new Error('请同时填写开始时间和结束时间，或同时留空。');
  if (startsAt && endsAt && !(Date.parse(startsAt) < Date.parse(endsAt))) throw new Error('结束时间必须晚于开始时间。');
  return adminApi(`delegations/${id}`, 'PUT', {
    version, userIds, organizationIds, roleIds, assignableRoleIds, applications, policyIds,
    startsAt: startsAt ? new Date(startsAt).toISOString() : null,
    endsAt: endsAt ? new Date(endsAt).toISOString() : null,
  });
}
