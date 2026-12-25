import type { Capability, DataLevel, ModelPart, ModelPurpose } from '@nexus/model-contracts';

export interface Price {
  revision: string;
  inputMicros: number;
  outputMicros: number;
}

export interface Deployment {
  id: string;
  pool?: string;
  price?: Price;
  provider: string;
  model: string;
  zone: 'external' | 'private' | 'dedicated';
  levels: DataLevel[];
  capabilities: Capability[];
  maxInputBytes: number;
  toolProtocol?: string;
  indexSpace?: string;
}

export interface ModelAttempt {
  revision: string;
  purpose: ModelPurpose;
  provider: string;
  model: string;
  deployment: string;
  indexSpace?: string;
  parts: Omit<ModelPart, 'level'>[];
}
