import postgres from 'postgres';

const preferences = {
  format: { values: ['表格', '分点', '段落'], explicit: /表格|制表|列表|清单|分点|逐条|列出|分条|项目符号|段落|成段|纯文本|自然段|一段|格式|排版|markdown|json|csv|table|list|paragraph/i },
  language: { values: ['中文', '英文', '日文'], explicit: /语言|[中英日法西葡俄韩德外汉][文语]|翻译|english|chinese|japanese/i },
  detail: { values: ['简洁', '详细'], explicit: /简|详|精炼|长|短|展开|一句|字以|brief|detail|concise/i },
};

type Key = keyof typeof preferences;
type Scope = { userId: string; assistantId: string; temporary: boolean; allowsSource?(runId: string): boolean };
type Item = { key: Key; value: string; revision: number; source: string; updatedAt: string;
  sourceRunId?: string; candidateRevision?: number; expiresAt?: string; invalidated?: boolean; pending?: boolean };
type Profile = { enabled: boolean; extraction: boolean; version: number; items: (Item & { assistantId: string })[] };

export class MemoryError extends Error {
  constructor(readonly status: 400 | 403 | 409) { super(); }
}

function validKey(key: unknown): key is Key {
  return typeof key === 'string' && Object.hasOwn(preferences, key);
}

interface Storage {
  read(user: string): Promise<Profile | undefined>;
  save(user: string, next: Profile): Promise<boolean>;
}

function personalMemory(storage: Storage, now: () => number) {
  async function read(scope: Scope) {
    if (scope.temporary || !scope.userId || !scope.assistantId) throw new MemoryError(403);
    return (await storage.read(scope.userId)) ?? { enabled: true, extraction: false, version: 0, items: [] };
  }

  function visible(scope: Scope, item: Profile['items'][number]) {
    return item.assistantId === scope.assistantId &&
      (!item.sourceRunId || scope.allowsSource?.(item.sourceRunId) === true);
  }

  function status(item: Item) {
    if (item.invalidated) return 'invalidated';
    if (item.expiresAt && now() >= Date.parse(item.expiresAt)) return 'expired';
    return item.pending ? 'pending' : 'active';
  }

  function view(scope: Scope, { enabled, extraction, version, items }: Profile) {
    return { enabled, extraction, version, items: items.filter(item => visible(scope, item))
      .map(item => {
        const { assistantId, pending, invalidated, ...preference } = item;
        return { ...preference, status: status(item) };
      }) };
  }

  return {
    async prepareExtraction(scope: Scope & { conversationId: string },
      task: { runId: string; text: string; sensitive: boolean }) {
      if (scope.temporary || task.sensitive !== false) return;
      const match = /^我习惯用(.{2})回答[。！]?$/.exec(task.text.trim());
      if (!match) return;
      const profile = await read(scope);
      if (!profile.enabled || !profile.extraction) return;
      // 只从独立的用户偏好表达提取封闭枚举，不持久化消息或模型输出。
      return async () => {
        if (!scope.allowsSource?.(task.runId)) return;
        const value = match[1]!;
        const key = (Object.keys(preferences) as Key[]).find(k => preferences[k].values.includes(value));
        if (!key || profile.items.some(item => item.assistantId === scope.assistantId && item.key === key)) return;
        const revision = profile.version + 1;
        const item = { assistantId: scope.assistantId, key, value, revision, source: scope.conversationId,
          updatedAt: new Date(now()).toISOString(), expiresAt: new Date(now() + 30 * 86400000).toISOString(),
          sourceRunId: task.runId, candidateRevision: revision, pending: true };
        // 任务排队后发生关闭、删除或更正时，版本比较会丢弃迟到的候选。
        await storage.save(scope.userId, { ...profile, version: revision, items: [...profile.items, item] });
      };
    },
    async settings(scope: Scope) { return view(scope, await read(scope)); },
    async change(scope: Scope & { conversationId: string }, body: unknown) {
      if (!body || typeof body !== 'object' || Array.isArray(body)) throw new MemoryError(400);
      const { action, key, value, version } = body as Record<string, unknown>;
      const count = Object.keys(body).length;
      if (typeof version !== 'number' || !Number.isSafeInteger(version) || version < 0) throw new MemoryError(400);
      const profile = await read(scope);
      const next = { ...profile, version: profile.version + 1 };
      switch (action) {
        case 'startExtraction':
        case 'stopExtraction':
          if (count !== 2) throw new MemoryError(400);
          if (!profile.enabled) throw new MemoryError(403);
          next.extraction = action === 'startExtraction';
          break;
        case 'invalidate':
        case 'confirm': {
          if (count !== 3 || !validKey(key)) throw new MemoryError(400);
          const candidate = profile.items.find(item => item.key === key && visible(scope, item));
          const confirm = action === 'confirm';
          if (!candidate || (confirm && !profile.enabled) ||
              status(candidate) !== (confirm ? 'pending' : 'active')) throw new MemoryError(403);
          next.items = profile.items.map(item => item !== candidate ? item :
            { ...item, pending: false, invalidated: !confirm, revision: next.version, updatedAt: new Date(now()).toISOString() });
          break;
        }
        case 'save':
        case 'delete':
          if (!validKey(key) || count !== (action === 'save' ? 4 : 3)) throw new MemoryError(400);
          next.items = profile.items.filter(item => item.assistantId !== scope.assistantId || item.key !== key);
          if (action === 'save') {
            if (typeof value !== 'string' || !preferences[key].values.includes(value)) throw new MemoryError(400);
            if (!profile.enabled) throw new MemoryError(403);
            next.items.push({ assistantId: scope.assistantId, key, value, revision: next.version,
              source: scope.conversationId, updatedAt: new Date(now()).toISOString() });
          }
          break;
        case 'clear':
        case 'disable':
        case 'enable':
          if (count !== 2) throw new MemoryError(400);
          if (action === 'clear') next.items = [];
          else next.enabled = action === 'enable';
          break;
        default: throw new MemoryError(400);
      }
      if (version !== profile.version || !await storage.save(scope.userId, next)) throw new MemoryError(409);
      return view(scope, next);
    },
    async recall(scope: Scope, instruction: string) {
      if (scope.temporary || /(?:不|别|忽略|跳过|关闭|停用|删除|清空|忘记|ignore|without).{0,12}(?:偏好|记忆|preference|memor(?:y|ies))/i.test(instruction)) return [];
      const { enabled, items } = view(scope, await read(scope));
      if (!enabled) return [];
      return items.filter(item => item.status === 'active' && !preferences[item.key].explicit.test(instruction))
        .map(({ key, value, revision }) => ({ key, value, revision }));
    },
  };
}

