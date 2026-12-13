import { getSessionDanmaku, type Danmaku, type MessageQuery } from '../api/danmaku'

export interface CachedDanmakuPage {
  danmaku: Danmaku[]
  seekIndex?: number
  timeline?: [number, number][]
  total: number
  page: number
  pageSize: number
  totalPages: number
}

interface SessionCacheEntry {
  sessionId: number
  isLive: boolean
  total: number
  totalPages: number
  pageSize: number
  pages: Map<number, Danmaku[]>
  full: Danmaku[] | null
  partialPrefix: Danmaku[]
  timeline?: [number, number][]
  updatedAt: number
  prefetchController?: AbortController
  prefetchDone: boolean
}

const MAX_CACHED_SESSIONS = 3
const AUTO_PREFETCH_MAX_TOTAL = 25_000
const LIVE_CACHE_TTL_MS = 30_000

const IDB_NAME = 'encore_danmaku_cache_v1'
const IDB_STORE = 'sessions'
const IDB_MAX_SESSIONS = 5
const IDB_TTL_MS = 7 * 24 * 60 * 60 * 1000

interface PersistedSessionRecord {
  sessionId: number
  danmaku: Danmaku[]
  timeline?: [number, number][]
  updatedAt: number
}

let idbOpenPromise: Promise<IDBDatabase | null> | null = null

function openCacheDb(): Promise<IDBDatabase | null> {
  if (typeof indexedDB === 'undefined') return Promise.resolve(null)
  if (idbOpenPromise) return idbOpenPromise
  idbOpenPromise = new Promise((resolve) => {
    try {
      const req = indexedDB.open(IDB_NAME, 1)
      req.onupgradeneeded = () => {
        const db = req.result
        if (!db.objectStoreNames.contains(IDB_STORE)) {
          const store = db.createObjectStore(IDB_STORE, { keyPath: 'sessionId' })
          store.createIndex('updatedAt', 'updatedAt')
        }
      }
      req.onsuccess = () => resolve(req.result)
      req.onerror = () => resolve(null)
    } catch {
      resolve(null)
    }
  })
  return idbOpenPromise
}

async function readSessionFromIdb(sessionId: number): Promise<PersistedSessionRecord | null> {
  const db = await openCacheDb()
  if (!db) return null
  return new Promise((resolve) => {
    try {
      const tx = db.transaction(IDB_STORE, 'readonly')
      const req = tx.objectStore(IDB_STORE).get(sessionId)
      req.onsuccess = () => {
        const record = req.result as PersistedSessionRecord | undefined
        if (!record || !Array.isArray(record.danmaku) || Date.now() - record.updatedAt > IDB_TTL_MS) {
          resolve(null)
          return
        }
        resolve(record)
      }
      req.onerror = () => resolve(null)
    } catch {
      resolve(null)
    }
  })
}

async function writeSessionToIdb(sessionId: number, danmaku: Danmaku[], timeline?: [number, number][]) {
  if (danmaku.length > AUTO_PREFETCH_MAX_TOTAL) return
  const db = await openCacheDb()
  if (!db) return
  try {
    const tx = db.transaction(IDB_STORE, 'readwrite')
    const store = tx.objectStore(IDB_STORE)
    store.put({
      sessionId,
      danmaku,
      timeline,
      updatedAt: Date.now(),
    } satisfies PersistedSessionRecord)

    // 按 updatedAt 清理超出 IDB_MAX_SESSIONS 的旧场次
    const index = store.index('updatedAt')
    const keysReq = index.getAllKeys()
    keysReq.onsuccess = () => {
      const keys = keysReq.result
      if (keys.length > IDB_MAX_SESSIONS) {
        const excess = keys.length - IDB_MAX_SESSIONS
        for (let i = 0; i < excess; i++) {
          store.delete(keys[i])
        }
      }
    }
  } catch {
    // 忽略存储配额或隐私模式异常
  }
}

/**
 * 尝试从浏览器 IndexedDB 恢复已结束历史场次的完整弹幕到内存缓存。
 */
