import type postgres from 'postgres';
import type { LaunchFile } from './launch.js';
import type { Run } from './run.js';

export interface RecordHeader {
  conversationId: string;
  owner: string;
  assistantId: string;
  temporary: boolean;
  launchId?: string;
  launchFiles?: LaunchFile[];
  updatedAt: number;
  title?: string;
  pinned?: boolean;
  archived?: boolean;
  changes: Map<string, string>;
}

type Saved = Omit<RecordHeader, 'changes'> & { changes: [string, string][] };
export interface Answer {
  conversation: string;
  request: string;
  data: ReturnType<Run['save']>;
  updated: Date;
}

// 和持久读取共用 Assistant 事务。普通轮次只记录终态，不序列化运行时对象、订阅或登录凭据。
export function conversationHistory(sql: postgres.Sql) {
  const json = (value: unknown) => sql.json(JSON.parse(JSON.stringify(value)));

  return {
    async migrate(tx: postgres.TransactionSql) {
      await tx`CREATE TABLE IF NOT EXISTS assistant.conversations (
        id text PRIMARY KEY, owner text NOT NULL, request text NOT NULL, data jsonb NOT NULL,
        UNIQUE(owner, request)
      )`;
      // 工单 14 的旧检查点没有创建命令。使用外部请求无法指定的键补齐会话。
      await tx`INSERT INTO assistant.conversations(id,owner,request,data)
        SELECT DISTINCT ON (conversation) conversation, owner, ':legacy:' || conversation,
          jsonb_build_object('conversationId', conversation, 'owner', owner,
            'assistantId', data->'assistantId', 'temporary', data->'temporary',
            'updatedAt', floor(extract(epoch FROM created) * 1000), 'changes', '[]'::jsonb)
        FROM assistant.read_tasks
        ORDER BY conversation, created DESC ON CONFLICT DO NOTHING`;
      await tx`CREATE TABLE IF NOT EXISTS assistant.answers (
        conversation text REFERENCES assistant.conversations(id) ON DELETE CASCADE,
        request text NOT NULL, data jsonb NOT NULL, updated timestamptz NOT NULL DEFAULT now(),
        PRIMARY KEY(conversation, request)
      )`;
    },
    async load(owner: string) {
      const headers = await sql<{ data: Saved; request: string }[]>`
        SELECT data, request FROM assistant.conversations WHERE owner=${owner}`;
      const answers = await sql<Answer[]>`
        SELECT a.* FROM assistant.answers a JOIN assistant.conversations c ON c.id=a.conversation
        WHERE c.owner=${owner} ORDER BY a.updated`;
      return { headers, answers };
    },
    async create(row: RecordHeader, request: string) {
      const { conversationId, owner, assistantId, temporary, launchId, launchFiles, updatedAt } = row;
      const data: Saved = { conversationId, owner, assistantId, temporary, launchId, launchFiles, updatedAt, changes: [] };
      await sql`INSERT INTO assistant.conversations(id,owner,request,data)
        VALUES (${conversationId},${owner},${request},${json(data)})`;
    },
    async change(row: RecordHeader) {
      const { title, pinned, archived, changes } = row;
      await sql`UPDATE assistant.conversations SET data=data || ${json({ title, pinned, archived, changes: [...changes] })}
        WHERE id=${row.conversationId} AND owner=${row.owner}`;
    },
    async complete(request: string, run: Run) {
      await sql`INSERT INTO assistant.answers(conversation,request,data)
        VALUES (${run.conversationId},${request},${json(run.save())})`;
    },
    async remove(owner: string, id: string) {
      await sql.begin(async tx => {
        await tx`DELETE FROM assistant.read_tasks WHERE owner=${owner} AND conversation=${id}`;
        await tx`DELETE FROM assistant.conversations WHERE owner=${owner} AND id=${id}`;
      });
    },
  };
}
