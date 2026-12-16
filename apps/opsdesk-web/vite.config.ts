import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

const appDir = fileURLToPath(new URL('.', import.meta.url));

// 开发：Vite 把 /api 与 /health 代理到本机 OpsDesk.Api（默认 18090）；
// 生产构建：静态文件输出到 src/OpsDesk.Api/wwwroot/app，由 API 同源托管在 /app/。
export default defineConfig({
  plugins: [react()],
  base: '/app/',
  server: {
    port: 5174,
    strictPort: true,
    proxy: {
      '/api': {
        target: 'http://127.0.0.1:18090',
        changeOrigin: true,
      },
      '/health': {
        target: 'http://127.0.0.1:18090',
        changeOrigin: true,
      },
    },
  },
  build: {
    outDir: resolve(appDir, '../../src/OpsDesk.Api/wwwroot/app'),
    emptyOutDir: true,
    sourcemap: false,
  },
});
