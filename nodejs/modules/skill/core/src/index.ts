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
interface Draft { files: Files; assistantIds: string[]; required: string[]; optional: string[]; trigger?: string; group?: string }
interface Release extends Draft { version: number; bindings: Target[]; description: string; instructions: string }
interface Entry {
  name: string;
  revision: number;
  draft?: Draft;
  tested?: Target[];
  versions: Release[];
  active?: number;
  disabledAtRevision?: number;
  history: { actor: string; action: string; version?: number; at: string; revision: number }[];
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
  valid(object(value) && Object.keys(value).every(key => ['files', 'assistantIds', 'required', 'optional', 'trigger', 'group'].includes(key)));
  const { files, assistantIds, required, optional = [], trigger, group } = value;
  readPackage(name, files);
  valid(strings(assistantIds, /^[a-z][a-z0-9-]{0,31}$/) && assistantIds.length);
  const toolName = /^[a-zA-Z][a-zA-Z0-9_-]{0,63}$/;
  valid(strings(required, toolName) && strings(optional, toolName) && !optional.some(t => required.includes(t)));
  valid(trigger === undefined || typeof trigger === 'string' && trigger.trim() && trigger.length <= 64);
  valid(group === undefined || skillName(group));
  return structuredClone({ files: files as Files, assistantIds, required, optional, group, trigger: trigger?.trim() });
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
    for (const name of draft.optional) {
      const tool = target.tools.find(t => t.name === name);
      if (tool) tools.push({ name, version: tool.version });
    }
    return { assistantId, tools };
  });
}

function permitted(entry: Entry, assistantId: string, available: Tool[]) {
  const release = entry.active && entry.versions[entry.active - 1];
  if (!release) return;
  const binding = release.bindings.find(b => b.assistantId === assistantId);
  if (!binding) return;
  const tools = binding.tools.filter(ref => available.some(t => t.name === ref.name && t.version === ref.version));
  if (release.required.some(name => !tools.some(t => t.name === name))) return;
  return { release, tools };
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
        Object.keys(body).length === (action === 'save' || action === 'rollback' ? 4 : 3));
      const row: Entry = entries.get(name) ?? { name, revision: 0, history: [], versions: [] };
      if (revision !== row.revision) throw new SkillError(409);
      const previous = row.active;
      if (action === 'disable') {
        if (!previous) throw new SkillError(409);
        row.disabledAtRevision = row.revision + 1;
        delete row.active;
      } else if (action === 'rollback') {
        const version = body.version;
        valid(typeof version === 'number' && Number.isSafeInteger(version) && version > 0);
        const release = row.versions[version - 1];
        if (!release || previous === version) throw new SkillError(409);
        for (const id of release.assistantIds) {
          const target = targets.find(t => t.assistantId === id);
          if (!target || !permitted({ ...row, active: version }, id, target.tools)) throw new SkillError(409);
        }
        row.active = version;
      } else if (action === 'save') {
        row.draft = parseDraft(name, body.draft);
        delete row.tested;
      } else if (action === 'test' || action === 'publish') {
        const draft = row.draft;
        if (!draft) throw new SkillError(409);
        const { description, instructions } = readPackage(name, draft.files);
        const bindings = checkTargets(draft, targets);
        if (action === 'test') {
          row.tested = bindings;
        } else {
          if (JSON.stringify(row.tested) !== JSON.stringify(bindings)) throw new SkillError(409);
          row.active = row.versions.length + 1;
          row.versions.push({ ...draft, version: row.active, bindings, description, instructions });
          delete row.draft;
          delete row.tested;
        }
      } else throw new SkillError(400);
      const version = action === 'disable' ? previous : action === 'rollback' || action === 'publish' ? row.active : undefined;
      row.history.push({ actor: actor.sub, action, version, at: new Date().toISOString(), revision: ++row.revision });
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
    compose(assistantId: string, available: Tool[], text: string, explicit?: string) {
      let selected = [...entries.values()].flatMap(entry => {
        const match = permitted(entry, assistantId, available);
        if (!match) return [];
        const { trigger } = match.release;
        return entry.name === explicit || trigger && (trigger === '*' || text.includes(trigger))
          ? [{ entry, revision: entry.revision, ...match }] : [];
      });
      if (explicit) {
        const index = selected.findIndex(s => s.entry.name === explicit);
        if (index < 0) throw new SkillError(403);
        selected.unshift(...selected.splice(index, 1));
        const group = selected[0]!.release.group;
        if (group) selected = selected.filter(s => s.entry.name === explicit || s.release.group !== group);
      }
      if (!selected.length) return;
      const groups = new Map<string, string>();
      let clarification = '';
      for (const { entry, release } of selected) {
        if (!release.group) continue;
        const prior = groups.get(release.group);
        if (prior) {
          clarification = '方法互斥，请在本轮技能中选择 ' + prior + ' 或 ' + entry.name + ' 后重新提问。';
          selected = [];
          break;
        }
        groups.set(release.group, entry.name);
      }

      const materials = new Set<string>();
      const missing = new Set<string>();
      for (const { release, tools } of selected) {
        materials.add(release.instructions);
        for (const name of release.optional) if (!tools.some(t => t.name === name)) missing.add(name);
        // 仅读取正文直接链接且问题明确请求的静态资源。资源中的链接不再展开。
        for (const [, label, path] of release.instructions.matchAll(/\[([^\[\]\n]+)\]\s*\(([^)]+)\)/g)) {
          if (text.includes(label!) && resource.test(path!)) materials.add(release.files[path!]!.trim());
        }
      }
      const tools = [...new Map(selected.flatMap(s => s.tools).map(t => [t.name, t])).values()];
      return {
        clarification,
        refs: selected.map(s => ({ name: s.entry.name, version: s.release.version })),
        instructions: [...materials].join('\n'),
        tools: structuredClone(tools),
        notice: missing.size ? '已降级，缺少可选工具 ' + [...missing].join('、') : '',
        verify(current: Tool[], accessOnly = false) {
          if (!accessOnly && selected.some(s => (s.entry.disabledAtRevision ?? 0) > s.revision)) {
            throw new SkillError(403);
          }
          if (tools.some(ref => !current.some(t => t.name === ref.name && t.version === ref.version))) {
            throw new SkillError(403);
          }
        },
      };
    },
    load(assistantId: string, tools: Tool[], name: string) {
      const entry = entries.get(name);
      const match = entry && permitted(entry, assistantId, tools);
      if (!match) throw new SkillError(403);
      const { release } = match;
      return { name, version: release.version, instructions: release.instructions, required: structuredClone(match.tools.filter(t => release.required.includes(t.name))) };
    },
  };
}

export type SkillReleases = ReturnType<typeof createSkillReleases>;

export function skillTargets(
  assistants: () => { assistantId: string; active: number | null }[],
  tools: () => (Tool & { availability: string; assistants: string[] })[] | null,
): Target[] {
  const available = tools();
  if (!available) throw new SkillError(403);
  return assistants().filter(row => row.active).map(({ assistantId }) => ({
    assistantId,
    tools: available.filter(t => t.availability === 'available' && t.assistants.includes(assistantId))
      .map(({ name, version }) => ({ name, version })),
  }));
}
