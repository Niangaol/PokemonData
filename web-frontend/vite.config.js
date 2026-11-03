import vue from '@vitejs/plugin-vue'
import { defineConfig } from 'vite'

const BACKEND = process.env.POKEMON_API || 'http://127.0.0.1:5000'
const proxy = {
  '/api': { target: BACKEND, changeOrigin: true },
  '/img': { target: BACKEND, changeOrigin: true },
  '/assets/images': { target: BACKEND, changeOrigin: true },
}

// https://vite.dev/config/
export default defineConfig({
  plugins: [vue()],
  server: {
    host: '127.0.0.1',
    port: 5173,
    proxy,
  },
  preview: {
    host: '127.0.0.1',
    port: 5173,
    proxy,
  },
  build: {
    // 单进程部署：ASP.NET Core 直接托管 wwwroot；开发时仍走 Vite proxy
    outDir: '../src/PokemonDex.Web/wwwroot',
    emptyOutDir: false,
  },
})
