import { computed, ref, watch, type Ref } from 'vue'
import type { VupInfo } from '../api/danmaku'
import { stageImages } from '../constants/vups'

interface HslColor {
  h: number
  s: number
  l: number
}

interface ExtractedPalette {
  primary: HslColor
  secondary?: HslColor
  isLight: boolean
}

// 图片暂不可读时回退弹幕站品牌粉，不再保留任何写死的主播预设（已迁至 Admin 后台配置）。
const fallbackPalette: ExtractedPalette = {
  primary: { h: 343, s: 72, l: 78 },
  isLight: false,
}
const cache = new Map<string, { palette: ExtractedPalette; expires: number }>()
const sampleSize = 64

function clamp(v: number, min: number, max: number) {
  return Math.min(max, Math.max(min, v))
}

function rgbToHsl(r: number, g: number, b: number): HslColor {
  const rn = r / 255
  const gn = g / 255
  const bn = b / 255
  const max = Math.max(rn, gn, bn)
  const min = Math.min(rn, gn, bn)
  const delta = max - min
  const l = (max + min) / 2
  let h = 0
  let s = 0
  if (delta > 0.0001) {
    s = delta / (1 - Math.abs(2 * l - 1))
    if (max === rn) h = ((gn - bn) / delta + (gn < bn ? 6 : 0)) * 60
    else if (max === gn) h = ((bn - rn) / delta + 2) * 60
    else h = ((rn - gn) / delta + 4) * 60
  }
  return { h: Math.round(h) % 360, s: Math.round(s * 100), l: Math.round(l * 100) }
}

function hexToRgb(hex: string): [number, number, number] | null {
  const clean = hex.trim().replace(/^#/, '')
  if (clean.length === 3) {
    return [
      parseInt(clean[0] + clean[0], 16),
      parseInt(clean[1] + clean[1], 16),
      parseInt(clean[2] + clean[2], 16),
    ]
  }
  if (clean.length === 6) {
    return [
      parseInt(clean.slice(0, 2), 16),
      parseInt(clean.slice(2, 4), 16),
      parseInt(clean.slice(4, 6), 16),
    ]
  }
  return null
}

function hexToHsl(hex?: string): HslColor | null {
  if (!hex) return null
  const rgb = hexToRgb(hex)
  return rgb ? rgbToHsl(rgb[0], rgb[1], rgb[2]) : null
}

function relativeLuminance(r: number, g: number, b: number) {
  const lin = (c: number) => {
    const v = c / 255
    return v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4
  }
  return 0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b)
}

function hslStr(h: number, s: number, l: number) {
  return `hsl(${Math.round(((h % 360) + 360) % 360)} ${Math.round(clamp(s, 0, 100))}% ${Math.round(clamp(l, 0, 100))}%)`
}

function hueDiff(a: number, b: number) {
  const d = Math.abs(a - b) % 360
  return d > 180 ? 360 - d : d
}

/**
 * 直接提取图片的原始主色与整体明暗倾向：
 * - 按空间加权面积量化聚类，不过滤银/白/灰等低饱和度颜色，也不做色相偏移；
 * - 同时统计加权平均明度与主色明度，亮色/银白主图自然走浅色主题，暗色主图自然走深色主题，
 *   避免把银发/浅色封面强行压进深色底变成死黑。
 */
