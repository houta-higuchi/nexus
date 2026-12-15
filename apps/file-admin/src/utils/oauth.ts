/**
 * OAuth2/OIDC 授权码 + PKCE(S256) + state + nonce 认证辅助。
 * 负责生成授权请求、回调消费、令牌交换、id_token claims 校验与 401 重新认证。
 */
import type { UserInfo } from '@vben/types';

import { preferences } from '@vben/preferences';
import { resetAllStores, useAccessStore, useUserStore } from '@vben/stores';

const PENDING_STORAGE_KEY = 'nexus:file-admin:oauth-pending';
const REAUTH_MARKER_KEY = 'nexus:file-admin:oauth-reauth-at';
const PENDING_MAX_AGE_MS = 10 * 60 * 1000;
const REAUTH_LOOP_WINDOW_MS = 10 * 1000;
const CLOCK_SKEW_SECONDS = 60;

const DEFAULT_ISSUER = 'http://localhost:5000';
const DEFAULT_CLIENT_ID = 'file-admin';
const DEFAULT_REDIRECT_URI = 'http://localhost:5667/';
const DEFAULT_SSO_LOGIN_URL = 'http://localhost:5668/login';

interface PendingAuthorization {
  codeVerifier: string;
  createdAt: number;
  nonce: string;
  redirectUri: string;
  returnTo: string;
  state: string;
}

interface OAuthTokenResponse {
  access_token?: string;
  expires_in?: number;
  id_token?: string;
  scope?: string;
  token_type?: string;
}

interface IdTokenClaims {
  [key: string]: unknown;
  at_hash?: unknown;
  aud?: unknown;
  exp?: unknown;
  iat?: unknown;
  iss?: unknown;
  name?: unknown;
  nonce?: unknown;
  preferred_username?: unknown;
  sub?: unknown;
  token_use?: unknown;
}

interface OAuthUserInfoResponse {
  displayName?: unknown;
  enabled?: unknown;
  sub?: unknown;
  username?: unknown;
}

export type AuthorizationCallbackResult =
  | { status: 'failed' }
  | { status: 'none' }
  | { returnTo: string; status: 'success' };

let ssoBootstrapping = false;
let handlingUnauthorized = false;

/**
 * 标记当前是否处于 OAuth 回调初始化阶段。
 * 该阶段并发的 401 由回调流程统一跳转，避免重复发起授权。
 */
export function setSsoBootstrapping(value: boolean) {
  ssoBootstrapping = value;
}

/** 是否处于 OAuth 回调初始化阶段 */
export function isSsoBootstrapping() {
  return ssoBootstrapping;
}

function getIssuer(): string {
  const configured = import.meta.env.VITE_IAM_ISSUER as string | undefined;
  return (configured || DEFAULT_ISSUER).replace(/\/+$/, '');
}

function getClientId(): string {
  const configured = import.meta.env.VITE_IAM_CLIENT_ID as string | undefined;
  return configured || DEFAULT_CLIENT_ID;
}

function getRedirectUri(): string {
  const configured = import.meta.env.VITE_IAM_REDIRECT_URI as
    | string
    | undefined;
  return configured || DEFAULT_REDIRECT_URI;
}

function getSsoLoginUrl(): URL {
  const configured = import.meta.env.VITE_SSO_LOGIN_URL as string | undefined;
  return new URL(configured || DEFAULT_SSO_LOGIN_URL, window.location.origin);
}