export async function hydrateSessionFromIdb(sessionId: number, isLive: boolean): Promise<boolean> {
  if (isLive) return false
  const existing = touchEntry(sessionId)
  if (existing?.full) return true
  const record = await readSessionFromIdb(sessionId)
  if (!record) return false
  const entry = getOrCreateEntry(sessionId, false)
  entry.full = record.danmaku
  entry.partialPrefix = record.danmaku
  entry.total = record.danmaku.length
  entry.totalPages =
    record.danmaku.length > 0 ? Math.max(1, Math.ceil(record.danmaku.length / entry.pageSize)) : 0
  if (record.timeline?.length) entry.timeline = record.timeline
  entry.prefetchDone = true
  entry.updatedAt = Date.now()
  return true
}

const sessionCache = new Map<number, SessionCacheEntry>()

function touchEntry(sessionId: number): SessionCacheEntry | undefined {
  const entry = sessionCache.get(sessionId)
  if (!entry) return undefined
  if (entry.isLive && Date.now() - entry.updatedAt > LIVE_CACHE_TTL_MS) {
    entry.prefetchController?.abort()
    sessionCache.delete(sessionId)
    return undefined
  }
  // LRU: 移到 Map 末尾
  sessionCache.delete(sessionId)
  sessionCache.set(sessionId, entry)
  return entry
}

function getOrCreateEntry(sessionId: number, isLive: boolean, pageSize = 200): SessionCacheEntry {
  let entry = touchEntry(sessionId)
  if (entry) {
    entry.isLive = isLive
    return entry
  }
  while (sessionCache.size >= MAX_CACHED_SESSIONS) {
    const oldestKey = sessionCache.keys().next().value
    if (oldestKey === undefined) break
    const oldest = sessionCache.get(oldestKey)
    oldest?.prefetchController?.abort()
    sessionCache.delete(oldestKey)
  }
  entry = {
    sessionId,
    isLive,
    total: 0,
    totalPages: 0,
    pageSize,
    pages: new Map(),
    full: null,
    partialPrefix: [],
    updatedAt: Date.now(),
    prefetchDone: false,
  }
  sessionCache.set(sessionId, entry)
  return entry
}

function isUnfilteredQuery(query?: MessageQuery): boolean {
  if (!query) return true
  return !(
    query.search ||
    query.author ||
    query.authorUid ||
    query.eventType ||
    query.from != null ||
    query.to != null
  )
}

/**
 * 与后端 DanmakuQuery.Locate 保持一致：
 * 返回满足 `timestamp < at || (timestamp === at && (rowId ?? 0) < rowId)` 的条数。
 */
function countBefore(list: Danmaku[], at: number, rowId = 0): number {
  let lo = 0
  let hi = list.length
  while (lo < hi) {
    const mid = (lo + hi) >>> 1
    const item = list[mid]
    const before =
      item.timestamp < at || (item.timestamp === at && (item.rowId ?? 0) < rowId)
    if (before) lo = mid + 1
    else hi = mid
  }
  return lo
}

function slicePageFromArray(
  list: Danmaku[],
  total: number,
  page: number,
  pageSize: number,
  seekIndex?: number,
  timeline?: [number, number][],
): CachedDanmakuPage {
  const totalPages = total > 0 ? Math.max(1, Math.ceil(total / pageSize)) : 0
  const safePage = totalPages > 0 ? Math.min(Math.max(1, page), totalPages) : 1
  const start = (safePage - 1) * pageSize
  return {
    danmaku: list.slice(start, start + pageSize),
    seekIndex,
    timeline,
    total,
    page: safePage,
    pageSize,
    totalPages,
  }
}

/**
 * 写入单页查询结果（仅针对无筛选的主时间轴请求）。
 */
export function recordSessionPage(
  sessionId: number,
  result: CachedDanmakuPage,
  isLive: boolean,
) {
  const entry = getOrCreateEntry(sessionId, isLive, result.pageSize)
  entry.total = result.total
  entry.totalPages = result.totalPages
  entry.updatedAt = Date.now()
  if (result.timeline?.length) entry.timeline = result.timeline
  if (result.pageSize === entry.pageSize) {
    entry.pages.set(result.page, result.danmaku)
  }
  // 如果全场只有 1 页（例如 <= 200 条），首屏回来即直接拥有整场完整缓存
  if (!isLive && result.page === 1 && result.danmaku.length >= result.total) {
    entry.full = result.danmaku
    entry.partialPrefix = result.danmaku
    entry.prefetchDone = true
    void writeSessionToIdb(sessionId, result.danmaku, entry.timeline)
  }
}

