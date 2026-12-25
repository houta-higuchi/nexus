import { defineConfig } from 'vite';
import vue from '@vitejs/plugin-vue';

const api = { target: 'http://127.0.0.1:' + (process.env.AI_ADMIN_DEMO_PORT ?? '3002'), changeOrigin: false };
export default defineConfig({
  plugins: [vue()],
  resolve: { tsconfigPaths: true },
  server: {
    host: '127.0.0.1', port: 5670, strictPort: true,
    proxy: { '/api/ai-admin': api, '/bff': api },
  },
});