function base64UrlEncode(bytes: Uint8Array): string {
  let binary = '';
  for (const byte of bytes) {
    binary += String.fromCharCode(byte);
  }
  return btoa(binary)
    .replace(/\+/g, '-')
    .replace(/\//g, '_')
    .replace(/=+$/g, '');
}

function base64UrlDecode(value: string): Uint8Array {
  const normalized = value.replace(/-/g, '+').replace(/_/g, '/');
  const padding = '='.repeat((4 - (normalized.length % 4)) % 4);
  const binary = atob(normalized + padding);
  const bytes = new Uint8Array(binary.length);
  for (let index = 0; index < binary.length; index += 1) {
    bytes[index] = binary.charCodeAt(index);
  }
  return bytes;
}

function base64UrlToUtf8(value: string): string {
  return new TextDecoder().decode(base64UrlDecode(value));
}

function randomBase64Url(byteLength: number): string {
  const bytes = new Uint8Array(byteLength);
  crypto.getRandomValues(bytes);
  return base64UrlEncode(bytes);
}

async function sha256(bytes: Uint8Array): Promise<Uint8Array> {
  const input = new Uint8Array(bytes);
  const digest = await crypto.subtle.digest('SHA-256', input);
  return new Uint8Array(digest);
}

async function createCodeChallenge(verifier: string): Promise<string> {
  const digest = await sha256(new TextEncoder().encode(verifier));
  return base64UrlEncode(digest);
}

async function computeAtHash(accessToken: string): Promise<string> {
  const digest = await sha256(new TextEncoder().encode(accessToken));
  return base64UrlEncode(digest.slice(0, 16));
}

/**
 * 仅接受站内路径：以 `/` 开头且不以 `//` 开头、不含 scheme 或反斜杠。
 */
export function sanitizeReturnTo(returnTo: unknown): string | undefined {
  if (typeof returnTo !== 'string') {
    return undefined;
  }
  const value = returnTo.trim();
  if (!value.startsWith('/') || value.startsWith('//')) {
    return undefined;
  }
  if (value.includes('\\') || value.includes('://')) {
    return undefined;
  }
  try {
    const resolved = new URL(value, window.location.origin);
    if (resolved.origin !== window.location.origin) {
      return undefined;
    }
  } catch {
    return undefined;
  }
  return value;
}

function readPending(): null | PendingAuthorization {
  try {
    const raw = sessionStorage.getItem(PENDING_STORAGE_KEY);
    if (!raw) {
      return null;
    }
    const parsed = JSON.parse(raw) as Partial<PendingAuthorization> | null;
    if (
      !parsed ||
      typeof parsed.state !== 'string' ||
      typeof parsed.nonce !== 'string' ||
      typeof parsed.codeVerifier !== 'string' ||
      typeof parsed.redirectUri !== 'string' ||
      typeof parsed.returnTo !== 'string' ||
      typeof parsed.createdAt !== 'number'
    ) {
      return null;
    }
    return parsed as PendingAuthorization;
  } catch {
    return null;
  }
}

function consumeAuthorizationParams(): {
  code: null | string;
  state: null | string;
} {
  const url = new URL(window.location.href);
  const code = url.searchParams.get('code');
  const state = url.searchParams.get('state');
  if (code !== null || state !== null) {
    url.searchParams.delete('code');
    url.searchParams.delete('state');
    const cleanUrl = `${url.pathname}${url.search}${url.hash}`;
    window.history.replaceState(window.history.state, '', cleanUrl);
  }
  return { code, state };
}

/**
 * 生成并持久化一次授权请求（state/nonce/PKCE S256），返回授权端点地址。
 */
export async function beginAuthorization(returnTo?: string): Promise<string> {
  const state = randomBase64Url(32);
  const nonce = randomBase64Url(32);
  const codeVerifier = randomBase64Url(48);
  const codeChallenge = await createCodeChallenge(codeVerifier);
  const redirectUri = getRedirectUri();
  const pending: PendingAuthorization = {
    codeVerifier,
    createdAt: Date.now(),
    nonce,
    redirectUri,
    returnTo: sanitizeReturnTo(returnTo) ?? '',
    state,
  };
  sessionStorage.setItem(PENDING_STORAGE_KEY, JSON.stringify(pending));

  const authorizeUrl = new URL(`${getIssuer()}/api/oauth/authorize`);
  authorizeUrl.searchParams.set('response_type', 'code');
  authorizeUrl.searchParams.set('client_id', getClientId());
  authorizeUrl.searchParams.set('redirect_uri', redirectUri);
  authorizeUrl.searchParams.set('state', state);
  authorizeUrl.searchParams.set('nonce', nonce);
  authorizeUrl.searchParams.set('code_challenge', codeChallenge);
  authorizeUrl.searchParams.set('code_challenge_method', 'S256');
  authorizeUrl.searchParams.set('scope', 'openid profile');
  // 与后端/文档约定一致，空格使用 %20 编码（URLSearchParams 默认输出 +）
  const search = authorizeUrl.searchParams
    .toString()
    .replace('scope=openid+profile', 'scope=openid%20profile');
  authorizeUrl.search = `?${search}`;
  return authorizeUrl.href;
}

async function exchangeAuthorizationCode(
  code: string,
  pending: PendingAuthorization,
): Promise<OAuthTokenResponse> {
  const body = new URLSearchParams();
  body.set('grant_type', 'authorization_code');
  body.set('code', code);
  body.set('redirect_uri', pending.redirectUri);
  body.set('client_id', getClientId());
  body.set('code_verifier', pending.codeVerifier);

  // 使用原生 fetch，不经 Vben 请求拦截器，不触发 401 重定向逻辑
  const response = await fetch('/api/oauth/token', {
    body: body.toString(),
    headers: {
      'Content-Type': 'application/x-www-form-urlencoded',
    },
    method: 'POST',
  });
  if (!response.ok) {
    throw new Error(`token exchange failed with status ${response.status}`);
  }
  const payload = (await response.json()) as OAuthTokenResponse | null;
  if (
    !payload ||
    typeof payload.access_token !== 'string' ||
    payload.access_token.length === 0 ||
    typeof payload.id_token !== 'string' ||
    payload.id_token.length === 0
  ) {
    throw new Error('invalid token response');
  }
  return payload;
}

function decodeIdTokenPayload(idToken: string): IdTokenClaims {
  const segments = idToken.split('.');
  const payloadSegment = segments[1];
  if (segments.length !== 3 || !payloadSegment) {
    throw new Error('invalid id_token structure');
  }
  let parsed: unknown;
  try {
    parsed = JSON.parse(base64UrlToUtf8(payloadSegment));
  } catch {
    throw new Error('invalid id_token payload');
  }
  if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
    throw new Error('invalid id_token payload');
  }
  return parsed as IdTokenClaims;
}

