import { defineConfig } from '@vben/vite-config';

export default defineConfig(async () => {
  return {
    application: {
      // Nitro mock 端口，必须与下方代理 target 保持一致
      nitroMockOptions: {
        port: 5321,
      },
    },
    vite: {
      server: {
        // 端口被占用时直接失败，避免 mock 静默跳过或端口错配
        strictPort: true,
        proxy: {
          '/api': {
            changeOrigin: true,
            rewrite: (path) => path.replace(/^\/api/, ''),
            // mock 代理目标地址
            target: 'http://localhost:5321/api',
            ws: true,
          },
        },
      },
    },
  };
});
