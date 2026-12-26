import { z } from '@vben/common-ui';
import { fileRequest } from './index';

export const uuid = z.string().uuid('请填写有效的 UUID').refine(
  value => value !== '00000000-0000-0000-0000-000000000000', 'UUID 不能全为零',
);
export const versionKey = z.object({ fileId: uuid, versionId: uuid });
const grant = z.object({
  roleId: uuid,
  organizationId: uuid.nullable(),
  scope: z.enum(['organization', 'global']),
  purpose: z.enum(['preview', 'download', 'qa', 'index']),
  grantId: uuid,
  canRevoke: z.boolean(),
}).strict().refine(row => row.scope === 'global'
  ? row.organizationId === null
  : row.organizationId !== null && row.purpose !== 'index');
const list = z.object({ items: z.array(grant), canCreate: z.boolean() }).strict();

export type VersionKey = z.infer<typeof versionKey>;
export type Grant = z.infer<typeof grant>;
export type GrantList = z.infer<typeof list>;

function grantsPath({ fileId, versionId }: VersionKey) {
  return `files/${fileId}/versions/${versionId}/grants`;
}

export async function listGrants(key: VersionKey) {
  return list.parse(await fileRequest(grantsPath(key)));
}

export type GrantTarget = Omit<Grant, 'grantId' | 'canRevoke'>;

export function createGrant(key: VersionKey, target: GrantTarget) {
  const { roleId, scope, organizationId, purpose } = target;
  return fileRequest<void>(grantsPath(key), 'POST', {
    roleId, scope, organizationId: scope === 'global' ? null : organizationId, purpose,
  });
}

export function revokeGrant(key: VersionKey, grantId: string) {
  return fileRequest<void>(`${grantsPath(key)}/${grantId}`, 'DELETE');
}
