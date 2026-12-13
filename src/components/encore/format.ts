export const pad = (n: number) => String(n).padStart(2, '0')
export const clock = (ms: number, seconds = false) => {
  const s = Math.max(0, Math.floor(ms / 1000))
  return pad(Math.floor(s / 3600)) + ':' + pad(Math.floor(s / 60) % 60) + (seconds ? ':' + pad(s % 60) : '')
}

export const day = (ts: number, year = false) => {
  const d = new Date(ts)
  return (year ? d.getFullYear() + '.' : '') + pad(d.getMonth() + 1) + '.' + pad(d.getDate())
}
export const time = (ts: number) => new Date(ts).toLocaleTimeString('zh-CN', { hour12: false })
export const compact = (n: number) => (n >= 10000 ? (n / 10000).toFixed(1) + ' 万' : n.toLocaleString('zh-CN'))
