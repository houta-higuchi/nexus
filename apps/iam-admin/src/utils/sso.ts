/**
 * SSO 跳转辅助：登录地址构造、回跳 token 消费。
 * 契约见 docs/modules/frontend/features/sso-login/。
 */
const DEFAULT_SSO_LOGIN_URL = 'http://localhost:5668/login';

let ssoBootstrapping = false;

/**
 * 标记当前是否处于 SSO 回跳后的登录态初始化阶段。
 * 该阶段请求返回 401 时由 bootstrap 统一处理跳转，避免重复重定向。
 */
export function setSsoBootstrapping(value: boolean) {
  ssoBootstrapping = value;
}

/** 是否处于 SSO 回跳初始化阶段 */
export function isSsoBootstrapping() {
  return ssoBootstrapping;
}

function getSsoLoginUrl(): URL {
  const configured = import.meta.env.VITE_SSO_LOGIN_URL as string | undefined;
  return new URL(configured || DEFAULT_SSO_LOGIN_URL, window.location.origin);
}

/**
 * 构造 SSO 登录页地址。
 * @param redirectUri 登录成功后的回跳地址（绝对地址，可包含 hash）
 * @param options.error 是否携带 sso_error，供登录页提示重新登录
 */
export function createSsoLoginUrl(
  redirectUri: string,
  options: { error?: boolean } = {},
): string {
  const url = getSsoLoginUrl();
  url.searchParams.set('redirect_uri', redirectUri);
  if (options.error) {
    url.searchParams.set('sso_error', '1');
  }
  return url.href;
}

/** 将应用内地址（含 hash 路由）转换为绝对地址 */
export function toAbsoluteUrl(href: string): string {
  return new URL(href, window.location.origin).href;
}

/**
 * 从当前地址读取 sso_token，并立即从地址栏移除（不新增历史记录）。
 * @returns 存在时返回 token，否则返回 null
 */
export function consumeSsoToken(): null | string {
  const url = new URL(window.location.href);
  const token = url.searchParams.get('sso_token');
  if (!token) {
    return null;
  }
  url.searchParams.delete('sso_token');
  window.history.replaceState(
    window.history.state,
    '',
    `${url.pathname}${url.search}${url.hash}`,
  );
  return token;
}
