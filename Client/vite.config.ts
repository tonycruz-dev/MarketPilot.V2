import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'
import type { ProxyOptions } from 'vite'

const apiTarget = process.env.MARKETPILOT_API_PROXY ?? 'http://127.0.0.1:5196'
const localApiProxy: ProxyOptions = {
  target: apiTarget,
  configure(proxy) {
    // Optional local-only auth bridge for browser verification; the token is never bundled into frontend assets.
    const token = process.env.MARKETPILOT_LOCAL_DEV_BEARER
    if (token) proxy.on('proxyReq', request => {
      // The public catalogue route must remain genuinely anonymous, even in a locally unlocked workspace.
      if (!request.path?.startsWith('/api/public/')) request.setHeader('Authorization', `Bearer ${token}`)
    })
  },
}

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    host: '127.0.0.1',
    port: Number(process.env.MARKETPILOT_WEB_PORT ?? 5175),
    strictPort: true,
    proxy: {
      '/api': localApiProxy,
      '/health/ready': localApiProxy,
      '/openapi': localApiProxy,
    },
  },
})
