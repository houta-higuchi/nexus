// 仅供回环演示。两个库分别固定旧版、跟随当前版，不提供权威排序。
import { PGlite } from '@electric-sql/pglite';
import { vector } from '@electric-sql/pglite-pgvector';
import { createRetrievalIndex, createSourceSync, migrateRetrieval, parseText } from '@nexus/knowledge-core';
import { catalogToolChat } from '@nexus/ai-api';
import { createToolCatalog, deviceQuery } from '@nexus/tool-core';
import { createModelSession } from '@nexus/model-core';

export async function comparisonDemo(narrowUser) {
  const tenant = 'synthetic';
  const fileId = 'comparison-manual';
  const files = [{
    fileId, origin: 'file', type: 'txt', directories: [], tags: [], current: 'v3', versions: ['v2', 'v3'],
  }];
  const bases = [
    { id: 'previous', name: '旧机组手册（固定 v2）', policy: { fixed: { [fileId]: 'v2' } } },
    { id: 'current', name: '新机组手册（当前版）', policy: 'current' },
  ].map(base => ({ ...base, include: [fileId], exclude: [], rules: [] }));
  const blocked = new Set();
  const source = createSourceSync({
    tenant, revision: () => 1, read: async () => ({ tenant, revision: 1, complete: true, files }),
    bases: () => bases,
    access: {
      allowsBase: (user, assistant) => (user === 'lin' || (!!narrowUser && user === narrowUser)) && assistant === 'general',
      allowsVersion: (user, _assistant, _file, version) => !blocked.has(version) &&
        (user !== narrowUser || version === 'v3'),
    },
  });
  await source.reconcile();
  const db = new PGlite({ extensions: { vector } });
  await db.query('CREATE EXTENSION vector');
  await migrateRetrieval(db);
  const indexSpace = 'limits-v1:2:cosine';
  const index = createRetrievalIndex(db, { tenantId: tenant, generation: 'one', indexSpace, dimensions: 2 });
  const embedding = {
    revision: 'comparison', purpose: 'embedding', selection: 'auto', notify() {}, authorized: () => true,
    routes: [{ purpose: 'embedding', selection: 'auto', deployments: ['embedding'] }],
    deployments: [{
      id: 'embedding', model: 'limits-v1', provider: 'local', zone: 'dedicated', capabilities: ['embedding'],
      levels: ['Restricted'], maxInputBytes: 32000, indexSpace,
    }],
    async send({ parts }) { return parts[0].content.includes('E001') ? [1, 0] : [0, 1]; },
  };
  for (const [versionId, text] of [
    ['v2', '\nE001 适用于旧机组，上限为 70℃。'],
    ['v3', '\n\nE001 适用于新机组，上限为 75℃。'],
  ]) {
    const document = parseText({ fileId, versionId, title: '合成设备手册' }, text);
    await index.add(document, document.lines.map(() => 'E001'), createModelSession(embedding));
  }
  const catalog = createToolCatalog();
  const device = deviceQuery();
  catalog.deploy(device);
  catalog.configure(device.definition, [{ tenantId: tenant, subjectId: 'lin', assistantId: 'general', maxRisk: 1 }]);
  return {
    options: {
      tools: catalogToolChat(catalog, () => ({ tenantId: tenant, maxCalls: 1,
        scope: () => ({ permissions: ['device.read'], resources: blocked.has('E001') ? [] : ['E001'] }),
      })),
      knowledge: source.directory, retrieval: () => ({ index, embedding }),
      allowsSyntheticDevice: (user, assistant, code) => user === 'lin' && assistant === 'general' &&
        code === 'E001' && !blocked.has(code),
    },
    blocked, close: () => db.close(),
  };
}
