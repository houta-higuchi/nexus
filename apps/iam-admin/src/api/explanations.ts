import { adminApi } from './admin';

export interface ExplanationInput {
  api: string;
  application: string;
  operation: string;
  organization?: string;
  record: string;
  resource: string;
  subject: string;
}

export interface Explanation {
  fields: Record<string, 'hidden' | 'masked' | 'plain'>;
  outcome: 'allow' | 'deny' | 'indeterminate';
  reasons: {
    assignment?: string;
    code: string;
    feature?: string;
    organization?: string;
    rule?: string;
    source?: string;
    stage: string;
  }[];
  revision: string;
  writableFields: string[];
  queryFields?: Record<string, ('filter' | 'sort' | 'aggregate')[]>;
}

export function explainPermission(input: ExplanationInput) {
  const { api, application, operation, organization, record, resource, subject } = input;
  return adminApi<Explanation>('explanations', 'POST', {
    api, application, operation, organization: organization || undefined, record, resource, subject,
  });
}
