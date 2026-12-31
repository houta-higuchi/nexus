import { tableRows, type TableDocument } from './table.js';

export interface ManifestFile {
  fileId: string;
  versionId: string;
}

export interface ManifestHeader {
  id: string;
  cutoff: number;
  expiresAt: number;
  total: number;
}

export interface ManifestSource {
  now(): number;
  // 合成消费端允许故障样本降级。受控来源只容许明确识别的输入缺失。
  orderedByFileId?: true;
  canRecover?(error: unknown): boolean;
  allows(id: string | undefined, files: readonly ManifestFile[], signal: AbortSignal): Promise<boolean>;
  open(signal: AbortSignal): Promise<ManifestHeader>;
  page(id: string, offset: number, signal: AbortSignal): Promise<{
    id: string;
    offset: number;
    items: (ManifestFile & { matches: number })[];
    end: boolean;
  }>;
}

function validId(value: string) {
  return typeof value === 'string' && value.length <= 128 && value.trim().length > 0;
}

function validPage(
  page: Awaited<ReturnType<ManifestSource['page']>> | undefined,
  id: string, total: number, seen: Set<string>, previous: string | undefined,
) {
  if (!page || page.id !== id || page.offset !== seen.size || !Array.isArray(page.items) ||
      page.items.length > 1000 || (!page.items.length && total !== 0)) return false;
  for (const item of page.items) {
    if (!item || !validId(item.fileId) || !validId(item.versionId) || seen.has(item.fileId) ||
        !Number.isSafeInteger(item.matches) || item.matches < 1 || item.matches > 10000) return false;
    if (previous !== undefined) {
      if (item.fileId <= previous) return false;
      previous = item.fileId;
    }
    seen.add(item.fileId);
  }
  return seen.size <= total && page.end === (seen.size === total);
}

export type InputStatus = 'success' | 'failed' | 'excluded';

export async function analyzeManifest(
  source: ManifestSource,
  process: (file: ManifestFile, signal: AbortSignal) => Promise<InputStatus>,
  signal: AbortSignal,
  renew: () => Promise<boolean>,
) {
  function recover(error: unknown) {
    signal.throwIfAborted();
    if (source.canRecover && !source.canRecover(error)) throw error;
  }
  async function authorized(id: string | undefined, files: ManifestFile[]) {
    signal.throwIfAborted();
    const allowed = await renew() === true && await source.allows(id, files, signal) === true;
    signal.throwIfAborted();
    return allowed;
  }
  if (!await authorized(undefined, [])) return;
  const { id, cutoff, total, expiresAt } = await source.open(signal);
  if (!validId(id) || !Number.isSafeInteger(total) || total < 0 || total > 10_000 ||
      !Number.isSafeInteger(cutoff) || cutoff < 0 || !Number.isSafeInteger(expiresAt) || expiresAt <= cutoff) {
    throw new Error('无效清单');
  }
  function expired() {
    const now = source.now();
    if (!Number.isSafeInteger(now) || now < cutoff) throw new Error('无法核对截止点');
    return now >= expiresAt;
  }
  const inputs: (ManifestFile & { status: InputStatus })[] = [];
  let matched = 0;
  const seen = new Set<string>();
  let complete = false;
  pages: for (;;) {
    if (!await authorized(id, inputs)) return;
    if (expired()) break;
    const page = await source.page(id, inputs.length, signal).catch(error => { recover(error); return undefined; });
    if (!page || !validPage(page, id, total, seen,
      source.orderedByFileId ? inputs.at(-1)?.fileId ?? '' : undefined)) break;
    for (const { fileId, versionId, matches } of page.items) {
      const file = { fileId, versionId };
      if (!await authorized(id, [file])) return;
      if (expired()) break pages;
      const status = await process(file, signal).catch(error => {
        recover(error);
        return 'failed' as const;
      });
      inputs.push({ ...file, status });
      matched += matches;
    }
    if (page.end) {
      complete = true;
      break;
    }
  }
  if (!await authorized(id, inputs)) return;
  const unique = inputs.length;
  const success = inputs.filter(i => i.status === 'success').length;
  const excluded = inputs.filter(i => i.status === 'excluded').length;
  const failed = unique - success - excluded;
  const ratio = total > excluded ? success / (total - excluded) : null;
  const reason = expired() ? 'expired' : !complete ? 'incomplete-manifest' :
    failed ? 'missing-input' : undefined;
  return { id, expiresAt, cutoff, inputs, status: reason ? 'partial' : 'complete', reason,
    coverage: { matched, duplicates: matched - unique, total, unique, success, failed, excluded,
      missing: total - unique, ratio } };
}

export interface TemperatureSource extends ManifestSource {
  read(file: ManifestFile, signal: AbortSignal): Promise<TableDocument>;
}

export function measureTemperature(file: ManifestFile, table: TableDocument, exceeds: (value: number) => boolean) {
  if (table.fileId !== file.fileId || table.versionId !== file.versionId) return 'failed';
  let rows = 0;
  let measured = 0;
  let exceeded = 0;
  for (const { cells, hidden } of tableRows(table)) {
    rows++;
    const [code, temperature] = cells;
    if (hidden || cells.length !== 2 || code?.hidden || temperature?.hidden ||
        code?.header !== '设备' || temperature?.header !== '温度(℃)' ||
        typeof code.value !== 'string' || !/^E[0-9]{3}$/.test(code.value)) return 'failed';
    if (code.value !== 'E001') continue;
    const value = temperature.value;
    if (typeof value !== 'number' || !Number.isFinite(value)) return 'failed';
    measured++;
    if (exceeds(value)) exceeded++;
  }
  if (!rows) return 'failed';
  if (!measured) return 'excluded';
  return { measured, exceeded };
}

export async function temperatureStatistics(
  source: TemperatureSource | ManifestSource & {
    measure(file: ManifestFile): Promise<ReturnType<typeof measureTemperature>>;
  },
  policy: {
    rule: { id: string; operator: '>'; limitCelsius: number };
    exceeds(celsius: number): boolean;
  },
  signal: AbortSignal,
  renew: () => Promise<boolean>,
) {
  let observedExceeded = 0;
  let observations = 0;
  const device = 'E001';
  const report = await analyzeManifest(source, async (file, signal) => {
    const counts = 'measure' in source ? await source.measure(file) :
      measureTemperature(file, await source.read(file, signal), policy.exceeds);
    if (typeof counts === 'string') return counts;
    const { measured, exceeded } = counts;
    observations += measured;
    observedExceeded += exceeded;
    return 'success';
  }, signal, renew);
  if (!report) return;
  const { id, expiresAt, ...statistics } = report;
  return { ...statistics, device, rule: policy.rule, observations, observedExceeded,
    ...(report.status === 'complete' && observations > 0 && { overallExceeded: observedExceeded }) };
}
