import type { UserInfo } from '@vben/types';

import { useAccessStore } from '@vben/stores';

import { fetchOAuthUserInfo } from '#/utils/oauth';

/**
 * 获取当前登录用户信息（OIDC userinfo 端点，Bearer access token）。
 * 回调阶段用户信息优先从 id_token claims 映射，刷新/回退时使用该接口。
 */
export async function getUserInfoApi() {
  const accessStore = useAccessStore();
  const accessToken = accessStore.accessToken;
  if (!accessToken) {
    throw new Error('missing access token');
  }
  const userInfo: UserInfo = await fetchOAuthUserInfo(accessToken);
  return userInfo;
}
