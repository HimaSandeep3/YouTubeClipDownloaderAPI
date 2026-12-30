import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

export default defineConfig({
  plugins: [react()],
  // The API only accepts the website from this address
  server: { port: 5173, strictPort: true },
})
