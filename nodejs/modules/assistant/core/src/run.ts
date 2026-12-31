import type { StopReason } from './query.js';
import { EvidenceBook, type VerifiedClaim } from './evidence.js';
import type { LaunchFile, Version } from './launch.js';
import { randomUUID } from 'node:crypto';
import type { ModelUsage, ModelSelection } from '@nexus/model-contracts';

export interface SkillRef { name: string; version: number }
export interface LoadedSkill {
  refs: SkillRef[];
  notice: string;
  clarification: string;
  instructions: string;
  tools: { name: string; version: string }[];
  verify(devices: string[], accessOnly?: boolean): void;
}

export interface ContextSnapshot {
  preferenceSource?: boolean;
  memoryRevisions?: number[];
  skills?: SkillRef[];
  inputBytes: number;
  retained: string[];
  excerpted: string[];
  omitted: number;
  filtered: number;
}

export type Scope = { mode: 'auto' } | {
  mode: 'knowledgeBases'; knowledgeBaseIds: string[]; latestFileId?: string;
} | {
  mode: 'selectedOnly';
  files: Version[];
};
export type Turn = { memoryRevisions?: number[]; runId: string; text: string; answer: string };
export interface ToolAttempt {
  turn: number;
  name: string;
  version: string;
  durationMs: number;
  outcome: string;
}
export type Question = {
  memory?: {
    conversationId: string;
    allowsExtraction(): boolean;
    allowsSource(runId: string): boolean;
    afterCompletion(job: () => Promise<void>): void;
  };
  reanalyze?: boolean;
  reused?: ReturnType<EvidenceBook['rebind']>;
  evidence: EvidenceBook;
  userId: string;
  runId: string;
  assistantId: string;
  prompt: string;
  skill?: LoadedSkill;
  verifyAssistant?(): void;
  model: ModelSelection;
  text: string;
  /** 重做计划时保留用户输入边界。检索和工具使用合并后的 text。 */
  inputs?: readonly string[];
  scope: Scope;
  knowledgeMembers?: Version[];
  verifyKnowledge?(): void;
  protectResult?(check: (active: boolean) => boolean): void;
  allowsDevice?(deviceId: string): boolean;
  launchFiles?: LaunchFile[];
  verifyLaunch?(): void;
  history: Turn[];
  filtered: number;
  recordStop(code: StopReason): void;
  recordTool(attempt: ToolAttempt): void;
  recordContext(snapshot: ContextSnapshot): void;
  temporary: boolean;
};
export type Execute = (question: Question, emit: (approved: string | VerifiedClaim) => void, signal: AbortSignal, drainSteering: () => string[]) => Promise<void>;

export interface TaskProgress {
  attempts?: {
    id: string; turn: number; attempt: number; purpose: string; model: string; deployment: string;
    revision: string; outcome: string; durationMs?: number; priceRevision?: string;
    costSource: string; costMicros?: number; usage?: ModelUsage;
  }[];
  state: 'WaitingForTask' | 'WaitingForUser' | 'Completed' | 'Cancelled' | 'Failed';
  reason?: 'budget' | 'revoked' | 'unavailable' | 'processing' | 'unsupported' | 'version' | 'noMatch';
  stage?: 'parse' | 'index';
  outputMessageId?: string;
  additions: string[];
  result?: string;
  publication?: ReturnType<EvidenceBook['verifyForStorage']>;
}

type State = 'Running' | TaskProgress['state'];
export type Segment = { text: string; evidenceIds: string[] } | VerifiedClaim;
export interface Frame {
  sequence: string;
  type: 'state' | 'answer' | 'resync' | 'terminal';
  data: { state: State; segment?: Segment; outputMessageId?: string };
}

export class Run {
  readonly evidence: EvidenceBook;
  readonly skills: SkillRef[] = [];
  requestedSkill?: string;
  verifyTools?: () => void;
  readonly resultChecks: ((active: boolean) => boolean)[] = [];
  stopReason?: StopReason;
  readonly tools: ToolAttempt[] = [];
  readonly contexts: ContextSnapshot[] = [];
  private readonly frames: Frame[] = [{ sequence: '1', type: 'state', data: { state: 'Running' } }];
  private readonly subscribers = new Set<(frame: Frame) => void>();
  private readonly segments: Segment[] = [];
  private readonly stop = new AbortController();
  readonly commands = new Map<string, { fingerprint: string; commandId: string }>();
  private replan = false;
  private readonly additions: string[] = [];
  sequence = 1;

