// 仅回环 BFF 演示使用，全部样本与权限均为合成配置。
import { createKnowledgeDirectory } from '@nexus/knowledge-core';

const bases = [
  { id: 'manuals', name: '设备手册', include: ['sample-manual'] },
  { id: 'notes', name: '会议记录', include: ['sample-notes'] },
  { id: 'repair', name: '检修档案', include: ['sample-maintenance'] },
].map(base => ({ ...base, policy: 'current', exclude: [], rules: [] }));
const files = bases.map(({ include: [fileId] }) => ({
  fileId, origin: 'file', type: 'txt', directories: [], tags: [], current: 'v3', versions: ['v3'],
}));

const directory = createKnowledgeDirectory(() => ({ bases, files }), {
  allowsBase: (sub, assistant, id) => assistant === 'general' &&
    (sub === 'lin' || (sub === 'chen' && id !== 'repair')),
  allowsVersion: (sub, assistant, fileId, versionId) => assistant === 'general' && versionId === 'v3' &&
    (sub === 'lin' || (sub === 'chen' && fileId !== 'sample-maintenance')),
});

export const knowledge = {
  ...directory,
  allowsPreferenceExtraction: (_sub, _assistant, members) =>
    members.length === 1 && members[0].fileId === 'sample-notes' && members[0].versionId === 'v3',
};