export type PersonalMemory = ReturnType<typeof personalMemory>;

export function createPersonalMemory(now = Date.now) {
  const profiles = new Map<string, Profile>();
  return personalMemory({
    async read(user) { return profiles.get(user); },
    async save(user, next) {
      if ((profiles.get(user)?.version ?? 0) !== next.version - 1) return false;
      profiles.set(user, next);
      return true;
    },
  }, now);
}

export function openPersonalMemory(url: string, now = Date.now) {
  const sql = postgres(url, { max: 3, onnotice() {}, connection: { statement_timeout: 5000 } });
  const memory = personalMemory({
    async read(user) {
      const [profile] = await sql<Profile[]>`
        SELECT enabled, extraction, version, items FROM memory.preferences WHERE owner=${user}`;
      return profile;
    },
    async save(user, { version, enabled, extraction, items }) {
      // 每个键只存当前版本。保留空记录的版本，清空后旧请求仍无法覆盖。
      const result = await sql`
        INSERT INTO memory.preferences (owner, version, enabled, extraction, items)
        VALUES (${user}, ${version}, ${enabled}, ${extraction}, ${sql.json(items)})
        ON CONFLICT (owner) DO UPDATE SET
          version=EXCLUDED.version, enabled=EXCLUDED.enabled, extraction=EXCLUDED.extraction, items=EXCLUDED.items
        WHERE memory.preferences.version=EXCLUDED.version-1`;
      return result.count === 1;
    },
  }, now);
  return {
    ...memory,
    async migrate() {
      await sql.begin(async tx => {
        await tx`CREATE SCHEMA IF NOT EXISTS memory`;
        await tx`CREATE TABLE IF NOT EXISTS memory.preferences (
          owner text PRIMARY KEY, version integer NOT NULL, enabled boolean NOT NULL, items jsonb NOT NULL
        )`;
        await tx`ALTER TABLE memory.preferences ADD COLUMN IF NOT EXISTS extraction boolean NOT NULL DEFAULT false`;
      });
    },
    close: () => sql.end(),
  };
}