function extractDominantPalette(image: HTMLImageElement): ExtractedPalette | undefined {
  const canvas = document.createElement('canvas')
  canvas.width = canvas.height = sampleSize
  const ctx = canvas.getContext('2d')
  if (!ctx) return
  ctx.drawImage(image, 0, 0, sampleSize, sampleSize)
  const pixels = ctx.getImageData(0, 0, sampleSize, sampleSize).data

  const buckets = new Map<number, { w: number; r: number; g: number; b: number }>()
  let totalWeight = 0
  let weightedLum = 0

  for (let i = 0; i < pixels.length; i += 4) {
    if (pixels[i + 3] < 180) continue
    const r = pixels[i]
    const g = pixels[i + 1]
    const b = pixels[i + 2]
    const max = Math.max(r, g, b)
    const min = Math.min(r, g, b)

    const idx = i / 4
    const x = ((idx % sampleSize) + 0.5) / sampleSize - 0.5
    const y = (Math.floor(idx / sampleSize) + 0.5) / sampleSize - 0.43
    const distSq = x * x + y * y
    const weight = 0.3 + 0.7 * Math.exp(-4.5 * distSq)

    // 跳过极黑边，不计入主色桶
    if (max < 16) continue
    // 跳过画幅外缘纯白留边，但保留主体区域的银白/亮灰
    if (min > 248 && distSq > 0.14) continue

    const key = ((r >> 4) << 8) | ((g >> 4) << 4) | (b >> 4)
    const existing = buckets.get(key)
    if (existing) {
      existing.w += weight
      existing.r += r * weight
      existing.g += g * weight
      existing.b += b * weight
    } else {
      buckets.set(key, { w: weight, r: r * weight, g: g * weight, b: b * weight })
    }
    totalWeight += weight
    weightedLum += ((0.299 * r + 0.587 * g + 0.114 * b) / 255) * weight
  }

  if (totalWeight <= 0 || buckets.size === 0) return

  // 将相邻的细碎颜色桶合并为代表主色的聚类
  const sorted = [...buckets.values()]
    .map((b) => ({ w: b.w, r: b.r / b.w, g: b.g / b.w, b: b.b / b.w }))
    .sort((a, b) => b.w - a.w)

  const clusters: { w: number; r: number; g: number; b: number }[] = []
  for (const item of sorted) {
    let merged = false
    for (const c of clusters) {
      const dr = c.r - item.r
      const dg = c.g - item.g
      const db = c.b - item.b
      if (dr * dr + dg * dg + db * db <= 38 * 38) {
        const nw = c.w + item.w
        c.r = (c.r * c.w + item.r * item.w) / nw
        c.g = (c.g * c.w + item.g * item.w) / nw
        c.b = (c.b * c.w + item.b * item.w) / nw
        c.w = nw
        merged = true
        break
      }
    }
    if (!merged && clusters.length < 16) {
      clusters.push({ ...item })
    }
  }

  clusters.sort((a, b) => b.w - a.w)
  if (!clusters.length) return

  const toHsl = (c: { r: number; g: number; b: number }) => rgbToHsl(c.r, c.g, c.b)
  const dominant = clusters[0]
  const primary = toHsl(dominant)

  // 查找有明显区分度的次主色（用于点缀与撞色）
  let secondary: HslColor | undefined
  for (let i = 1; i < clusters.length; i++) {
    const candidate = clusters[i]
    if (candidate.w < dominant.w * 0.06) break
    const hsl = toHsl(candidate)
    if (hsl.s >= 18 && hueDiff(hsl.h, primary.h) >= 30) {
      secondary = hsl
      break
    }
  }

  // 直接按图片真实明度判断深/浅倾向：亮色与银白画面走浅色主题，暗色画面走深色主题
  const avgLum = weightedLum / totalWeight
  const isLight = avgLum >= 0.56 || (primary.l >= 66 && avgLum >= 0.48)

  return { primary, secondary, isLight }
}

async function sampleImage(url: string): Promise<ExtractedPalette | undefined> {
  const hit = cache.get(url)
  if (hit && hit.expires > Date.now()) return hit.palette
  const image = new Image()
  try {
    // 同源时与头图 <img> 共用请求，只有跨域像素读取才需要 CORS；no-referrer 避免 B 站图床 403。
    image.referrerPolicy = 'no-referrer'
    if (new URL(url, document.baseURI).origin !== location.origin) image.crossOrigin = 'anonymous'
    image.src = url
    await image.decode()
    const palette = extractDominantPalette(image)
    if (palette) cache.set(url, { palette, expires: Date.now() + 5 * 60_000 })
    return palette
  } catch {
    // 图片缺失、跨域受限或像素不可读时继续尝试下一种素材。
    return undefined
  }
}

