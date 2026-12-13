import { inject, watch, type InjectionKey, type ComputedRef } from 'vue'

export const chartThemeKey: InjectionKey<ComputedRef<object>> = Symbol('stage-chart-theme')

// 封面可能晚于统计弹窗完成取色，等 CSS 应用后再重绘 canvas。
export function watchChartTheme(update: () => void) {
  const theme = inject(chartThemeKey, null)
  if (theme) watch(theme, update, { flush: 'post' })
}

export function chartTheme(container: HTMLElement) {
  // 将 HSL、十六进制和透明色统一解析成 ECharts 可用的 RGB(A)。
  const probe = document.createElement('span')
  container.appendChild(probe)
  function color(name: string) {
    probe.style.color = 'var(--' + name + ')'
    return getComputedStyle(probe).color
  }
  const [base, soft, text, muted, line, tone, cool, ink] = [
    'base',
    'soft',
    'fg',
    'minor',
    'rule',
    'tone',
    'cool',
    'ink',
  ].map(color)
  probe.remove()
  return {
    base,
    text,
    muted,
    line,
    tone,
    cool,
    ink,
    tooltip: { backgroundColor: soft, borderColor: line, textStyle: { color: text } },
  }
}
