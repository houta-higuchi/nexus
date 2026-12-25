import { DatabaseSync } from 'node:sqlite';
import { contentText, fauxAssistantMessage, fauxToolCall, type ToolResultMessage } from '@earendil-works/pi-ai';
import { createProbeAgent, type AgentPorts, type Call, type RuntimeTool } from './agent.js';

interface ReadTool extends Omit<RuntimeTool, 'execute'> {
  // undefined 表示对应的读取任务尚未就绪。
  execute(...args: Parameters<RuntimeTool['execute']>): Promise<string | undefined>;
}

export interface ReadProbePorts extends Omit<AgentPorts, 'context'> {
  context(): { instructions: string; tools: ReadTool[] };
  now?(): number;
  lookup(run: string, call: Call): Promise<string | undefined>;
}

interface Batch {
  prompt: string;
  calls: Call[];
  results: { id: string; text: string; failed?: boolean }[];
}

type Snapshot =
  | { state: 'Busy' }
  | { state: 'WaitingForTask'; pending: string[] }
  | { state: 'Completed'; answer: string };

function pending(batch: Batch) {
  return batch.calls.filter(call => !batch.results.some(result => result.id === call.id));
}

// Phase 0 仅接收一轮合成读取和一轮文本答复。
export function openReadProbe(path: string, ports: ReadProbePorts) {
  const db = new DatabaseSync(path);
  const now = ports.now ?? Date.now;
  const leaseMs = 30_000;
  db.exec(`CREATE TABLE IF NOT EXISTS runs (
    id TEXT PRIMARY KEY, batch TEXT NOT NULL, waiting INTEGER NOT NULL DEFAULT 0, answer TEXT,
    revision INTEGER NOT NULL DEFAULT 0, expires INTEGER NOT NULL
  )`);

  function save(run: string, batch: Batch, revision: number, phase: 'reading' | 'checking' | 'waiting' | 'done', answer?: string) {
    const time = now();
    const waiting = phase === 'waiting' || phase === 'checking';
    const expires = phase === 'done' || phase === 'waiting' ? 0 : time + leaseMs;
    const write = db.prepare(`UPDATE runs SET batch = ?, waiting = ?, answer = ?, expires = ?
      WHERE id = ? AND revision = ? AND expires > ? AND answer IS NULL`);
    if (!write.run(JSON.stringify(batch), Number(waiting), answer ?? null, expires, run, revision, time).changes) {
      throw new Error('租约已失效');
    }
  }

  async function start(run: string, prompt: string): Promise<Snapshot> {
    const batch: Batch = { prompt, calls: [], results: [] };
    const agent = createProbeAgent({
      ...ports,
      context() {
        const { instructions, tools } = ports.context();
        return {
          instructions,
          tools: tools.map(tool => ({
            ...tool,
            async execute(input, id, signal) {
              const text = await tool.execute(input, id, signal);
              if (text !== undefined) {
                batch.results.push({ id, text });
                save(run, batch, 0, 'reading');
              }
              return text ?? '';
            },
          })),
        };
      },
    });
    agent.toolExecution = 'sequential';
    agent.subscribe(event => {
      if (event.type === 'tool_execution_end' && event.isError) {
        batch.results.push({ id: event.toolCallId, text: '工具调用失败', failed: true });
        save(run, batch, 0, 'reading');
      }
      if (event.type !== 'message_end' || event.message.role !== 'assistant' || event.message.stopReason !== 'toolUse') return;
      batch.calls = event.message.content.filter(part => part.type === 'toolCall')
        .map(call => ({ id: call.id, name: call.name, args: call.arguments }));
      if (!batch.calls.length || new Set(batch.calls.map(call => call.id)).size !== batch.calls.length) {
        throw new Error('合成调用标识无效');
      }
      db.prepare('INSERT INTO runs (id, batch, expires) VALUES (?, ?, ?)').run(run, JSON.stringify(batch), now() + leaseMs);
    });
    // 等待占位只存在于即将释放的实例，绝不送往下一轮模型。
    agent.finishTurn = () => ({ action: 'end' });
    await agent.prompt(prompt);
    if (agent.state.errorMessage || !batch.calls.length) throw new Error('合成读取未完成');
    return resume(run, batch, 0);
  }

  async function notify(run: string, id: string) {
    const waiting = db.prepare('SELECT batch FROM runs WHERE id = ? AND waiting = 1').get(run);
    if (!waiting || !pending(JSON.parse(String(waiting.batch))).some(call => call.id === id)) return;
    return reconcile(run);
  }

  async function reconcile(run: string): Promise<Snapshot> {
    const time = now();
    // 在同一条语句中取得新修订和对应的检查点，禁止使用争抢前读到的快照。
    const claim = db.prepare(`UPDATE runs SET revision = revision + 1, expires = ?
      WHERE id = ? AND expires <= ? AND answer IS NULL RETURNING batch, revision`);
    const row = claim.get(time + leaseMs, run, time);
    if (row) return resume(run, JSON.parse(String(row.batch)), Number(row.revision));
    const existing = db.prepare('SELECT answer FROM runs WHERE id = ?').get(run);
    if (!existing) throw new Error('未找到检查点');
    return typeof existing.answer === 'string' ? { state: 'Completed', answer: existing.answer } : { state: 'Busy' };
  }

  async function resume(run: string, batch: Batch, revision: number): Promise<Snapshot> {
    // 登记前宕机时也要补建等待关系，登记后立即对账。
    save(run, batch, revision, 'checking');
    for (const call of pending(batch)) {
      const text = await ports.lookup(run, call);
      if (text !== undefined) {
        batch.results.push({ id: call.id, text });
        save(run, batch, revision, 'checking');
      }
    }
    const missing = pending(batch);
    if (missing.length) {
      save(run, batch, revision, 'waiting');
      return { state: 'WaitingForTask', pending: missing.map(call => call.id) };
    }

    const answer = await continueRead(batch, ports.context().instructions, ports.model);
    save(run, batch, revision, 'done', answer);
    return { state: 'Completed', answer };
  }

  return { start, notify, reconcile, close() { if (db.isOpen) db.close(); } };
}

