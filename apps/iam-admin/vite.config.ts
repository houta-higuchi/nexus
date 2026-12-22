import { defineConfig } from '@vben/vite-config';

export default defineConfig(async () => ({
  vite: {
    // 布局与应用必须使用相同的路由注入键。
    resolve: { dedupe: ['vue', 'vue-router', 'pinia'] },
    server: { strictPort: true },
  },
}));
