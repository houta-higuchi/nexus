export function readTags(text = '') {
  return text.split(/\r?\n/).filter(line => line.trim()).map(line => {
    const split = line.indexOf(':');
    return split < 0 ? { name: line.trim() } : { name: line.slice(0, split).trim(), value: line.slice(split + 1) };
  });
}