async function validateIdToken(
  idToken: string,
  accessToken: string,
  expectedNonce: string,
): Promise<IdTokenClaims> {
  const claims = decodeIdTokenPayload(idToken);
  if (claims.iss !== getIssuer()) {
    throw new Error('id_token iss mismatch');
  }
  if (claims.aud !== getClientId()) {
    throw new Error('id_token aud mismatch');
  }
  if (claims.token_use !== 'id') {
    throw new Error('id_token token_use mismatch');
  }
  if (claims.nonce !== expectedNonce) {
    throw new Error('id_token nonce mismatch');
  }
  const nowSeconds = Math.floor(Date.now() / 1000);
  const exp = claims.exp;
  const iat = claims.iat;
  if (typeof exp !== 'number' || !Number.isFinite(exp) || exp <= nowSeconds) {
    throw new Error('id_token exp invalid');
  }
  if (
    typeof iat !== 'number' ||
    !Number.isFinite(iat) ||
    iat > nowSeconds + CLOCK_SKEW_SECONDS ||
    iat >= exp
  ) {
    throw new Error('id_token iat invalid');
  }
  const expectedAtHash = await computeAtHash(accessToken);
  if (claims.at_hash !== expectedAtHash) {
    throw new Error('id_token at_hash mismatch');
  }
  return claims;
}

function createUserInfo(
  sub: string,
  username: string,
  displayName: string,
): UserInfo {
  return {
    avatar: '',
    desc: '',
    homePath: preferences.app.defaultHomePath,
    realName: displayName,
    roles: [],
    token: '',
    userId: sub,
    username,
  };
}

function mapIdTokenToUserInfo(claims: IdTokenClaims): UserInfo {
  const sub = typeof claims.sub === 'string' ? claims.sub : '';
  const username =
    typeof claims.preferred_username === 'string'
      ? claims.preferred_username
      : '';
  if (!sub || !username) {
    throw new Error('id_token missing identity claims');
  }
  const realName = typeof claims.name === 'string' ? claims.name : username;
  return createUserInfo(sub, username, realName);
}

/** 通过 OIDC userinfo 端点获取当前用户身份（Bearer access token）。 */
export async function fetchOAuthUserInfo(
  accessToken: string,
): Promise<UserInfo> {
  const response = await fetch('/api/oauth/userinfo', {
    headers: {
      Accept: 'application/json',
      Authorization: `Bearer ${accessToken}`,
    },
    method: 'GET',
  });
  if (!response.ok) {
    throw new Error(`userinfo request failed with status ${response.status}`);
  }
  const payload = (await response.json()) as OAuthUserInfoResponse | null;
  if (!payload) {
    throw new Error('invalid userinfo response');
  }
  const sub = typeof payload.sub === 'string' ? payload.sub : '';
  const username = typeof payload.username === 'string' ? payload.username : '';
  if (!sub || !username) {
    throw new Error('invalid userinfo response');
  }
  const displayName =
    typeof payload.displayName === 'string' && payload.displayName
      ? payload.displayName
      : username;
  return createUserInfo(sub, username, displayName);
}

/** 清理 pending 授权与 401 重授权标记。 */
export function clearAuthorizationState(): void {
  sessionStorage.removeItem(PENDING_STORAGE_KEY);
  sessionStorage.removeItem(REAUTH_MARKER_KEY);
}

/** 当前站内路由路径（hash 路由取 hash 内路径，其余取 pathname+search）。 */
export function getCurrentInternalPath(): string {
  const { hash } = window.location;
  if (hash.startsWith('#/')) {
    return hash.slice(1);
  }
  const path = `${window.location.pathname}${window.location.search}`;
  return path.startsWith('/') ? path : '/';
}