  get oldestCursor() {
    return this.sequence - this.frames.length;
  }

  state: State = 'Running';
  outputMessageId?: string;

  constructor(
    readonly conversationId: string,
    readonly fingerprint: string,
    readonly text: string,
    readonly model: ModelSelection,
    readonly scope: Scope,
    readonly parentMessageId?: string,
    readonly knowledgeMembers?: Version[],
    readonly ref: { runId: string; inputMessageId: string } = { runId: randomUUID(), inputMessageId: randomUUID() },
  ) {
    this.evidence = new EvidenceBook(this.ref.runId, scope.mode === 'selectedOnly' ? scope.files : knowledgeMembers ?? []);
  }

  save() {
    const { ref, conversationId, fingerprint, text, model, scope, parentMessageId, knowledgeMembers,
      state, outputMessageId, segments, additions, evidence, commands, tools, contexts, stopReason } = this;
    return { protectedResults: !!this.resultChecks.length, ref, conversationId, fingerprint, text, model, scope, parentMessageId, knowledgeMembers,
      state, outputMessageId, segments, additions, evidence: evidence.save(segments.flatMap(segment => segment.evidenceIds)), commands: [...commands],
      tools, contexts, stopReason, sequence: this.sequence + 1 };
  }

  static load(saved: ReturnType<Run['save']>) {
    const run = new Run(saved.conversationId, saved.fingerprint, saved.text, saved.model,
      saved.scope, saved.parentMessageId, saved.knowledgeMembers, saved.ref);
    // 仅合成目录支持进程内复核。重启后没有原资源检查器时禁止回放。
    if (saved.protectedResults) run.resultChecks.push(() => false);
    run.evidence.restore(saved.evidence);
    run.segments.push(...saved.segments);
    run.additions.push(...saved.additions);
    run.tools.push(...saved.tools);
    run.contexts.push(...saved.contexts);
    run.stopReason = saved.stopReason;
    for (const [key, value] of saved.commands) run.commands.set(key, value);
    run.sequence = saved.sequence;
    run.frames.length = 0;
    run.state = saved.state;
    run.outputMessageId = saved.outputMessageId;
    return run;
  }

  locate(id: string) {
    if (this.segments.some(segment => segment.evidenceIds.includes(id))) return this.evidence.locate(id);
  }

  citedSources() {
    const ids = new Set(this.segments.flatMap(segment => segment.evidenceIds));
    return [...ids].map(evidenceId => {
      const { source } = this.evidence.locate(evidenceId)!;
      return source.deviceId !== undefined ? { evidenceId, kind: 'measurements' as const } : { evidenceId, ...source };
    });
  }

  accepted?: Promise<Run['ref']>;
  durable = false;
  attempts?: TaskProgress['attempts'];
  private reason?: TaskProgress['reason'];
  private stage?: 'parse' | 'index';

  private saving = false;

  get active() {
    return this.saving || this.state === 'Running' || this.state === 'WaitingForUser' || this.state === 'WaitingForTask';
  }

  restore(data: TaskProgress, revision: number) {
    if (this.durable && this.sequence > revision + 1) return;
    this.durable = true;
    this.sequence = revision + 1;
    this.state = data.state;
    this.reason = data.reason;
    this.attempts = data.attempts;
    this.stage = data.stage;
    this.outputMessageId = data.outputMessageId;
    this.additions.splice(0, this.additions.length, ...data.additions);
    this.segments.length = 0;
    if (data.publication) {
      this.evidence.restore(data.publication.sources);
      this.segments.push(...data.publication.claims);
    } else if (data.result) this.segments.push({ text: data.result, evidenceIds: [] });
  }

  get effectiveText() {
    return revisedQuestion(this.text, this.additions);
  }

  cancel() {
    this.stop.abort();
  }

