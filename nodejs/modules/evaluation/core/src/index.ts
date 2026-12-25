import { randomUUID } from 'node:crypto';

// 由宿主从已鉴权的回答和计量账本投影，不接收客户端指定的执行关系。
export interface AnswerTrace {
  conversationId: string;
  assistantId: string;
  runId: string;
  inputMessageId: string;
  outputMessageId: string;
  evidence: ({ evidenceId: string; fileId: string; versionId: string } |
    { evidenceId: string; kind: 'measurements' })[];
  contexts: { inputBytes: number; retained: string[]; excerpted: string[]; filtered: number; omitted: number }[];
  tools: { turn: number; name: string; version: string; durationMs: number; outcome: string }[];
  models: {
    id: string; turn: number; attempt: number; purpose: string; deployment: string; model: string;
    revision: string; outcome: string; durationMs?: number; costSource: string; costMicros?: number;
    priceRevision?: string; usage?: { inputTokens: number; outputTokens: number };
  }[];
  stopReason?: string;
}

interface Submission {
  requestId: string;
  category: 'citation' | 'factual' | 'incomplete' | 'other';
  correction?: string;
}

function valid(body: unknown): body is Submission {
  if (!body || typeof body !== 'object' || Array.isArray(body) ||
      Object.keys(body).some(key => !['requestId', 'category', 'correction'].includes(key))) return false;
  const { requestId, category, correction } = body as Partial<Submission>;
  return typeof requestId === 'string' && /^[A-Za-z0-9_.-]{1,128}$/.test(requestId) &&
    (category === 'citation' || category === 'factual' || category === 'incomplete' || category === 'other') &&
    (correction === undefined || typeof correction === 'string' && !!correction.trim() && correction.length <= 1000);
}

type Feedback = AnswerTrace & Omit<Submission, 'requestId'> & { feedbackId: string };
type Reader = { sub: string; permissions: readonly string[] };

export function createFeedbackStore() {
  const records = new Map<string, Feedback>();
  const requests = new Map<string, Feedback>();
  return {
    submit(trace: AnswerTrace, body: unknown) {
      if (!valid(body)) return 'invalid' as const;
      const { category, correction, requestId } = body;
      const key = JSON.stringify([trace.runId, trace.outputMessageId, requestId]);
      const previous = requests.get(key);
      if (previous) {
        if (previous.category !== category || previous.correction !== correction) return 'conflict' as const;
        return { feedbackId: previous.feedbackId };
      }
      if (records.size >= 5000) return 'full' as const;
      const feedbackId = randomUUID();
      const record = { ...structuredClone(trace), feedbackId, category, correction };
      requests.set(key, record);
      records.set(feedbackId, record);
      return { feedbackId };
    },
    diagnose(reader: Reader, feedbackId: string) {
      if (!reader.sub || !reader.permissions.includes('AiAdmin.Access') ||
          !reader.permissions.includes('AiAdmin.Feedback.Read')) return 'forbidden' as const;
      const record = records.get(feedbackId);
      return record && structuredClone(record);
    },
  };
}
