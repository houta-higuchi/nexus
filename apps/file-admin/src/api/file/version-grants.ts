import { z } from '@vben/common-ui';
import { fileRequest } from './index';

export const uuid = z.string().uuid('请填写有效的 UUID').refine(
  value => value !== '00000000-0000-0000-0000-000000000000', 'UUID 不能全为零',
);
export const versionKey = z.object({ fileId: uuid, versionId: uuid });
const grantFields = {
  roleId: uuid,
  organizationId: uuid.nullable(),
  scope: z.enum(['organization', 'global']),
  purpose: z.enum(['preview', 'download', 'qa', 'index']),
  grantId: uuid,
  canRevoke: z.boolean(),
};
const grant = z.object(grantFields).strict().refine(row => row.scope === 'global'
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

const source = z.object({
  ...grantFields,
  versionScope: z.enum(['fixed', 'wholeFile']),
  principal: z.enum(['user', 'index', 'online', 'worker']),
}).strict().refine(row =>
  (row.scope === 'global') === (row.organizationId === null)
  && (row.principal === 'user' || row.scope === 'global')
  && (row.principal === 'index') === (row.purpose === 'index')
  && (row.principal !== 'worker' || row.purpose === 'qa'));
const sources = z.object({
  items: z.array(source),
  allowedActions: z.array(z.enum(['GrantAll', 'GrantServiceFixed', 'GrantServiceAll', 'Remaining'])),
}).strict();
const remaining = z.object({ allowed: z.boolean(), sources: z.array(source) }).strict()
  .refine(result => result.allowed === (result.sources.length > 0)
    && result.sources.every(item => !item.canRevoke && item.principal === 'user'));

export type GrantSource = z.infer<typeof source>;
export type GrantSources = z.infer<typeof sources>;
export type InspectGrant = { userId: string; purpose: 'qa' | 'preview' | 'download' };
export type RemainingAccess = z.infer<typeof remaining>;

export async function listSources({ fileId, versionId }: VersionKey) {
  return sources.parse(await fileRequest(`files/${fileId}/versions/${versionId}/grant-sources`));
}

export async function inspectAccess({ fileId, versionId }: VersionKey, { userId, purpose }: InspectGrant) {
  const response = await fileRequest(`files/${fileId}/versions/${versionId}/remaining-access`, 'POST', { userId, purpose });
  const result = remaining.parse(response);
  if (result.sources.some(item => item.purpose !== purpose)) throw new Error('资格用途不一致');
  return result;
}

export function grantWholeFile({ fileId }: VersionKey, target: GrantTarget) {
  const { roleId, scope, organizationId, purpose } = target;
  return fileRequest<void>(`files/${fileId}/grants`, 'POST', {
    roleId, scope, organizationId: scope === 'global' ? null : organizationId, purpose, versionScope: 'wholeFile',
  });
}

export function revokeWholeFile({ fileId }: VersionKey, grantId: string) {
  return fileRequest<void>(`files/${fileId}/grants/${grantId}`, 'DELETE');
}
