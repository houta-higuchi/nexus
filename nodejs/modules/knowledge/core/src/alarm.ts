export function alarmCode(question: string) {
  const codes = question.toUpperCase().match(/\bE\d{3}\b/g);
  if (codes?.length !== 1 || !/上限|阈值|限值/.test(question) && !/^E\d{3}[?？]?$/i.test(question.trim())) return;
  return codes[0];
}

export function limitCode(line: string) {
  return /^(E\d{3}) 上限为 \d{1,4}(?:\.\d{1,3})?℃。$/.exec(line)?.[1];
}
