import { adminApi, listPages } from './admin';

export const kinds = {
  service: '内部服务',
  external: '外部应用',
  factoryGateway: '工厂网关',
  device: '独立设备',
} as const;
export type Kind = keyof typeof kinds;
export interface MachineInput {
  application: string;
  clientId: string;
  name: string;
  organizationId?: null | string;
  roleIds: string[];
  enabled: boolean;
}
export interface Machine extends MachineInput {
  id: string;
  kind: Kind;
  version: number;
}

interface RoleChoice { id: string; name: string; machineSubjects: Kind[] }

export function getMachines(page: number, pageSize: number) {
  return adminApi<{ items: Machine[]; total: number }>(`machines?page=${page}&pageSize=${pageSize}`);
}

export async function getMachineRoles(kind: Kind) {
  const roles = await listPages<RoleChoice>('machines/roles');
  return [...new Map(roles.filter(role => role.machineSubjects.includes(kind)).map(role => [role.id, role.name]))]
    .map(([value, label]) => ({ value, label }));
}

export function createMachine(kind: Kind, values: MachineInput) {
  const { name, clientId, application, roleIds, enabled } = values;
  const organizationId = kind === 'factoryGateway' || kind === 'device' ? values.organizationId : undefined;
  return adminApi<{ secret: string }>('machines', 'POST', {
    name, clientId, kind, application, roleIds, enabled, organizationId,
  });
}

export function updateMachine(machine: Machine, values: MachineInput) {
  return adminApi(`machines/${machine.id}`, 'PUT', {
    version: machine.version, enabled: values.enabled, roleIds: values.roleIds,
  });
}
