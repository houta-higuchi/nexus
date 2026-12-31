import { randomUUID } from 'node:crypto';
import type { ProbeCommand, ProbeEvent, ProbeSnapshot } from '@nexus/probe-contracts';

interface Controls {
  signal: AbortSignal;
  drainSteering(): string[];
}

const defaults = { concurrency: 4, queue: 16, timeoutMs: 25_000 };

type Pending = { runId: string; prompt: string };
type Execute = (prompt: string, progress: (started: boolean) => void, controls: Controls) => Promise<string>;
type Observer = (frame: ProbeEvent) => void;

export class ProbeRun {
  private readonly observers = new Set<Observer>();
  private sequence = 0;
  private readonly events: ProbeEvent[] = [];
  private readonly receipts = new Map<string, { commandId: string; command: ProbeCommand }>();
  private readonly steering: string[] = [];
  private readonly cancellation = new AbortController();

  constructor(readonly runId: string, private readonly queue: Pending[], private readonly limits = defaults) {
    this.emit('state', 'Running', '执行中');
  }

  snapshot(): ProbeSnapshot {
    const { data, sequence } = this.events.at(-1)!;
    return { runId: this.runId, sequence, ...data };
  }

  get oldestCursor() {
    return this.sequence - this.events.length;
  }

  subscribe(after: number, send: Observer) {
    for (const frame of this.events) {
      if (Number(frame.sequence) > after) send(frame);
    }
    if (this.snapshot().state === 'Running') this.observers.add(send);
    return () => this.observers.delete(send);
  }

  command(command: ProbeCommand) {
    const { requestId, action, text } = command;
    const prior = this.receipts.get(requestId);
    if (prior) return prior.command.action === action && prior.command.text === text ? prior.commandId : undefined;
    if (this.snapshot().state !== 'Running') return;
    const commandId = randomUUID();
    if (action === 'followUp') {
      if (this.queue.length >= this.limits.queue) return;
      this.queue.push({ runId: commandId, prompt: text });
    } else if (action === 'cancel') {
      this.emit('terminal', 'Cancelled', '已停止');
      this.cancellation.abort();
    } else {
      if (this.steering.length >= this.limits.queue) return;
      this.steering.push(text);
    }
    this.receipts.set(requestId, { commandId, command });
    return commandId;
  }

  async start(prompt: string, execute: Execute) {
    const timer = setTimeout(() => {
      this.emit('terminal', 'Failed', '执行超时');
      this.cancellation.abort();
    }, this.limits.timeoutMs);
    try {
      const { signal } = this.cancellation;
      const stopped = new Promise<void>(resolve => signal.addEventListener('abort', () => resolve(), { once: true }));
      const progress = (started: boolean) =>
        this.emit('progress', 'Running', started ? '开始调用工具' : '工具调用结束');
      const task = execute(prompt, progress, { signal, drainSteering: () => this.steering.splice(0) });
      // 外部端口可能延迟响应取消，不阻止已独立排队的追问。
      await Promise.race([stopped, task]);
      this.emit('terminal', 'Completed', '执行完成');
    } catch {
      this.emit('terminal', 'Failed', '执行失败');
    } finally {
      clearTimeout(timer);
      this.steering.length = 0;
    }
  }

  private emit(type: ProbeEvent['type'], state: ProbeSnapshot['state'], statusText: string) {
    if (this.events.at(-1)?.type === 'terminal') return;
    const frame = { type, sequence: String(++this.sequence), data: { state, statusText } };
    this.events.push(frame);
    if (this.events.length > 4) this.events.shift();
    for (const send of this.observers) send(frame);
    if (type === 'terminal') this.observers.clear();
  }
}

export class ProbeRuns {
  private readonly runs = new Map<string, ProbeRun>();
  private readonly submissions = new Map<string, { code: string; runId: string }>();

  private active = 0;

  constructor(private readonly execute: Execute, private readonly limits = defaults) {}

  async immediate(prompt: string) {
    if (this.active >= this.limits.concurrency) throw new Error('探针已满');
    this.active++;
    const signal = AbortSignal.timeout(this.limits.timeoutMs);
    try {
      return await Promise.race([
        this.execute(prompt, () => {}, { signal, drainSteering: () => [] }),
        new Promise<never>((_, reject) => signal.addEventListener('abort', () => reject(signal.reason), { once: true })),
      ]);
    } finally {
      this.active--;
    }
  }

  submit(requestId: string, code: string) {
    const prior = this.submissions.get(requestId);
    if (prior) return prior.code === code ? prior.runId : undefined;
    if (this.active >= this.limits.concurrency) return;
    const runId = randomUUID();
    this.submissions.set(requestId, { code, runId });
    this.active++;
    void this.processQueue([{ runId, prompt: code }]).finally(() => this.active--);
    return runId;
  }

  // 每个独立提交拥有一条队列，排队项在前一 Run 结束后才创建 Agent。
  private async processQueue(queue: Pending[]) {
    while (queue.length) {
      const { runId, prompt } = queue.shift()!;
      const run = new ProbeRun(runId, queue, this.limits);
      this.runs.set(runId, run);
      await run.start(prompt, this.execute);
    }
  }

  get(id: string) {
    return this.runs.get(id);
  }
}
