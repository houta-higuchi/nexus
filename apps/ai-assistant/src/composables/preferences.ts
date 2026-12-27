// 仅保存显示偏好。受限浏览器禁用存储时，仍可按本次授权使用助手。
export function preference(key: string) {
  try { return localStorage.getItem('nexus.assistant.' + key); }
  catch { return null; }
}

export function remember(key: string, value: string) {
  try { localStorage.setItem('nexus.assistant.' + key, value); }
  catch { /* 仅在当前页面生效 */ }
}

export const themes = ['浅色', '深色', '跟随系统'];
