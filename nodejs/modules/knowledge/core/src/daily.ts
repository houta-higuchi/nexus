import { analyzeManifest, type TemperatureSource } from './manifest.js';
import { tableRows } from './table.js';

interface Day {
  date: string;
  hundredths: number | null;
  source?: {
    fileId: string;
    versionId: string;
    parseId: string;
    line: number;
    range: string;
    sheet?: string;
    reliability?: string;
  };
}

// 输入是固定 UTC+08:00 的自然日。用 UTC 序号枚举日期，避免依赖宿主时区。
function dayNumber(value: unknown) {
  if (typeof value !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(value)) throw new RangeError();
  const time = Date.parse(value);
  if (new Date(time).toISOString().slice(0, 10) !== value) throw new RangeError();
  return time / 86400000;
}

export async function dailyTemperatures(
  source: TemperatureSource, query: { device: string; start: string; endExclusive: string },
  signal: AbortSignal, renew: () => Promise<boolean>,
) {
  const first = dayNumber(query.start);
  const count = dayNumber(query.endExclusive) - first;
  if (count < 1 || count > 366 || !/^E\d{3}$/.test(query.device)) throw new RangeError();
  const days: Day[] = Array.from({ length: count }, (_, index) => ({
    date: new Date((first + index) * 86400000).toISOString().slice(0, 10), hundredths: null,
  }));
  // 排除的文件也参与了筛选。按清单顺序保留全部解析指纹。
  const parseIds: string[] = [];
  const manifest = await analyzeManifest(source, async (file, signal) => {
    const table = await source.read(file, signal);
    if (table.fileId !== file.fileId || table.versionId !== file.versionId) return 'failed';
    if (!table.parseId) return 'failed';
    parseIds.push(table.parseId);
    let included = false;
    let hasRows = false;
    for (const { cells, line, sheet, hidden } of tableRows(table)) {
      hasRows = true;
      const [device, second, reading, fourth] = cells;
      const date = fourth ?? second;
      if (hidden || (cells.length !== 3 && cells.length !== 4) ||
          (fourth && second?.header !== '原值') || cells.some((c, i) => c.hidden || c.column !== i + 1) ||
          device?.header !== '设备' || date?.header !== '日期' || reading?.header !== '温度(℃)' ||
          typeof device.value !== 'string' || !/^E\d{3}$/.test(device.value)) return 'failed';
      if (device.value !== query.device) continue;
      const day = days[dayNumber(date.value) - first];
      if (!day) continue;
      if (day.source) return 'failed';
      day.source = { ...file, parseId: table.parseId, line, range: 'A' + line + (fourth ? ':D' : ':C') + line,
        sheet, reliability: reading.reliability };
      if (typeof reading.value === 'number') {
        // 保证全部 366 天相加仍在安全整数范围，禁止悄悄截断小数。
        const scaled = Math.round(reading.value * 100);
        if (Math.abs(scaled) > 1e12 || scaled / 100 !== reading.value) return 'failed';
        day.hundredths = scaled;
      } else if (reading.kind !== 'blank' && reading.kind !== 'formula') return 'failed';
      included = true;
    }
    if (!hasRows) return 'failed';
    return included ? 'success' : 'excluded';
  }, signal, renew);
  if (!manifest) return;
  if (manifest.status !== 'complete') return null;
  return { conditions: { ...query, offset: '+08:00', dateFormat: 'YYYY-MM-DD', unit: '℃' }, days, manifest, parseIds };
}
