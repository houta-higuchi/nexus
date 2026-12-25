import { DatabaseSync } from 'node:sqlite';
import { isDeepStrictEqual } from 'node:util';
import type { ToolDefinition } from './types.js';
import type { Policy, ToolRegistry } from './release.js';

// 仅供本机合成实例验证。每个实例一个连接，重启沿用实例 ID，租约独立于人工策略。
export function openLocalToolRegistry(path: string, instanceId: string): ToolRegistry & { close(): void } {
  const db = new DatabaseSync(path, { timeout: 1000 });
  db.exec(`
    CREATE TABLE IF NOT EXISTS definitions (ref TEXT PRIMARY KEY, body TEXT NOT NULL);
    CREATE TABLE IF NOT EXISTS policies (name TEXT PRIMARY KEY, revision INTEGER NOT NULL, body TEXT NOT NULL);
    CREATE TABLE IF NOT EXISTS instances (ref TEXT, id TEXT, expires INTEGER NOT NULL, PRIMARY KEY(ref, id));
  `);
  const remove = db.prepare('DELETE FROM instances WHERE id = ?');
  remove.run(instanceId);
  return {
    register(ref: string, definition: ToolDefinition) {
      db.prepare('INSERT OR IGNORE INTO definitions VALUES (?, ?)').run(ref, JSON.stringify(definition));
      const row = db.prepare('SELECT body FROM definitions WHERE ref = ?').get(ref);
      if (!isDeepStrictEqual(JSON.parse(String(row?.body)), definition)) throw new Error('工具版本冲突');
    },
    heartbeat(ref, now, healthy) {
      db.prepare('INSERT OR REPLACE INTO instances VALUES (?, ?, ?)').run(ref, instanceId, healthy ? now + 30_000 : now);
    },
    others(ref, now) {
      const row = db.prepare('SELECT count(*) AS n FROM instances WHERE ref = ? AND id != ? AND expires > ?')
        .get(ref, instanceId, now);
      return Number(row?.n);
    },
    read(name) {
      const row = db.prepare('SELECT body FROM policies WHERE name = ?').get(name);
      return row && JSON.parse(String(row.body)) as Policy;
    },
    commit(name, state) {
      const json = JSON.stringify(state);
      const change = state.revision === 1
        ? db.prepare('INSERT OR IGNORE INTO policies VALUES (?, 1, ?)').run(name, json)
        : db.prepare('UPDATE policies SET revision = ?, body = ? WHERE name = ? AND revision = ?')
          .run(state.revision, json, name, state.revision - 1);
      return change.changes === 1;
    },
    close() {
      remove.run(instanceId);
      db.close();
    },
  };
}
