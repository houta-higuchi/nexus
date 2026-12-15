import vue from '@vitejs/plugin-vue';
import { defineConfig, loadEnv } from 'vite';

const DEFAULT_IAM_BACKEND_URL = 'http://localhost:5000';

export default defineConfig(({ mode }) => {
  // 第三个参数为空字符串：读取包含非 VITE_ 前缀的变量（这些变量不会暴露给浏览器）
  const env = loadEnv(mode, process.cwd(), '');
  const iamBackendUrl = env.IAM_BACKEND_URL || DEFAULT_IAM_BACKEND_URL;

  return {
    plugins: [vue()],
    server: {
      port: 5668,
      strictPort: true,
      proxy: {
        '/api': {
          changeOrigin: true,
          target: iamBackendUrl,
        },
      },
    },
  };
});
