import { createHash } from 'node:crypto';
import { DatabaseSync } from 'node:sqlite';

// 仅供本机合成数据，路径由宿主指定。一次 INSERT 原子地登记复核结果及其图表。
export function analysisRegistry<T>(path = ':memory:') {
  const db = new DatabaseSync(path, { timeout: 1000 });
  db.exec(`
    CREATE TABLE IF NOT EXISTS temperature_results (
      id TEXT PRIMARY KEY, fingerprint TEXT NOT NULL, body TEXT NOT NULL, checksum TEXT NOT NULL
    );
    CREATE TRIGGER IF NOT EXISTS trim_temperature_results AFTER INSERT ON temperature_results
    BEGIN
      DELETE FROM temperature_results WHERE rowid IN
        (SELECT rowid FROM temperature_results ORDER BY rowid DESC LIMIT -1 OFFSET 100);
    END;
  `);
  function checksum(id: string, key: string, body: string) {
    return createHash('sha256').update(JSON.stringify([id, key, body])).digest('hex');
  }
  function load(row?: Record<string, unknown>) {
    if (!row) return;
    const { id, fingerprint, body } = row;
    if (typeof id !== 'string' || typeof fingerprint !== 'string' || typeof body !== 'string' ||
        checksum(id, fingerprint, body) !== row.checksum) throw new Error('登记校验失败');
    return { id, item: JSON.parse(body) as T };
  }
  return {
    get(id: string) {
      return load(db.prepare('SELECT * FROM temperature_results WHERE id = ?').get(id))?.item;
    },
    find(key: string) {
      return load(db.prepare('SELECT * FROM temperature_results WHERE fingerprint = ? ORDER BY rowid DESC LIMIT 1').get(key));
    },
    save(id: string, key: string, item: T) {
      const body = JSON.stringify(item);
      db.prepare('INSERT INTO temperature_results VALUES (?, ?, ?, ?)').run(id, key, body, checksum(id, key, body));
    },
    close() { db.close(); },
  };
}
