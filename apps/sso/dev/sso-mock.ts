import type { IncomingMessage, ServerResponse } from 'node:http';

import type { Plugin } from 'vite';

import jwt from 'jsonwebtoken';

/**
 * 开发期 mock 登录接口：POST /api/sso/login
 *
 * - 仅注册在 Vite dev server 上（apply: 'serve'），生产构建不包含；
 * - 账号与 Vben backend-mock 内置账号一致；
 * - 服务端校验 redirect_uri origin 白名单，避免开放重定向；
 * - JWT claims 仅 username/iat/exp，secret 与 admin mock 一致。
 *
 * 契约见 docs/modules/frontend/features/sso-login/api-contract.yaml
 */

export interface SsoMockOptions {
  /** JWT 签名密钥（开发期约定，与 Vben backend-mock 相同） */
  jwtSecret: string;
  /** 允许回跳的 origin 列表（精确匹配） */
  redirectWhitelist: string[];
}

interface MockUser {
  password: string;
  realName: string;
  roles: string[];
  userId: string;
  username: string;
}

const MOCK_USERS: MockUser[] = [
  {
    password: '123456',
    realName: 'Vben',
    roles: ['super'],
    userId: '0',
    username: 'vben',
  },
  {
    password: '123456',
    realName: 'Admin',
    roles: ['admin'],
    userId: '1',
    username: 'admin',
  },
  {
    password: '123456',
    realName: 'Jack',
    roles: ['user'],
    userId: '2',
    username: 'jack',
  },
];

const MAX_BODY_BYTES = 10 * 1024;

function sendJson(
  res: ServerResponse,
  status: number,
  payload: Record<string, unknown>,
) {
  res.statusCode = status;
  res.setHeader('Content-Type', 'application/json; charset=utf-8');
  res.setHeader('Cache-Control', 'no-store');
  res.setHeader('X-Content-Type-Options', 'nosniff');
  res.end(JSON.stringify(payload));
}

function readJsonBody(req: IncomingMessage): Promise<unknown> {
  return new Promise((resolve, reject) => {
    const chunks: Buffer[] = [];
    let size = 0;

    req.on('data', (chunk: Buffer) => {
      size += chunk.length;
      if (size > MAX_BODY_BYTES) {
        reject(new Error('payload too large'));
        req.destroy();
        return;
      }
      chunks.push(chunk);
    });
    req.on('end', () => {
      try {
        const raw = Buffer.concat(chunks).toString('utf8');
        resolve(raw ? JSON.parse(raw) : {});
      } catch (error) {
        reject(error);
      }
    });
    req.on('error', reject);
  });
}

function isAllowedRedirect(redirectUri: string, whitelist: string[]): boolean {
  let url: URL;
  try {
    url = new URL(redirectUri);
  } catch {
    return false;
  }
  if (url.protocol !== 'http:' && url.protocol !== 'https:') {
    return false;
  }
  // 拒绝带 userinfo 的 URL（如 http://evil.com@localhost:5666）
  if (url.username || url.password) {
    return false;
  }
  return whitelist.includes(url.origin);
}

async function handleLogin(
  req: IncomingMessage,
  res: ServerResponse,
  options: SsoMockOptions,
) {
  if (req.method !== 'POST') {
    res.setHeader('Allow', 'POST');
    return sendJson(res, 405, { error: 'Method Not Allowed' });
  }

  let body: unknown;
  try {
    body = await readJsonBody(req);
  } catch {
    return sendJson(res, 400, { error: '请求体不是合法的 JSON' });
  }

  if (typeof body !== 'object' || body === null) {
    return sendJson(res, 400, { error: '请求参数缺失' });
  }
  const { password, redirect_uri, username } = body as Record<string, unknown>;
  if (
    typeof username !== 'string' ||
    typeof password !== 'string' ||
    typeof redirect_uri !== 'string' ||
    !username ||
    !password ||
    !redirect_uri
  ) {
    return sendJson(res, 400, { error: 'username、password、redirect_uri 均为必填项' });
  }

  const user = MOCK_USERS.find(
    (item) => item.username === username && item.password === password,
  );
  if (!user) {
    return sendJson(res, 401, { error: '用户名或密码错误' });
  }

  if (!isAllowedRedirect(redirect_uri, options.redirectWhitelist)) {
    return sendJson(res, 400, { error: '非法的 redirect_uri' });
  }

  const accessToken = jwt.sign(
    { username: user.username },
    options.jwtSecret,
    { expiresIn: '2h' },
  );

  // 使用 URL API 追加 token：兼容 hash 路由，并保留原有查询参数
  const redirectUrl = new URL(redirect_uri);
  redirectUrl.searchParams.set('sso_token', accessToken);

  return sendJson(res, 200, {
    accessToken,
    redirectUrl: redirectUrl.href,
    userInfo: {
      realName: user.realName,
      roles: user.roles,
      userId: user.userId,
      username: user.username,
    },
  });
}

export function ssoMockPlugin(options: SsoMockOptions): Plugin {
  return {
    apply: 'serve',
    configureServer(server) {
      server.middlewares.use((req, res, next) => {
        if (!req.url) {
          return next();
        }
        let pathname: string;
        try {
          pathname = new URL(req.url, 'http://localhost').pathname;
        } catch {
          return next();
        }
        if (pathname !== '/api/sso/login') {
          return next();
        }
        void handleLogin(req, res, options).catch(() => {
          if (!res.headersSent) {
            sendJson(res, 500, { error: '登录服务异常' });
          }
        });
      });
    },
    name: 'nexus:sso-mock',
  };
}