/**
 * 尝试从前端缓存同步回答无筛选分页/时间定位请求；未命中返回 null。
 */
export function querySessionDanmakuCache(
  sessionId: number,
  page: number,
  pageSize: number,
  query?: MessageQuery,
): CachedDanmakuPage | null {
  if (!isUnfilteredQuery(query)) return null
  const entry = touchEntry(sessionId)
  if (!entry) return null

  // 1) 整场已全量缓存：任意页、last、at 全部 0ms 精确命中
  if (entry.full) {
    const list = entry.full
    const total = list.length
    if (total === 0) {
      return {
        danmaku: [],
        seekIndex: undefined,
        timeline: entry.timeline,
        total: 0,
        page: 1,
        pageSize,
        totalPages: 0,
      }
    }
    if (query?.last) {
      const idx = total - 1
      return slicePageFromArray(
        list,
        total,
        Math.floor(idx / pageSize) + 1,
        pageSize,
        idx % pageSize,
        entry.timeline,
      )
    }
    if (query?.at != null) {
      const before = countBefore(list, query.at, query.rowId ?? 0)
      const idx = Math.min(before, total - 1)
      return slicePageFromArray(
        list,
        total,
        Math.floor(idx / pageSize) + 1,
        pageSize,
        idx % pageSize,
        entry.timeline,
      )
    }
    return slicePageFromArray(list, total, page, pageSize, undefined, entry.timeline)
  }

  // 2) 后台分批预取进行中：若目标落在已拉取的前缀 partialPrefix 内则直接命中
  if (entry.partialPrefix.length > 0 && entry.total > 0) {
    const prefix = entry.partialPrefix
    if (query?.at != null) {
      const lastTs = prefix[prefix.length - 1].timestamp
      if (query.at <= lastTs) {
        const before = countBefore(prefix, query.at, query.rowId ?? 0)
        const idx = Math.min(before, entry.total - 1)
        const targetPage = Math.floor(idx / pageSize) + 1
        const pageEnd = Math.min(entry.total, targetPage * pageSize)
        if (pageEnd <= prefix.length) {
          return slicePageFromArray(
            prefix,
            entry.total,
            targetPage,
            pageSize,
            idx % pageSize,
            entry.timeline,
          )
        }
      }
    } else if (!query?.last) {
      const pageEnd = Math.min(entry.total, page * pageSize)
      if (page >= 1 && pageEnd <= prefix.length) {
        return slicePageFromArray(prefix, entry.total, page, pageSize, undefined, entry.timeline)
      }
    }
  }

  // 3) 单页缓存命中（仅匹配相同 pageSize，例如 200 条/页）
  if (pageSize !== entry.pageSize || entry.pages.size === 0) return null

  if (query?.last) {
    if (entry.totalPages > 0) {
      const lastPage = entry.pages.get(entry.totalPages)
      if (lastPage) {
        return {
          danmaku: lastPage,
          seekIndex: lastPage.length > 0 ? lastPage.length - 1 : undefined,
          timeline: entry.timeline,
          total: entry.total,
          page: entry.totalPages,
          pageSize,
          totalPages: entry.totalPages,
        }
      }
    }
    return null
  }

  if (query?.at != null) {
    const at = query.at
    const rowId = query.rowId ?? 0
    for (const [p, list] of entry.pages.entries()) {
      if (!list.length) continue
      const firstTs = list[0].timestamp
      const lastTs = list[list.length - 1].timestamp
      if (at >= firstTs && at <= lastTs) {
        const idx = Math.min(countBefore(list, at, rowId), list.length - 1)
        return {
          danmaku: list,
          seekIndex: idx,
          timeline: entry.timeline,
          total: entry.total,
          page: p,
          pageSize,
          totalPages: entry.totalPages,
        }
      }
      if (p === 1 && at < firstTs) {
        return {
          danmaku: list,
          seekIndex: 0,
          timeline: entry.timeline,
          total: entry.total,
          page: 1,
          pageSize,
          totalPages: entry.totalPages,
        }
      }
      if (p === entry.totalPages && at > lastTs) {
        return {
          danmaku: list,
          seekIndex: list.length - 1,
          timeline: entry.timeline,
          total: entry.total,
          page: p,
          pageSize,
          totalPages: entry.totalPages,
        }
      }
      // 恰好落在相邻已缓存两页之间的空隙里
      if (at > lastTs) {
        const nextList = entry.pages.get(p + 1)
        if (nextList?.length && at <= nextList[0].timestamp) {
          return {
            danmaku: nextList,
            seekIndex: 0,
            timeline: entry.timeline,
            total: entry.total,
            page: p + 1,
            pageSize,
            totalPages: entry.totalPages,
          }
        }
      }
    }
    return null
  }

  const hit = entry.pages.get(page)
  if (hit) {
    return {
      danmaku: hit,
      seekIndex: undefined,
      timeline: entry.timeline,
      total: entry.total,
      page,
      pageSize,
      totalPages: entry.totalPages,
    }
  }

  return null
}

