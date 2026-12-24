import react from '@vitejs/plugin-react';
import { defineConfig } from 'vite';

// While developing, the API runs in Docker on port 8080.
export default defineConfig({
  plugins: [react()],
  server: { proxy: { '/api': 'http://localhost:8080' } },
});
