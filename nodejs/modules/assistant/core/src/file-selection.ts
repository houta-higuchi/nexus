export type Version = Readonly<{ fileId: string; versionId: string }>;

export function fileUuid(value: unknown): value is string {
  return typeof value === 'string' && /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(value)
    && value !== '00000000-0000-0000-0000-000000000000';
}

export function validSelection(items: readonly Version[]) {
  return Array.isArray(items) && items.length >= 1 && items.length <= 10 &&
    items.every(item => item && fileUuid(item.fileId) && fileUuid(item.versionId) && Object.keys(item).length === 2) &&
    new Set(items.map(item => item.fileId + '/' + item.versionId)).size === items.length;
}
