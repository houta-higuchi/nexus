export type Version = Readonly<{ fileId: string; versionId: string }>;

export function id(value: unknown): value is string {
  return typeof value === 'string' && /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(value) &&
    value !== '00000000-0000-0000-0000-000000000000';
}

export function proof(value: unknown): value is string {
  return typeof value === 'string' && /^[!-~]{1,16384}$/.test(value);
}