export function useStageTheme(vup: Ref<VupInfo | null>) {
  const preference = ref(localStorage.getItem('encoreTheme'))
  const config = computed(() => vup.value?.themeConfig)
  const extracted = ref<ExtractedPalette>(fallbackPalette)

  const dark = computed({
    get: () => {
      if (preference.value) return preference.value === 'dark'
      if (config.value?.mode === 'light') return false
      if (config.value?.mode === 'dark') return true
      return !extracted.value.isLight
    },
    set: (v: boolean) => {
      preference.value = v ? 'dark' : 'light'
    },
  })
  const light = computed(() => !dark.value)
  const layout = computed<'left' | 'right'>(() => (config.value?.layout === 'right' ? 'right' : 'left'))
  const sign = computed(() => config.value?.sign || undefined)

  watch(
    () => [
      vup.value?.uid,
      vup.value?.themeConfig?.heroImageUrl,
      vup.value?.themeConfig?.mode,
      vup.value?.themeConfig?.primaryColor,
      vup.value?.themeConfig?.secondaryColor,
      vup.value?.themeConfig?.bgColor,
    ] as const,
    async (_, __, onCleanup) => {
      const current = vup.value
      extracted.value = fallbackPalette
      if (!current) return
      // 后台已明确指定模式及三色时无需 canvas 采样
      if (
        current.themeConfig?.mode &&
        current.themeConfig?.primaryColor &&
        current.themeConfig?.secondaryColor &&
        current.themeConfig?.bgColor
      ) {
        return
      }
      let active = true
      onCleanup(() => {
        active = false
      })
      for (const url of stageImages(current)) {
        const sampled = await sampleImage(url)
        if (!active) return
        if (sampled) {
          extracted.value = sampled
          return
        }
      }
    },
    { immediate: true },
  )

  const style = computed<Record<string, string>>(() => {
    const cfg = config.value
    const cfgPrimary = hexToHsl(cfg?.primaryColor)
    const cfgSecondary = hexToHsl(cfg?.secondaryColor)
    const cfgBg = hexToHsl(cfg?.bgColor)

    const primary = cfgPrimary ?? extracted.value.primary
    const secondary = cfgSecondary ?? extracted.value.secondary ?? primary
    // 直接沿用图片或后台配置的原始主色，不做 -35° 色相偏移
    const bgSource = cfgBg ?? primary

    const matchesConfigMode = !cfg?.mode || (light.value ? cfg.mode === 'light' : cfg.mode === 'dark')

    const useExactPrimary = Boolean(cfg?.primaryColor && matchesConfigMode)
    const useExactSecondary = Boolean(cfg?.secondaryColor && matchesConfigMode)
    const useExactBg = Boolean(
      cfg?.bgColor && cfgBg && (light.value ? cfgBg.l >= 55 : cfgBg.l <= 45),
    )

    if (light.value) {
      // 浅色主题：直接保留原图浅色/银白的真实色相与柔和饱和度
      const baseS = clamp(bgSource.s, 4, 46)
      const baseL = useExactBg ? bgSource.l : clamp(Math.max(bgSource.l, 93), 93, 97)
      const toneS = clamp(primary.s, 8, 72)
      const secS = clamp(secondary.s, 10, 70)

      const tone = useExactPrimary ? cfg!.primaryColor! : hslStr(primary.h, toneS, clamp(primary.l, 30, 40))
      const hot = hslStr(primary.h, toneS, clamp((useExactPrimary ? primary.l : 36) - 5, 22, 40))
      const accent = hslStr(primary.h, clamp(primary.s, 8, 65), 28)
      const foil = hslStr(primary.h, clamp(primary.s, 10, 68), 54)
      const cool = useExactSecondary ? cfg!.secondaryColor! : hslStr(secondary.h, secS, clamp(secondary.l, 32, 42))
      const base = useExactBg ? cfg!.bgColor! : hslStr(bgSource.h, baseS, baseL)
      const soft = hslStr(bgSource.h, clamp(baseS + 2, 5, 48), clamp(baseL - 5, 86, 93))
      const hero = hslStr(bgSource.h, clamp(bgSource.s, 6, 50), clamp(baseL - 2, 89, 95))

      let ink = '#f7fcff'
      if (useExactPrimary) {
        const rgb = hexToRgb(cfg!.primaryColor!)
        if (rgb && relativeLuminance(rgb[0], rgb[1], rgb[2]) > 0.55) {
          ink = hslStr(primary.h, clamp(primary.s, 6, 36), 14)
        }
      }

      return {
        '--tone': tone,
        '--hot': hot,
        '--cool': cool,
        '--foil': foil,
        '--accent': accent,
        '--base': base,
        '--soft': soft,
        '--hero': hero,
        '--ink': ink,
      }
    }

    // 深色主题：直接沿用原图深色色相与饱和度，不压成死黑
    const baseS = clamp(bgSource.s, 8, 38)
    const baseL = useExactBg ? bgSource.l : clamp(bgSource.l, 12, 19)
    const toneS = clamp(primary.s, 10, 82)
    const secS = clamp(secondary.s, 12, 82)
    const toneL = clamp(82 - toneS * 0.08, 74, 83)

    const tone = useExactPrimary ? cfg!.primaryColor! : hslStr(primary.h, toneS, toneL)
    const hot = hslStr(primary.h, clamp(primary.s, 10, 86), clamp((useExactPrimary ? primary.l : toneL) + 6, 80, 90))
    const accent = hslStr(primary.h, clamp(primary.s, 8, 80), 88)
    const foil = hslStr(primary.h, clamp(primary.s, 10, 76), 68)
    const cool = useExactSecondary ? cfg!.secondaryColor! : hslStr(secondary.h, secS, 79)
    const base = useExactBg ? cfg!.bgColor! : hslStr(bgSource.h, baseS, baseL)
    const soft = hslStr(bgSource.h, clamp(baseS, 8, 34), clamp(baseL + 7, 17, 26))
    const hero = hslStr(bgSource.h, clamp(bgSource.s, 10, 40), clamp(baseL + 5, 16, 24))

    let ink = hslStr(primary.h, clamp(primary.s, 6, 36), 14)
    if (useExactPrimary) {
      const rgb = hexToRgb(cfg!.primaryColor!)
      if (rgb && relativeLuminance(rgb[0], rgb[1], rgb[2]) < 0.25) {
        ink = '#fff8fe'
      }
    }

    return {
      '--tone': tone,
      '--hot': hot,
      '--cool': cool,
      '--foil': foil,
      '--accent': accent,
      '--base': base,
      '--soft': soft,
      '--hero': hero,
      '--ink': ink,
    }
  })

  return { light, layout, sign, style, dark }
}
