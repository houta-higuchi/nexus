import { fileResponse, type FileItem } from './index';

export type PreviewTarget = Pick<FileItem, 'fileId' | 'fileName' | 'version' | 'versionId'>;

const reasons: Record<string, string> = {
  'Nexus.File:FileMissing': '文件或版本已不存在',
  'Nexus.File:PreviewDisabled': '未启用文件预览',
  'Nexus.File:PreviewFailed': '预览服务不可用或文件转换失败',
  'Nexus.File:PreviewTimeout': '预览服务响应超时',
  'Nexus.File:PreviewTooLarge': '文件过大，无法预览',
  'Nexus.File:PreviewUnsupported': '暂不支持此文件格式',
};

function versionUrl(target: PreviewTarget) {
  return '/api/file/files/' + encodeURIComponent(target.fileId) + '/versions/' + encodeURIComponent(target.versionId);
}

export function thumbnailUrl(target: PreviewTarget, large: boolean) {
  return versionUrl(target) + '/thumbnail?size=' + (large ? 'medium' : 'small');
}

export async function getPreview(target: PreviewTarget, signal: AbortSignal) {
  const response = await fileResponse(versionUrl(target) + '/preview', { signal });
  if (!response.ok) {
    const data = await response.json().catch(() => null);
    const reason = response.status === 504 ? reasons['Nexus.File:PreviewTimeout'] : reasons[data?.error?.code];
    throw new Error(reason || '暂时无法读取预览');
  }
  const data = await response.blob();
  if (!['image/png', 'image/jpeg', 'application/pdf'].includes(data.type)) {
    throw new Error('无法显示预览内容');
  }
  return data;
}
