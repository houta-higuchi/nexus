export type ModelSelection = 'auto' | 'fast' | 'deep' | { model: string };

export function isModelSelection(value: unknown): value is ModelSelection {
  return value === 'auto' || value === 'fast' || value === 'deep' ||
    (typeof value === 'object' && value !== null && Object.keys(value).length === 1 &&
      'model' in value && typeof value.model === 'string' && value.model.trim().length > 0);
}

export type ModelPurpose = 'inference' | 'summary' | 'embedding' | 'rerank' | 'vision' | 'ocr';
export type Capability = 'text' | 'tools' | 'stream' | 'structured' | 'embedding' | 'rerank' | 'vision' | 'ocr';
export type DataLevel = 'Public' | 'Internal' | 'Confidential' | 'Restricted' | 'Unclassified';

export interface ModelPart {
  kind: 'system' | 'user' | 'assistant' | 'memory' | 'tools' | 'result' | 'media' | 'document';
  content: string;
  level?: DataLevel;
}

export interface ModelInput {
  parts: readonly ModelPart[];
  required?: readonly Capability[];
  indexSpace?: string;
  toolProtocol?: string;
}

export interface ModelNotice {
  type: 'model-switched' | 'model-unavailable';
  message: string;
}

export interface ModelSession<T> {
  invoke(input: ModelInput, signal?: AbortSignal): Promise<T>;
}

export class ModelUnavailable extends Error {
  readonly code = 'MODEL_UNAVAILABLE';
  constructor() {
    super('当前没有获准且兼容的模型部署，调用已停止。');
  }
}

export class ModelLimit extends Error {
  readonly code = 'MODEL_LIMIT';
  constructor() {
    super('已达到模型调用限额，请缩小范围或稍后重试。');
  }
}

export interface ModelUsage {
  inputTokens: number;
  outputTokens: number;
  cachedTokens?: number;
  reasoningTokens?: number;
  actualMicros?: number;
}
