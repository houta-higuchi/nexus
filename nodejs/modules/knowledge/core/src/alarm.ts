export function alarmCode(question: string) {
  const codes = question.toUpperCase().match(/\bE\d{3}\b/g);
  if (codes?.length !== 1 || !/上限|阈值|限值/.test(question) && !/^E\d{3}[?？]?$/i.test(question.trim())) return;
  return codes[0];
}
