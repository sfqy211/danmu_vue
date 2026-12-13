import { defineConfig, loadEnv, type ProxyOptions } from 'vite'
import vue from '@vitejs/plugin-vue'

// 仅在本地为主播静态图提供同源地址，避免 CDN 未开放 localhost 的 Canvas 像素读取。
function imageProxy(mode: string): Record<string, ProxyOptions> {
  const target = loadEnv(mode, '.', 'VITE_COS_BASE_URL').VITE_COS_BASE_URL?.replace(/\/+$/, '')
  if (!target || !/^https?:\/\//i.test(target)) return {}
  return {
    '^/vup-(cover|avatar|bg)/[0-9]+\\.(png|webp)$': {
      target,
      changeOrigin: true,
      bypass(request) {
        if (request.method !== 'GET' && request.method !== 'HEAD') return false
        for (const header of ['cookie', 'authorization', 'origin', 'referer']) delete request.headers[header]
      },
    },
  }
}

export default defineConfig(({ mode }) => ({
  plugins: [vue()],
  server: {
    port: 5200,
    host: true,
    proxy: {
      ...imageProxy(mode),
      '/api': {
        target: 'http://localhost:3001',
        changeOrigin: true,
      },
      '/data': {
        target: 'http://localhost:3001',
        changeOrigin: true,
      }
    }
  },
  build: {
    rollupOptions: {
      output: {
        manualChunks: {
          'echarts': ['echarts'],
          'element-plus': ['element-plus'],
        }
      }
    }
  }
}))
