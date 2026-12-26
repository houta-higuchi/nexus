import { adminApi } from './admin';

export type AuditFilter = 'chainRequestId' | 'decisionId' | 'requestId';

export interface AuditRow {
  id: string;
  time: string;
  actor: string;
  action: string;
  requestId: string;
  after?: string;
}

export function getAudit(page: number, filter: AuditFilter, value: string) {
  const params = new URLSearchParams({ page: String(page), [filter]: value });
  return adminApi<AuditRow[]>(`audit?${params}`);
}
