export interface ProbeQuery {
  code: string;
}

export function isProbeQuery(value: unknown): value is ProbeQuery {
  return typeof value === 'object' && value !== null &&
    Object.keys(value).length === 1 && 'code' in value &&
    typeof value.code === 'string' && /^E[0-9]{3}$/.test(value.code);
}

export interface ProbeResult {
  code: string;
  limitCelsius: number | null;
}

export const PROBE = Symbol('Probe');

export interface Probe {
  query(input: ProbeQuery, signal?: AbortSignal): Promise<ProbeResult>;
}

export * from './stream.js';
