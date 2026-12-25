import { readFileSync } from 'node:fs';
import { parseDocument } from 'yaml';

export class SkillError extends Error {
  constructor(readonly status: 400 | 403 | 409) {
    super('技能操作未通过检查');
  }
}

function valid(condition: unknown): asserts condition {
  if (!condition) throw new SkillError(400);
}

function object(value: unknown): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value);
}

function skillName(name: unknown): name is string {
  return typeof name === 'string' && name.length <= 64 && /^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(name);
}

type Files = Record<string, string>;
const resource = /^(references|assets)\/(?:[\w-]+\/)*[\w-]+\.(md|txt)$/;

// 文件表只做精确键查找，不解压、不读磁盘、不解释 HTML 或命令。
// Markdown 仅支持以包根为起点的直接链接，间接链接与外部地址一律拒绝。
export function readPackage(name: string, files: unknown) {
  valid(skillName(name) && object(files) && Object.keys(files).length <= 32);
  let bytes = 0;
  for (const [path, text] of Object.entries(files)) {
    valid(path.length <= 160 && (path === 'SKILL.md' || resource.test(path)));
    valid(typeof text === 'string' && !text.includes('\0'));
    bytes += Buffer.byteLength(path) + Buffer.byteLength(text);
    valid(bytes <= 65536 && !/\]\s*[:\[]|<[!/?a-z]|\\|\.{2}\/|(?:https?|file):\/\//i.test(text));
    for (const match of text.matchAll(/\]\s*\(/g)) {
      const start = match.index + match[0].length;
      const end = text.indexOf(')', start);
      valid(end > start && end - start <= 160);
      const link = text.slice(start, end);
      valid(resource.test(link) && Object.hasOwn(files, link));
    }
  }
  const markdown = files['SKILL.md'];
  valid(typeof markdown === 'string' && Buffer.byteLength(markdown) <= 4096);
  const parts = /^---\n([\s\S]+?)\n---\n([\s\S]+)$/.exec(markdown.replaceAll('\r\n', '\n'));
  valid(parts && parts[2]!.trim());
  let header: unknown;
  try {
    const document = parseDocument(parts[1]!, { schema: 'core', strict: true });
    valid(!document.errors.length && !document.warnings.length);
    header = document.toJS({ maxAliasCount: 0 });
  } catch { throw new SkillError(400); }
  valid(object(header) && Object.keys(header).length === 2 && header.name === name);
  const description = header.description;
  valid(typeof description === 'string' && description.trim() && description.length <= 1024);
  return { description: description.trim(), instructions: parts[2]!.trim() };
}

interface Tool { name: string; version: string }
interface Target { assistantId: string; tools: Tool[] }
interface Draft { files: Files; assistantIds: string[]; required: string[] }
interface Release extends Draft { version: number; bindings: Target[]; description: string }
interface Entry {
  name: string;
  revision: number;
  draft?: Draft;
  tested?: Target[];
  versions: Release[];
  active?: number;
  history: { actor: string; action: string; at: string; revision: number }[];
}
interface Actor { sub: string; permissions: readonly string[] }

function manage(actor: Actor) {
  if (!actor.sub || !actor.permissions.includes('AiAdmin.Access') ||
      !actor.permissions.includes('AiAdmin.Skills.Manage')) throw new SkillError(403);
}

function strings(value: unknown, pattern: RegExp): value is string[] {
  return Array.isArray(value) && value.length <= 16 && new Set(value).size === value.length &&
    value.every(id => typeof id === 'string' && pattern.test(id));
}

function parseDraft(name: string, value: unknown): Draft {
  valid(object(value) && Object.keys(value).length === 3);
  const { files, assistantIds, required } = value;
  readPackage(name, files);
  valid(strings(assistantIds, /^[a-z][a-z0-9-]{0,31}$/) && assistantIds.length);
  valid(strings(required, /^[a-zA-Z][a-zA-Z0-9_-]{0,63}$/));
  return structuredClone({ files: files as Files, assistantIds, required });
}

function checkTargets(draft: Draft, targets: Target[]) {
  return draft.assistantIds.map(assistantId => {
    const target = targets.find(t => t.assistantId === assistantId);
    if (!target) throw new SkillError(409);
    const tools = draft.required.map(name => {
      const tool = target.tools.find(t => t.name === name);
      if (!tool) throw new SkillError(409);
      return { name, version: tool.version };
    });
    return { assistantId, tools };
  });
}

function permitted(entry: Entry, assistantId: string, available: Tool[]) {
  const release = entry.active && entry.versions[entry.active - 1];
  if (!release) return;
  const binding = release.bindings.find(b => b.assistantId === assistantId);
  if (!binding || binding.tools.some(ref =>
    !available.some(t => t.name === ref.name && t.version === ref.version))) return;
  return { release, binding };
}

export function createSkillReleases() {
  const name = 'fault-check';
  const files = Object.fromEntries(['SKILL.md', 'references/check.md'].map(path =>
    [path, readFileSync(new URL('../builtins/fault-check/' + path, import.meta.url), 'utf8')]));
  readPackage(name, files);
  const entries = new Map<string, Entry>();
  return {
    directory(actor: Actor) {
      manage(actor);
      return structuredClone({ builtins: [{ name, files }], entries: [...entries.values()] });
    },
    change(actor: Actor, body: unknown, targets: Target[]) {
      manage(actor);
      valid(object(body));
      const { action, revision, name } = body;
      valid(skillName(name) && Number.isSafeInteger(revision) &&
        Object.keys(body).length === (action === 'save' ? 4 : 3));
      const row: Entry = entries.get(name) ?? { name, revision: 0, history: [], versions: [] };
      if (revision !== row.revision) throw new SkillError(409);
      if (action === 'save') {
        row.draft = parseDraft(name, body.draft);
        delete row.tested;
      } else if (action === 'test' || action === 'publish') {
        const draft = row.draft;
        if (!draft) throw new SkillError(409);
        const { description } = readPackage(name, draft.files);
        const bindings = checkTargets(draft, targets);
        if (action === 'test') {
          row.tested = bindings;
        } else {
          if (JSON.stringify(row.tested) !== JSON.stringify(bindings)) throw new SkillError(409);
          row.active = row.versions.length + 1;
          row.versions.push({ ...draft, version: row.active, bindings, description });
          delete row.draft;
          delete row.tested;
        }
      } else throw new SkillError(400);
      row.history.push({ actor: actor.sub, action, at: new Date().toISOString(), revision: ++row.revision });
      entries.set(name, row);
      return { revision: row.revision };
    },
    list(assistantId: string, tools: Tool[]) {
      return [...entries.values()].flatMap(entry => {
        const match = permitted(entry, assistantId, tools);
        if (!match) return [];
        const { name } = entry;
        const { version, description } = match.release;
        return [{ name, version, description }];
      });
    },
    load(assistantId: string, tools: Tool[], name: string) {
      const entry = entries.get(name);
      const match = entry && permitted(entry, assistantId, tools);
      if (!match) throw new SkillError(403);
      const { release, binding } = match;
      const { instructions } = readPackage(name, release.files);
      return { name, version: release.version, instructions, required: structuredClone(binding.tools) };
    },
  };
}

export type SkillReleases = ReturnType<typeof createSkillReleases>;
