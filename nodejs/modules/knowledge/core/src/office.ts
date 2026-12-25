import { unzipSync } from 'fflate';
import { SaxesParser } from 'saxes';

export interface Element {
  name: string;
  attrs: Record<string, string>;
  children: Element[];
  text: string;
}

function invalid(): never { throw new Error('Office 文档无效或超出限制'); }

export function officeParts(bytes: Uint8Array, signal: AbortSignal, allowed: RegExp) {
  if (bytes.length < 22 || bytes[0] !== 80 || bytes[1] !== 75) invalid();
  let remaining = 16 * 1024 * 1024;
  const names = new Set<string>();
  const files = unzipSync(bytes, {
    filter({ name, size, originalSize }) {
      if (names.has(name) || names.size >= 512 || (remaining -= Math.max(size, originalSize)) < 0 ||
          /vbaProject\.bin$/i.test(name)) invalid();
      names.add(name);
      return allowed.test(name);
    },
  });
  let elements = 0;
  const decoder = new TextDecoder('utf-8', { fatal: true });
  return (path: string, root: string, optional = false) => {
    signal.throwIfAborted();
    const xml = files[path];
    const tree: Element = { name: '', attrs: {}, children: [], text: '' };
    if (optional && !xml) return tree;
    if (!xml) invalid();
    const stack = [tree];
    const parser = new SaxesParser();
    parser.on('doctype', invalid);
    parser.on('opentag', tag => {
      if (tag.name.endsWith(':f') || ++elements > 300_000 || stack.length > 64) invalid();
      const node: Element = { name: tag.name, attrs: tag.attributes, children: [], text: '' };
      stack.at(-1)!.children.push(node);
      stack.push(node);
    });
    parser.on('closetag', () => stack.pop());
    parser.on('text', text => { stack.at(-1)!.text += text; });
    parser.write(decoder.decode(xml)).close();
    const node = tree.children[0];
    return node?.name === root ? node : invalid();
  };
}

export const child = (node: Element, name: string) => node.children.find(item => item.name === name);
