import react from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    // Forward API calls to the backend (Docker Compose or `dotnet run`, both on port 5080),
    // so the browser sees a single origin and no CORS setup is needed in development.
    // 127.0.0.1, not localhost: on Windows localhost resolves to ::1 first, and Compose
    // publishes the API on IPv4 only (DECISIONS.md Decision 14).
    proxy: {
      '/api': 'http://127.0.0.1:5080',
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    restoreMocks: true,
    unstubEnvs: true,
    unstubGlobals: true,
  },
})
