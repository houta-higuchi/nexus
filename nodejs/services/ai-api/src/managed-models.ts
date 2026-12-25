import { createModelReleases, type Deployment, type ModelReleases, type ModelProbe } from '@nexus/model-core';
import { deployments, sampleResponse } from './chat-model.js';

// 回环演示的受信目录。服务地址、凭据及信任等级不能来自管理请求。
export function createManagedModels(probe: ModelProbe = async request => {
  if (request.purpose === 'vision' || request.purpose === 'ocr') return request.parts[0]?.content === 'sample-page';
  if (request.purpose === 'embedding') return request.indexSpace === 'sample-v1';
  if (request.purpose === 'rerank') return request.model === 'sample-search';
  return typeof sampleResponse(request) === 'string';
}): ModelReleases {
  const targets: Deployment[] = [
    ...deployments,
    { id: 'public', provider: 'external-demo', model: 'sample-fast', zone: 'external', levels: ['Public'],
      capabilities: ['text', 'stream', 'tools'], toolProtocol: 'nexus-v1', maxInputBytes: 16000 },
    { id: 'media', provider: 'synthetic', model: 'sample-media', zone: 'dedicated', levels: ['Restricted'],
      capabilities: ['vision', 'ocr'], maxInputBytes: 32000 },
    { id: 'search', provider: 'synthetic', model: 'sample-search', zone: 'dedicated', levels: ['Restricted'],
      capabilities: ['embedding', 'rerank'], maxInputBytes: 32000, indexSpace: 'sample-v1' },
  ];
  return createModelReleases(targets, {
    pools: [{ id: 'shared', concurrency: 4, tokens: 1000000 }, { id: 'batch', concurrency: 2, tokens: 500000 }],
    deployments: targets.map(({ id }) => ({
      id, pool: id === 'search' ? 'batch' : 'shared', inputMicros: 1, outputMicros: 2, concurrency: 4, tokens: 1000000,
    })),
    routes: [
      { purpose: 'inference', selection: 'auto', deployments: ['sample-fast', 'sample-pro'], priority: 'interactive' },
      { purpose: 'inference', selection: 'fast', deployments: ['sample-fast'], priority: 'interactive' },
      { purpose: 'inference', selection: 'deep', deployments: ['sample-pro'], priority: 'interactive' },
      { purpose: 'inference', selection: { model: 'sample-pro' }, deployments: ['sample-pro'], priority: 'interactive' },
    ],
  }, probe);
}
