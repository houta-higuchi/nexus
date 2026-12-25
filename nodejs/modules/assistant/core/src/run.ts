import { randomUUID } from 'node:crypto';
import type { ModelSelection } from '@nexus/model-contracts';

export interface ContextSnapshot {
  inputBytes: number;
  retained: string[];
  excerpted: string[];
  omitted: number;
  filtered: number;
}

export type Scope = { mode: 'auto' } | {
  mode: 'selectedOnly';
  files: { fileId: 'A' | 'B'; versionId: 'v1' }[];
};
export type Turn = { runId: string; text: string; answer: string };
export type Question = {
  userId: string;
  runId: string;
  assistantId: string;
  model: ModelSelection;
  text: string;
  scope: Scope;
  history: Turn[];
  filtered: number;
  recordContext(snapshot: ContextSnapshot): void;
  temporary: boolean;
};
export type Execute = (question: Question, emit: (approved: string) => void, signal: AbortSignal) => Promise<void>;

type State = 'Running' | 'Completed' | 'Failed';
export interface Segment { text: string; evidenceIds: string[] }
export interface Frame {
  sequence: string;
  type: 'state' | 'answer' | 'terminal';
  data: { state: State; segment?: Segment; outputMessageId?: string };
}

export class Run {
  readonly ref = { runId: randomUUID(), inputMessageId: randomUUID() };
  readonly contexts: ContextSnapshot[] = [];
  readonly frames: Frame[] = [{ sequence: '1', type: 'state', data: { state: 'Running' } }];
  private readonly subscribers = new Set<(frame: Frame) => void>();
  private readonly segments: Segment[] = [];
  state: State = 'Running';
  outputMessageId?: string;

  constructor(
    readonly conversationId: string,
    readonly fingerprint: string,
    readonly text: string,
    readonly model: ModelSelection,
    readonly scope: Scope,
    readonly parentMessageId?: string,
  ) {}

  snapshot() {
    return structuredClone({
      ...this.ref, state: this.state, sequence: String(this.frames.length),
      segments: this.segments, outputMessageId: this.outputMessageId,
    });
  }

  subscribe(after: number, send: (frame: Frame) => void) {
    for (const frame of this.frames.slice(after)) send(frame);
    if (this.state === 'Running') this.subscribers.add(send);
    return () => this.subscribers.delete(send);
  }

  private publish(type: Frame['type'], segment?: Segment) {
    const frame = {
      sequence: String(this.frames.length + 1), type,
      data: { state: this.state, segment, outputMessageId: this.outputMessageId },
    };
    this.frames.push(frame);
    for (const listener of this.subscribers) listener(frame);
  }

  async start(question: Question, execute: Execute) {
    const signal = AbortSignal.timeout(30_000);
    try {
      await execute(question, text => {
        signal.throwIfAborted();
        if (!text || this.segments.length >= 512 || text.length > 1024) throw new Error('回答超过限制');
        const segment = { text, evidenceIds: [] };
        this.segments.push(segment);
        this.publish('answer', segment);
      }, signal);
      signal.throwIfAborted();
      if (!this.segments.length) throw new Error('回答为空');
      this.outputMessageId = randomUUID();
      this.state = 'Completed';
    } catch {
      this.state = 'Failed';
    }
    this.publish('terminal');
    this.subscribers.clear();
  }
}
