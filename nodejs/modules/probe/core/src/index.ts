import type { Probe } from '@nexus/probe-contracts';

export const syntheticProbe: Probe = {
  async query({ code }) {
    return { code, limitCelsius: code === 'E001' ? 75 : null };
  },
};

export * from './runs.js';
