export interface SourceRule {
  id: string;
  revision: number;
  directory?: { id: string; subtree: boolean };
  tags?: { match: 'all' | 'any'; ids: string[] };
  types?: string[];
}

export interface KnowledgeBase {
  id: string;
  name: string;
  policy: 'current' | 'formal' | { fixed: Record<string, string> };
  rules: SourceRule[];
  include: string[];
  exclude: string[];
}

export interface KnowledgeFile {
  fileId: string;
  name?: string;
  type: string;
  origin: 'file' | 'temporary' | 'generated';
  /** 每条关联从根到直接父目录的 ID 序列。 */
  directories: string[][];
  tags: string[];
  current?: string;
  formal?: string;
  versions: string[];
}

function matches(rule: SourceRule, file: KnowledgeFile) {
  const { directory, tags, types } = rule;
  if (!directory && !tags && !types) return false;
  if (directory && !file.directories.some(path =>
    directory.subtree ? path.includes(directory.id) : path.at(-1) === directory.id)) return false;
  if (types && !types.includes(file.type)) return false;
  if (!tags) return true;
  const has = (id: string) => file.tags.includes(id);
  return tags.ids.length > 0 && (tags.match === 'all' ? tags.ids.every(has) : tags.ids.some(has));
}

export interface Membership {
  fileId: string;
  name?: string;
  versionId: string;
  sources: ({ ruleId: string; revision: number } | { explicit: true })[];
}

/** 受信宿主传入同一租户的完整文件快照，每个 ID 包含全部目录和标签。 */
export function computeMembership(base: KnowledgeBase, files: KnowledgeFile[]): Membership[] {
  const members = new Map<string, Membership>();
  const { policy } = base;
  for (const file of files) {
    const { fileId } = file;
    if (members.has(fileId) || file.origin !== 'file' || base.exclude.includes(fileId)) continue;
    const versionId = typeof policy === 'string' ? file[policy] : policy.fixed[fileId];
    if (!versionId || !file.versions.includes(versionId)) continue;
    const sources: Membership['sources'] = base.rules.filter(rule => matches(rule, file))
      .map(rule => ({ ruleId: rule.id, revision: rule.revision }));
    if (base.include.includes(fileId)) sources.push({ explicit: true });
    if (sources.length) members.set(fileId, { fileId, versionId, sources, ...(file.name && { name: file.name }) });
  }
  return [...members.values()];
}

export function createKnowledgeDirectory(
  snapshot: () => { files: KnowledgeFile[] | undefined; bases: KnowledgeBase[] },
  access: {
    managesBase?(sub: string, id: string): boolean;
    readsMetadata?(sub: string, fileId: string, versionId: string): boolean;
    allowsBase(sub: string, assistantId: string, id: string): boolean;
    allowsVersion(sub: string, assistantId: string, fileId: string, versionId: string): boolean;
  },
) {
  return {
    list(sub: string, assistantId: string) {
      return snapshot().bases.filter(base => access.allowsBase(sub, assistantId, base.id) === true)
        .map(({ id, name }) => ({ id, name }));
    },
    resolve(sub: string, assistantId: string, ids: string[]) {
      if (!ids.length || new Set(ids).size !== ids.length) return;
      const { files, bases } = snapshot();
      if (!files) return;
      const versions = new Map<string, { fileId: string; versionId: string }>();
      for (const id of ids) {
        const base = bases.find(item => item.id === id);
        if (!base || access.allowsBase(sub, assistantId, id) !== true) return;
        for (const { fileId, versionId } of computeMembership(base, files)) {
          if (access.allowsVersion(sub, assistantId, fileId, versionId) === true) {
            versions.set(JSON.stringify([fileId, versionId]), { fileId, versionId });
          }
        }
      }
      return [...versions.values()];
    },
    members(user: { sub: string; permissions: readonly string[] }, id: string) {
      if (!user.sub || !user.permissions.includes('AiAdmin.Access') ||
          !user.permissions.includes('AiAdmin.Knowledge.Manage') || access.managesBase?.(user.sub, id) !== true) return;
      const { files, bases } = snapshot();
      if (!files) return;
      const base = bases.find(item => item.id === id);
      if (base) return computeMembership(base, files).filter(({ fileId, versionId }) =>
        access.readsMetadata?.(user.sub, fileId, versionId) === true);
    },
  };
}
