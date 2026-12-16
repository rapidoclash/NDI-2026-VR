// In development, the site is served by Vite and the API / MCP by the server (`npm run dev:server`).
import { defineConfig } from 'vite';

const server = `http://localhost:${process.env.PORT ?? 3000}`;

export default defineConfig({
  server: {
    proxy: {
      // ws: the voice guide's WebSocket (/api/visits/:code/voice).
      '/api': { target: server, ws: true },
      '/mcp': server,
    },
  },
  build: {
    rollupOptions: {
      // The museum, the public statistics page (/stats) and the legal pages.
      input: {
        main: 'index.html',
        stats: 'stats.html',
        mentions: 'mentions-legales.html',
        confidentialite: 'confidentialite.html',
        // Knowledge base admin (/admin, protected by ADMIN_TOKEN on the API side).
        admin: 'admin.html',
        // Test page of the voice guide (/voice-test), standing in for the headset.
        voiceTest: 'voice-test.html',
      },
    },
  },
});
