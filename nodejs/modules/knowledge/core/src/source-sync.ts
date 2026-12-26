import { createKnowledgeDirectory, type KnowledgeBase, type KnowledgeFile } from './membership.js';

interface SourceState {
  tenant: string;
  revision: number;
  complete: true;
  files: KnowledgeFile[];
}

export const changes = ['create', 'version', 'rename', 'tags', 'directory', 'subtree', 'delete', 'restore', 'permission'] as const;
interface Notice {
  tenant: string;
  id: string;
  revision: number;
  kind: typeof changes[number];
}

// 受信的单租户合成来源。修订覆盖整个租户的文件状态，包括目录子树。
export function createSourceSync(source: {
  tenant: string;
  revision(): number;
  read(signal: AbortSignal): Promise<SourceState>;
  bases(): KnowledgeBase[];
  access: Parameters<typeof createKnowledgeDirectory>[1];
}) {
  let applied: SourceState | undefined;
  async function reconcile() {
    const signal = AbortSignal.timeout(5000);
    const next = await source.read(signal);
    signal.throwIfAborted();
    if (next.tenant !== source.tenant || next.complete !== true || !Number.isSafeInteger(next.revision) ||
        next.revision < 0 || !Array.isArray(next.files) ||
        new Set(next.files.map(file => file.fileId)).size !== next.files.length) throw new Error('来源状态不可确认');
    if (applied && applied.revision >= next.revision) return applied.revision;
    if (source.revision() !== next.revision) throw new Error('来源修订不一致');
    applied = structuredClone(next);
    return applied.revision;
  }

  async function notify(notice: Notice) {
    if (!notice || notice.tenant !== source.tenant || typeof notice.id !== 'string' || !notice.id ||
        notice.id.length > 128 || !changes.includes(notice.kind) || !Number.isSafeInteger(notice.revision) ||
        notice.revision < 0) throw new Error('来源通知无效');
    if (applied && notice.revision <= applied.revision) return applied.revision;
    const revision = await reconcile();
    if (revision < notice.revision) throw new Error('来源状态落后于通知');
    return revision;
  }

  function schedule(intervalMs: number, onFailure: () => void) {
    return scheduleReconciliation(intervalMs, reconcile, result => {
      if (result === undefined) onFailure();
    });
  }

  const directory = createKnowledgeDirectory(() => ({
    files: applied && applied.revision === source.revision() ? applied.files : undefined,
    bases: source.bases(),
  }), source.access);
  function latest(sub: string, assistantId: string, ids: string[], fileId: string) {
    const members = directory.resolve(sub, assistantId, ids);
    const current = applied?.files.find(file => file.fileId === fileId)?.current;
    return members?.find(file => file.fileId === fileId && file.versionId === current);
  }
  return { directory: { ...directory, latest }, notify, reconcile, schedule };
}

export function scheduleReconciliation<T>(intervalMs: number, reconcile: () => Promise<T>,
                                           done: (result?: T) => void) {
  if (!Number.isSafeInteger(intervalMs) || intervalMs < 1 || intervalMs > 2_147_483_647) {
    throw new RangeError('对账间隔无效');
  }
  let stopped = false;
  let timer = setTimeout(tick, intervalMs);
  async function tick() {
    const result = await reconcile().catch(() => undefined);
    try { done(result); }
    finally { if (!stopped) timer = setTimeout(tick, intervalMs); }
  }
  return () => { stopped = true; clearTimeout(timer); };
}
