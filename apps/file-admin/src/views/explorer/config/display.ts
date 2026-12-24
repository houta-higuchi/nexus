import { File, FileImage, FileSpreadsheet, FileText, Files, Clock3, Inbox } from 'lucide-vue-next';

export const tabs = ['基本信息', '所属目录', '历史版本', '操作记录'] as const;

export const operations: Record<string, string> = {
  Created: '创建文件', Copied: '创建副本', Renamed: '重命名', Appended: '追加版本',
  VersionRestored: '恢复历史版本', TagAdded: '添加标签', TagRemoved: '移除标签',
  Linked: '手动关联', Unlinked: '移除关联', Archived: '自动归档', Unarchived: '解除归档',
  Deleted: '移入回收站', Restored: '从回收站恢复', Purged: '永久删除',
};

export const shortcuts = [
  { key: 'all', title: '全部文件', icon: Files },
  { key: 'recent', title: '最近上传', icon: Clock3 },
  { key: 'unfiled', title: '未归档文件', icon: Inbox },
] as const;

export function fileIcon(extension: string) {
  const ext = extension.toLowerCase();
  if (ext === '.pdf') return { color: '#e65c50', icon: FileText };
  if (/^\.(png|webp|gif|jpe?g)$/.test(ext)) return { color: '#916adb', icon: FileImage, thumbnail: true };
  if (/^\.(xlsx?|csv)$/.test(ext)) return { color: '#1c9a6d', icon: FileSpreadsheet };
  return { color: '#3e80dd', icon: ext ? FileText : File };
}

export function sizeText(bytes: number) {
  if (bytes < 1024) return bytes + ' B';
  const index = Math.min(3, Math.floor(Math.log(bytes) / Math.log(1024)));
  return (bytes / 1024 ** index).toFixed(1) + ' ' + ['B', 'KiB', 'MiB', 'GiB'][index];
}

export function timeText(date: string) {
  return new Date(date).toLocaleString('sv-SE', { dateStyle: 'short', timeStyle: 'short' });
}