/**
 * 获取已缓存的整场弹幕（供 DanmakuList "显示全场" 秒开复用）。
 */
export function getCachedFullSessionDanmaku(sessionId: number): Danmaku[] | null {
  const entry = touchEntry(sessionId)
  return entry?.full ?? null
}

/**
 * 取消指定场次的后台全量预取（切场次或组件卸载时调用）。
 */
export function cancelSessionPrefetch(sessionId: number) {
  const entry = sessionCache.get(sessionId)
  if (entry?.prefetchController) {
    entry.prefetchController.abort()
    entry.prefetchController = undefined
  }
}

/**
 * 首屏加载完毕后，对已结束的历史场次静默后台拉取整场弹幕到内存，
 * 使热度条拖动、点歌跳转、翻页与"显示全场"均可 0ms 瞬时响应。
 */
export function startSessionBackgroundPrefetch(
  sessionId: number,
  knownTotal: number,
  isLive: boolean,
) {
  if (isLive || knownTotal <= 0 || knownTotal > AUTO_PREFETCH_MAX_TOTAL) return
  const entry = getOrCreateEntry(sessionId, isLive)
  if (entry.full || entry.prefetchDone || entry.prefetchController) return

  // 取消其它历史场次还在跑的后台预取，把带宽留给当前场次
  for (const [id, other] of sessionCache.entries()) {
    if (id !== sessionId && other.prefetchController) {
      other.prefetchController.abort()
      other.prefetchController = undefined
    }
  }

  const controller = new AbortController()
  entry.prefetchController = controller
  const { signal } = controller

  // 实测线上 <=5000 条单次请求与 200 条耗时接近（~2s），一次即可拉完；更大场次分批 4000 条拉取
  const batchSize = knownTotal <= 5000 ? 5000 : 4000

  void (async () => {
    try {
      const accumulated: Danmaku[] = []
      let batchPage = 1
      let resolvedTotal = knownTotal

      while (!signal.aborted) {
        const res = await getSessionDanmaku(sessionId, batchPage, batchSize, undefined, signal)
        if (signal.aborted) return
        resolvedTotal = res.total
        if (res.danmaku.length > 0) {
          accumulated.push(...res.danmaku)
          // 实时更新 partialPrefix，即便还在拉后面的批次，前半场已可 0ms 实时拖动
          entry.partialPrefix = accumulated.slice()
          entry.total = resolvedTotal
          entry.totalPages = Math.max(1, Math.ceil(resolvedTotal / entry.pageSize))
          entry.updatedAt = Date.now()
        }
        if (res.danmaku.length < batchSize || accumulated.length >= resolvedTotal) {
          entry.full = accumulated
          entry.partialPrefix = accumulated
          entry.total = accumulated.length
          entry.totalPages = accumulated.length > 0 ? Math.max(1, Math.ceil(accumulated.length / entry.pageSize)) : 0
          entry.prefetchDone = true
          entry.updatedAt = Date.now()
          void writeSessionToIdb(sessionId, accumulated, entry.timeline)
          return
        }
        batchPage++
      }
    } catch {
      // 后台预取失败静默忽略，不影响前台正常按需请求
    } finally {
      if (entry.prefetchController === controller) {
        entry.prefetchController = undefined
      }
    }
  })()
}
