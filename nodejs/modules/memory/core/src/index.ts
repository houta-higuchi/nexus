import postgres from 'postgres';

const preferences = {
  format: { values: ['表格', '分点', '段落'], explicit: /表格|制表|列表|清单|分点|逐条|列出|分条|项目符号|段落|成段|纯文本|自然段|一段|格式|排版|markdown|json|csv|table|list|paragraph/i },
  language: { values: ['中文', '英文', '日文'], explicit: /语言|[中英日法西葡俄韩德外汉][文语]|翻译|english|chinese|japanese/i },
  detail: { values: ['简洁', '详细'], explicit: /简|详|精炼|长|短|展开|一句|字以|brief|detail|concise/i },
};

type Key = keyof typeof preferences;
type Scope = { userId: string; assistantId: string; temporary: boolean };
type Item = { key: Key; value: string; revision: number; source: string; updatedAt: string };
type Profile = { enabled: boolean; version: number; items: (Item & { assistantId: string })[] };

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

function personalMemory(storage: Storage) {
  async function read(scope: Scope) {
    if (scope.temporary || !scope.userId || !scope.assistantId) throw new MemoryError(403);
    return (await storage.read(scope.userId)) ?? { enabled: true, version: 0, items: [] };
  }

  function view(scope: Scope, { enabled, version, items }: Profile) {
    return { enabled, version, items: items.filter(item => item.assistantId === scope.assistantId)
      .map(({ assistantId, ...item }) => item) };
  }

  return {
    async settings(scope: Scope) { return view(scope, await read(scope)); },
    async change(scope: Scope & { conversationId: string }, body: unknown) {
      if (!body || typeof body !== 'object' || Array.isArray(body)) throw new MemoryError(400);
      const { action, key, value, version } = body as Record<string, unknown>;
      const count = Object.keys(body).length;
      if (typeof version !== 'number' || !Number.isSafeInteger(version) || version < 0) throw new MemoryError(400);
      const profile = await read(scope);
      const next = { ...profile, version: profile.version + 1 };
      switch (action) {
        case 'save':
        case 'delete':
          if (!validKey(key) || count !== (action === 'save' ? 4 : 3)) throw new MemoryError(400);
          next.items = profile.items.filter(item => item.assistantId !== scope.assistantId || item.key !== key);
          if (action === 'save') {
            if (typeof value !== 'string' || !preferences[key].values.includes(value)) throw new MemoryError(400);
            if (!profile.enabled) throw new MemoryError(403);
            next.items.push({ assistantId: scope.assistantId, key, value, revision: next.version,
              source: scope.conversationId, updatedAt: new Date().toISOString() });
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
      return items.filter(item => !preferences[item.key].explicit.test(instruction))
        .map(({ key, value, revision }) => ({ key, value, revision }));
    },
  };
}

export type PersonalMemory = ReturnType<typeof personalMemory>;

export function createPersonalMemory() {
  const profiles = new Map<string, Profile>();
  return personalMemory({
    async read(user) { return profiles.get(user); },
    async save(user, next) {
      if ((profiles.get(user)?.version ?? 0) !== next.version - 1) return false;
      profiles.set(user, next);
      return true;
    },
  });
}

export function openPersonalMemory(url: string) {
  const sql = postgres(url, { max: 3, onnotice() {}, connection: { statement_timeout: 5000 } });
  const memory = personalMemory({
    async read(user) {
      const [profile] = await sql<Profile[]>`
        SELECT enabled, version, items FROM memory.preferences WHERE owner=${user}`;
      return profile;
    },
    async save(user, { version, enabled, items }) {
      // 只存当前有效值。保留空记录的版本，清空后旧请求仍无法覆盖。
      const result = await sql`
        INSERT INTO memory.preferences (owner, version, enabled, items)
        VALUES (${user}, ${version}, ${enabled}, ${sql.json(items)})
        ON CONFLICT (owner) DO UPDATE SET
          version=EXCLUDED.version, enabled=EXCLUDED.enabled, items=EXCLUDED.items
        WHERE memory.preferences.version=EXCLUDED.version-1`;
      return result.count === 1;
    },
  });
  return {
    ...memory,
    async migrate() {
      await sql.begin(async tx => {
        await tx`CREATE SCHEMA IF NOT EXISTS memory`;
        await tx`CREATE TABLE IF NOT EXISTS memory.preferences (
          owner text PRIMARY KEY, version integer NOT NULL, enabled boolean NOT NULL, items jsonb NOT NULL
        )`;
      });
    },
    close: () => sql.end(),
  };
}
