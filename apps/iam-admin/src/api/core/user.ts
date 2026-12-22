import type { UserInfo } from '@vben/types';
import { createSsoLoginUrl } from '#/utils/sso';

export async function getUserInfoApi(): Promise<UserInfo & { permissions?: string[] }> {
  const response = await fetch('/bff/user', { cache: 'no-store' });
  if (response.status === 401) {
    window.location.replace(createSsoLoginUrl());
    return new Promise<never>(() => {});
  }
  if (response.status === 403) throw response;
  if (!response.ok) throw new Error('认证服务暂不可用');
  return response.json();
}
