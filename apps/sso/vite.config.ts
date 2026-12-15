import vue from '@vitejs/plugin-vue';
import { defineConfig, loadEnv } from 'vite';

import { ssoMockPlugin } from './dev/sso-mock';

const DEFAULT_WHITELIST = [
  'http://localhost:5666',
  'http://localhost:5667',
  'http://127.0.0.1:5666',
  'http://127.0.0.1:5667',
];

export default defineConfig(({ mode }) => {
  // 第三个参数为空字符串：读取包含非 VITE_ 前缀的变量（这些变量不会暴露给浏览器）
  const env = loadEnv(mode, process.cwd(), '');
  const redirectWhitelist = (env.SSO_REDIRECT_WHITELIST ?? '')
    .split(',')
    .map((origin) => origin.trim())
    .filter(Boolean);

  return {
    plugins: [
      vue(),
      ssoMockPlugin({
        // 开发期签名密钥，必须与各 admin 的 Vben backend-mock 保持一致
        jwtSecret: env.SSO_JWT_SECRET || 'access_token_secret',
        redirectWhitelist:
          redirectWhitelist.length > 0 ? redirectWhitelist : DEFAULT_WHITELIST,
      }),
    ],
    server: {
      port: 5668,
      strictPort: true,
    },
  };
});
