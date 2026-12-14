import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// 固定 5173 端口，与 API 的 Cors:AllowedOrigins 配置保持一致。
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    strictPort: true,
  },
});
