import { defineConfig } from '@vben/vite-config';
import { loadEnv } from 'vite';

const DEFAULT_IAM_BACKEND_URL = 'http://localhost:5000';

// 关于页所需的精简应用元数据（避免 Vben 默认插件把 vendor 内 workspace 依赖写入产物）
const APP_METADATA = {
  authorEmail: null,
  authorName: 'Nexus',
  authorUrl: null,
  buildTime: new Date().toISOString(),
  dependencies: {},
  description: 'Nexus IAM 平台管理后台（Vben Admin v5 + Ant Design Vue）',
  devDependencies: {},
  homepage: '',
  license: 'MIT',
  repositoryUrl: '',
  version: '0.1.0',
};

export default defineConfig(async (config) => {
  const mode = config?.mode ?? 'production';
  // 第三个参数为空字符串：读取非 VITE_ 前缀的 IAM_BACKEND_URL（不会进入前端产物）
  const env = loadEnv(mode, process.cwd(), '');
  const iamBackendUrl = env.IAM_BACKEND_URL || DEFAULT_IAM_BACKEND_URL;

  return {
    application: {
      injectMetadata: false,
    },
    vite: {
      define: {
        __VBEN_ADMIN_METADATA__: JSON.stringify(APP_METADATA),
      },
      server: {
        port: 5666,
        // 端口被占用时直接失败
        strictPort: true,
        proxy: {
          '/api': {
            changeOrigin: true,
            // 直接转发到 IAM 后端，保留 /api 前缀不做重写
            target: iamBackendUrl,
            ws: true,
          },
        },
      },
    },
  };
});