// 将已提交的完整批次还原为 Pi 历史。等待占位和私有模型状态不会进入下一轮。
export async function continueRead(
  batch: Batch & { additions?: string[] }, instructions: string, model: AgentPorts['model'], signal?: AbortSignal,
) {
  if (!batch.calls.length || pending(batch).length) throw new Error('读取尚未完成');
  const agent = createProbeAgent({
    model,
    context: () => ({ instructions, tools: [] }),
  });
  agent.state.messages = [
    { role: 'user', content: [{ type: 'text', text: batch.prompt }], timestamp: Date.now() },
    fauxAssistantMessage(batch.calls.map(call => fauxToolCall(call.name, call.args, { id: call.id })),
      { stopReason: 'toolUse' }),
    ...batch.calls.map((call): ToolResultMessage => {
      const result = batch.results.find(item => item.id === call.id)!;
      return {
        role: 'toolResult', toolCallId: call.id, toolName: call.name, isError: result.failed ?? false,
        timestamp: Date.now(), content: [{ type: 'text', text: result.text }],
      };
    }),
  ];
  agent.finishTurn = () => ({ action: 'end' });
  if (batch.additions?.length) {
    agent.state.messages.push({
      role: 'user', content: [{ type: 'text', text: batch.additions.join('\n') }], timestamp: Date.now(),
    });
  }
  const abort = () => agent.abort();
  signal?.throwIfAborted();
  signal?.addEventListener('abort', abort, { once: true });
  try {
    await agent.continue();
  } finally {
    signal?.removeEventListener('abort', abort);
  }
  signal?.throwIfAborted();
  const last = agent.state.messages.at(-1);
  if (last?.role !== 'assistant' || last.stopReason !== 'stop') throw new Error('合成查询未完成');
  return contentText(last.content);
}
