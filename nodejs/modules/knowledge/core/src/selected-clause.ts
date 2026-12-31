// 只解析一个具有明确量纲的数值条款。未标指标的旧格式按单位补齐。
const dimensions: Record<string, string> = {
  '℃': '温度', MPa: '压力', kPa: '压力', Pa: '压力', V: '电压', A: '电流', rpm: '转速',
};

export function readSelectedClause(line: string) {
  if (line.length > 120 || /不|未|可能|假设|预计|估计|推测|禁止|无效|作废|待确认|示例/.test(line)) return;
  const match = /^(?:([A-Z]{1,8}-?\d{1,8}) )?([\p{Script=Han}]{0,12}?) ?(?:适用于([\p{Script=Han}A-Z0-9-]{1,12})，)?(温度|压力|电压|电流|转速)?(上限|下限|保养周期|检修周期)为 ?(\d{1,7}(?:\.\d{1,4})?) ?(℃|MPa|kPa|Pa|V|A|rpm|天|小时|个月)。$/u.exec(line);
  if (!match) return;
  const [, code, component, scope, dimension, metric, number, unit] = match;
  const expected = dimensions[unit!];
  const cycle = metric!.endsWith('周期');
  if ((!code && !component && !dimension) || (dimension && dimension !== expected) ||
      (cycle ? !!expected : !expected) ||
      /温度|压力|电压|电流|转速|适用于|上限|下限/.test(component!)) return;
  return {
    subject: [code, component].filter(Boolean).join(' '), scope,
    metric: (expected ?? '') + metric, value: number!, unit: unit!,
  };
}
