import { compareVersions, validComparison } from './comparison.js';
import { checkRegression, reviewManual, type RegressionObservation, type ManualFact, type RegressionSample } from './regression.js';
export { checkRegression, type RegressionObservation, type RegressionSample } from './regression.js';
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

export function createFeedbackStore(now = Date.now) {
  const cases = new Map<string, { fact: ManualFact; revision: number; samples: RegressionSample[] }>();
  const records = new Map<string, Feedback>();
  const requests = new Map<string, Feedback>();
  return {
    submit(trace: AnswerTrace, body: unknown, manual?: ManualFact) {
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
      if (manual && trace.evidence.some(e => 'fileId' in e && e.evidenceId === manual.evidenceId &&
          e.fileId === manual.fileId && e.versionId === manual.versionId)) {
        cases.set(feedbackId, { fact: structuredClone(manual), revision: 0, samples: [] });
      }
      return { feedbackId };
    },
    review(reader: Reader, feedbackId: string, body: unknown) {
      const record = this.diagnose(reader, feedbackId);
      if (record === 'forbidden' || !reader.permissions.includes('AiAdmin.Feedback.Review')) return 'forbidden' as const;
      if (!record) return;
      const item = cases.get(feedbackId);
      if (!item) return 'invalid' as const;
      const time = now();
      const sample = reviewManual(feedbackId, record.runId, item.fact, item.revision + 1, body, time);
      if (!sample) return 'invalid' as const;
      item.samples = item.samples.filter(s => s.expiresAt > time);
      const prior = item.samples.find(s => s.origin === sample.origin && s.maxAttempts === sample.maxAttempts &&
        s.expiresAt === sample.expiresAt);
      if (prior) return structuredClone(prior);
      if (item.samples.length >= 32) return 'full' as const;
      item.samples.push(sample);
      item.revision++;
      return structuredClone(sample);
    },
    async compare(reader: Reader, body: unknown,
                  replay: (sample: RegressionSample, model: RegressionObservation['model']) => Promise<RegressionObservation>) {
      if (!reader.sub || !reader.permissions.includes('AiAdmin.Access') ||
          !reader.permissions.includes('AiAdmin.Feedback.Read') ||
          !reader.permissions.includes('AiAdmin.Feedback.Review')) return 'forbidden' as const;
      if (!validComparison(body)) return 'invalid' as const;
      const samples: RegressionSample[] = [];
      const time = now();
      for (const { feedbackId, revision } of body.samples) {
        const item = cases.get(feedbackId);
        if (!item) return;
        item.samples = item.samples.filter(s => s.expiresAt > time);
        const sample = item.samples.find(s => s.revision === revision);
        if (!sample) return;
        samples.push(structuredClone(sample));
      }
      return compareVersions(samples, body.repetitions, replay, now);
    },
    async check(reader: Reader, feedbackId: string, body: unknown,
                replay: (sample: RegressionSample, model: RegressionObservation['model']) => Promise<RegressionObservation>) {
      const record = this.diagnose(reader, feedbackId);
      if (record === 'forbidden' || !reader.permissions.includes('AiAdmin.Feedback.Review')) return 'forbidden' as const;
      if (!body || typeof body !== 'object' || Object.keys(body).some(k => !['revision', 'model'].includes(k))) {
        return 'invalid' as const;
      }
      const { revision, model } = body as Record<string, unknown>;
      if (model !== 'fast' && model !== 'deep' || typeof revision !== 'number' ||
          !Number.isSafeInteger(revision) || revision < 1) return 'invalid' as const;
      const item = cases.get(feedbackId);
      if (!item) return;
      const time = now();
      item.samples = item.samples.filter(s => s.expiresAt > time);
      const sample = item.samples.find(s => s.revision === revision);
      if (!sample) return;
      const actual = await replay(structuredClone(sample), model);
      if (sample.expiresAt <= now()) return;
      return checkRegression(structuredClone(sample), actual);
    },
    diagnose(reader: Reader, feedbackId: string) {
      if (!reader.sub || !reader.permissions.includes('AiAdmin.Access') ||
          !reader.permissions.includes('AiAdmin.Feedback.Read')) return 'forbidden' as const;
      const record = records.get(feedbackId);
      return record && structuredClone(record);
    },
  };
}

export async function citedManual(
  target: Pick<AnswerTrace, 'evidence'>,
  sample: { fileId: string; versionId: string; lines: readonly string[] },
  read: (id: string) => Promise<{ locator: { kind: string; line?: number }; excerpt: string }>,
): Promise<ManualFact | undefined> {
  const cited = target.evidence.find(e => 'fileId' in e && e.fileId === sample.fileId && e.versionId === sample.versionId);
  if (!cited || !('fileId' in cited)) return;
  const { locator, excerpt } = await read(cited.evidenceId);
  const match = /^(E\d{3}) 上限为 (\d{1,4})℃。$/.exec(excerpt);
  if (locator.kind === 'lines' && locator.line && match && sample.lines[locator.line - 1] === excerpt) {
    return { ...cited, line: locator.line, code: match[1]!, celsius: Number(match[2]) };
  }
}
