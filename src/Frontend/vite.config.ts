import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    // Forward API calls to the backend (Docker Compose or `dotnet run`, both on port 5080),
    // so the browser sees a single origin and no CORS setup is needed in development.
    proxy: {
      '/api': 'http://localhost:5080',
    },
  },
})
