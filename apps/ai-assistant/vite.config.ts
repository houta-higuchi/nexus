import vue from '@vitejs/plugin-vue';
import { defineConfig } from 'vite';

const demo = { target: 'http://127.0.0.1:3001', changeOrigin: false };

export default defineConfig({
  plugins: [vue()],
  server: {
    host: '127.0.0.1', port: 5669, strictPort: true,
    proxy: { '/api': demo, '/bff': demo },
  },
});