/**
 * 启动新授权并整页跳转到 SSO 登录页，可选附带可读错误标记。
 */
export async function redirectToSsoLogin(
  options: { error?: string; returnTo?: string } = {},
): Promise<void> {
  let loginUrl: URL;
  try {
    const authorizeUrl = await beginAuthorization(options.returnTo);
    loginUrl = getSsoLoginUrl();
    if (options.error) {
      loginUrl.searchParams.set('error', options.error);
    }
    loginUrl.searchParams.set('return_to', authorizeUrl);
  } catch (error) {
    console.error('[oauth] failed to build SSO login URL', error);
    loginUrl = getSsoLoginUrl();
    if (options.error) {
      loginUrl.searchParams.set('error', options.error);
    }
  }
  window.location.replace(loginUrl.href);
}

/**
 * 创建/安装路由前调用：若 URL 含 code/state 则立即从地址栏移除，
 * 校验 pending state/过期/redirect_uri，交换令牌并校验 id_token claims。
 */
export async function handleAuthorizationCallback(): Promise<AuthorizationCallbackResult> {
  const params = consumeAuthorizationParams();
  if (params.code === null && params.state === null) {
    return { status: 'none' };
  }

  setSsoBootstrapping(true);
  const pending = readPending();
  try {
    if (!params.code || !params.state) {
      throw new Error('missing code or state');
    }
    if (!pending) {
      throw new Error('missing pending authorization');
    }
    if (pending.state !== params.state) {
      throw new Error('state mismatch');
    }
    if (Date.now() - pending.createdAt > PENDING_MAX_AGE_MS) {
      throw new Error('authorization request expired');
    }
    if (pending.redirectUri !== getRedirectUri()) {
      throw new Error('redirect_uri mismatch');
    }

    const tokenResponse = await exchangeAuthorizationCode(
      params.code,
      pending,
    );
    const accessToken = tokenResponse.access_token as string;
    const claims = await validateIdToken(
      tokenResponse.id_token as string,
      accessToken,
      pending.nonce,
    );
    const userInfo = mapIdTokenToUserInfo(claims);

    const accessStore = useAccessStore();
    const userStore = useUserStore();
    accessStore.setAccessToken(accessToken);
    accessStore.setAccessCodes([]);
    userStore.setUserInfo(userInfo);
    sessionStorage.removeItem(PENDING_STORAGE_KEY);
    setSsoBootstrapping(false);

    return {
      returnTo:
        sanitizeReturnTo(pending.returnTo) ?? preferences.app.defaultHomePath,
      status: 'success',
    };
  } catch (error) {
    // 不输出令牌或授权码本身
    console.error('[oauth] authorization callback failed', error);
    clearAuthorizationState();
    resetAllStores();
    const returnTo = pending
      ? sanitizeReturnTo(pending.returnTo)
      : undefined;
    await redirectToSsoLogin({ error: 'oauth_failed', returnTo });
    return { status: 'failed' };
  }
}

/**
 * 401 处理：清理本地令牌/用户信息但不删除 SSO 会话。
 * 若 SSO 会话仍有效则重新授权自动续期；10 秒内再次 401 直接回 SSO 登录页防循环。
 */
export async function handleUnauthorized(): Promise<void> {
  const accessStore = useAccessStore();
  const userStore = useUserStore();
  accessStore.setAccessToken(null);
  accessStore.setAccessCodes([]);
  accessStore.setAccessMenus([]);
  accessStore.setAccessRoutes([]);
  accessStore.setIsAccessChecked(false);
  accessStore.setLoginExpired(false);
  userStore.setUserInfo(null);
  sessionStorage.removeItem(PENDING_STORAGE_KEY);

  if (isSsoBootstrapping() || handlingUnauthorized) {
    return;
  }
  handlingUnauthorized = true;

  try {
    const now = Date.now();
    const rawLast = sessionStorage.getItem(REAUTH_MARKER_KEY);
    const last = Number(rawLast ?? '0');
    const currentPath = getCurrentInternalPath();
    if (Number.isFinite(last) && last > 0 && now - last < REAUTH_LOOP_WINDOW_MS) {
      await redirectToSsoLogin({
        error: 'session_expired',
        returnTo: currentPath,
      });
      return;
    }

    sessionStorage.setItem(REAUTH_MARKER_KEY, String(now));
    const authorizeUrl = await beginAuthorization(currentPath);
    window.location.replace(authorizeUrl);
  } catch (error) {
    console.error('[oauth] re-authentication failed', error);
    handlingUnauthorized = false;
    await redirectToSsoLogin({ error: 'oauth_failed' });
  }
}
