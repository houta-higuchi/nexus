import { createAssistantApp } from '@nexus/ai-api';
import { tableParser } from '@nexus/knowledge-core';

const image = 'sha256:' + 'a'.repeat(64);
const question = { question: 'E001 的平均温度？', start: '2026-01-01', endExclusive: '2026-01-04' };
const output = { metrics: { total: 4301, mean: 2151 }, rows: [1, 3] };

async function fixture(t, runner, analysisOptions) {
  const state = {
    permissions: ['Assistant.Access', 'analysis.execute', 'analysis.read', 'analysis.code', 'analysis.inputs', 'analysis.chart'],
    allowed: true, now: 1000, calls: [], output,
    csv: ['E001,2026-01-01,20.01', 'E001,2026-01-03,23'],
  };
  const source = {
    now: () => state.now,
    allows: async (id, files) => !files.some(file => file.fileId === 'a' && file.versionId === 'v2') ||
      (id === 'frozen' && state.allowed),
    open: async () => ({ id: 'frozen', cutoff: 1000, expiresAt: 5000, total: 2 }),
    page: async (id, offset) => ({
      id, offset, end: offset === 1 && !state.truncated,
      items: [{ fileId: offset ? 'b' : 'a', versionId: state.version ?? 'v2', matches: offset ? 1 : 2 }],
    }),
    read: async (file, signal) => tableParser.parse({
      ...file, type: 'text/csv', title: '日温',
      bytes: Buffer.from('设备,日期,温度(℃)\n' + state.csv[file.fileId === 'a' ? 0 : 1]),
    }, signal),
  };
  const app = await createAssistantApp({
    session: async sub => ({ sub, permissions: state.permissions }),
    statistics: (_sub, id) => id === 'line' ? source : undefined,
    analysisOptions,
    analysisRunner: runner ?? {
      image,
      healthy: () => true,
      analyze: async job => {
        state.calls.push(job);
        state.afterRun?.();
        const reason = state.failures?.shift();
        if (reason) return { reason };
        return { reason: 'success', image, data: state.results?.shift() ?? state.output };
      },
    },
  });
  await app.listen(0, '127.0.0.1');
  state.close = () => app.close();
  t?.after(state.close);
  const url = await app.getUrl() + '/api/ai/knowledge-bases/line/temperature-analyses';
  state.post = (body = question, sub = 'lin') => fetch(url, {
    method: 'POST', body: JSON.stringify(body), headers: { authorization: 'Bearer ' + sub, 'content-type': 'application/json' },
  });
  state.read = (path, sub = 'lin') => fetch(url + '/' + path, { headers: { authorization: 'Bearer ' + sub } });
  return state;
}

const firstDay = { ...question, endExclusive: '2026-01-02' };
const single = { metrics: { total: 2001, mean: 2001 }, rows: [1] };

export { fixture, image, output, question, firstDay, single };