  steer(text: string) {
    this.replan = true;
    this.additions.push(text);
    this.segments.length = 0;
    this.frames.length = 0;
    this.publish('resync');
  }

  snapshot() {
    return structuredClone({
      ...this.durable && { stage: this.stage, reason: this.reason, retryable: this.reason === 'unavailable' },
      ...this.skills.length && { skills: this.skills },
      ...this.ref, state: this.state, sequence: String(this.sequence),
      segments: this.segments, additions: this.additions, outputMessageId: this.outputMessageId,
    });
  }

  subscribe(after: number, send: (frame: Frame) => void) {
    for (const frame of this.frames.slice(after - this.oldestCursor)) send(frame);
    if (this.state === 'Running') this.subscribers.add(send);
    return () => this.subscribers.delete(send);
  }

  private publish(type: Frame['type'], segment?: Segment) {
    const frame = {
      sequence: String(++this.sequence), type,
      data: { state: this.state, segment, outputMessageId: this.outputMessageId },
    };
    this.frames.push(frame);
    if (this.frames.length > 64) this.frames.shift();
    for (const listener of this.subscribers) listener(frame);
  }

  async start(question: Question, execute: Execute, save?: () => Promise<void>) {
    const signal = AbortSignal.any([this.stop.signal, AbortSignal.timeout(30_000)]);
    // 不依赖外部调用及时返回。发布终态后，迟到结果仍受信号保护。
    let interrupt!: () => void;
    const stopped = new Promise<never>((_, reject) => { interrupt = () => reject(signal.reason); });
    signal.addEventListener('abort', interrupt, { once: true });
    try {
      const emit = (approved: string | VerifiedClaim) => {
        signal.throwIfAborted();
        question.verifyAssistant?.();
        if (question.skill) question.skill.verify(this.evidence.devices());
        else this.verifyTools?.();
        question.verifyLaunch?.();
        question.verifyKnowledge?.();
        if (this.replan) return;
        const segment = typeof approved === 'string' ? { text: approved, evidenceIds: [] } : approved;
        if (!segment.text || this.segments.length >= 512 || segment.text.length > 1024) throw new Error('回答超过限制');
        this.segments.push(segment);
        this.publish('answer', segment);
      };
      // 每轮结束后应用补充，丢弃整次旧计划的上下文、工具结果与待发布陈述。
      for (;;) {
        const stale = new AbortController();
        const current = AbortSignal.any([signal, stale.signal]);
        const executing = execute(question, emit, current, () => {
          if (this.replan) stale.abort();
          return [];
        });
        try { await Promise.race([executing, stopped]); }
        catch (error) { if (!this.replan || signal.aborted) throw error; }
        if (!this.replan) break;
        signal.throwIfAborted();
        this.replan = false;
        this.evidence.restore([]);
        this.resultChecks.length = 0;
        this.stopReason = undefined;
        const inputs = revisedInputs(this.text, this.additions);
        question = { ...question, reused: undefined, inputs, text: inputs.join('\n') };
      }
      signal.throwIfAborted();
      if (!this.segments.length) throw new Error('回答为空');
      this.outputMessageId = randomUUID();
      this.state = 'Completed';
    } catch {
      this.state = this.stop.signal.aborted ? 'Cancelled' : 'Failed';
    } finally {
      signal.removeEventListener('abort', interrupt);
    }
    if (save) {
      this.saving = true;
      try {
        await save();
      } catch {
        this.state = 'Failed';
        this.outputMessageId = undefined;
        this.segments.length = 0;
      } finally {
        this.saving = false;
      }
    }
    this.publish('terminal');
    this.subscribers.clear();
  }
}

function revisedInputs(text: string, additions: string[]) {
  const inputs = [text, ...additions];
  const correction = inputs.findLastIndex((part, index) =>
    index > 0 && part.match(/\bE\d{3}\b/gi)?.length === 1);
  return inputs.map((part, index) => index < correction
    ? part.replace(/^(?:请)?(?:更正为|改为|改成)\s*(?=E\d{3}\b)/gim, '').replace(/\bE\d{3}\b/gi, '')
    : part).filter(part => part.trim());
}

export function revisedQuestion(text: string, additions: string[]) {
  return revisedInputs(text, additions).join('\n');
}
