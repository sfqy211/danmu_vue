<template>
  <section class="messages" ref="section">
    <div class="bar">
      <h3>
        本场弹幕 <small class="total" v-if="originalTotal != null">{{ originalTotal.toLocaleString() }} 条</small>
      </h3>
      <form class="search" @submit.prevent="search">
        <input
          type="search"
          v-model="keyword"
          maxlength="200"
          aria-label="搜索整场弹幕"
          placeholder="搜索整场弹幕"
        />
        <button type="submit">搜索</button>
      </form>
      <button
        class="advanced"
        :aria-expanded="advanced"
        aria-controls="encore-filters"
        @click="advanced = !advanced"
      >
        高级搜索
      </button>
    </div>
    <form id="encore-filters" v-show="advanced" @submit.prevent="search">
      <input type="search" v-model="author" maxlength="100" aria-label="用户名或 UID" placeholder="用户名或 UID" />
      <select v-model="kind" aria-label="互动类型">
        <option value="">全部类型</option>
        <option value="comment">普通弹幕</option>
        <option value="super_chat">SC</option>
        <option value="gift">礼物</option>
        <option value="guard">上舰</option>
      </select>
      <label>开播后 <input type="text" v-model="from" aria-label="起始时间" placeholder="时:分:秒" /></label>
      <label>至 <input type="text" v-model="to" aria-label="结束时间" placeholder="时:分:秒" /></label>
      <button type="submit">应用</button>
      <button type="button" @click="reset">清空</button>
    </form>
    <p class="notice" v-if="invalid" role="alert">{{ invalid }}</p>
    <div v-if="context || searching" class="match">
      <span v-if="context">正在查看匹配弹幕的上下文</span>
      <span v-else>整场匹配 {{ total.toLocaleString() }} 条</span>
      <button v-if="context" @click="back">返回搜索结果</button>
      <button @click="reset">清空搜索</button>
    </div>
    <div
      class="stream"
      :class="{ 'is-updating': loading && rows.length > 0 }"
      ref="scroller"
      :aria-busy="loading"
      @scroll.passive="onScroll"
      :style="{ '--text-size': (store.zoomLevel / 100) * 13 + 'px' }"
    >
      <div v-if="loading && rows.length > 0" class="stream-busy" aria-live="polite">正在定位弹幕…</div>
      <div v-if="failure" class="empty">弹幕加载失败 <button @click="retry()">重试</button></div>
      <div v-else-if="loading && !rows.length" class="empty">正在查询弹幕…</div>
      <div v-else-if="!rows.length" class="empty">
        {{ total ? '此页用户已被屏蔽' : searching ? '没有匹配的记录' : '暂无弹幕' }}
      </div>
      <div v-else :style="{ height: virtualizer.getTotalSize() + 'px', position: 'relative' }">
        <div
          v-for="v in virtualizer.getVirtualItems()"
          :key="v.key.toString()"
          :ref="measure"
          :data-index="v.index"
          class="virtual-row"
          :style="{ transform: 'translateY(' + v.start + 'px)' }"
        >
          <MessageRow
            :item="rows[v.index]"
            :class="{ starred: rows[v.index].id === highlight }"
            :searching="searching"
            @filter="byUser"
            @context="showContext"
          />
        </div>
      </div>
    </div>
    <div class="paging">
      <button :disabled="page <= 1 || loading" @click="load(page - 1)">← 较早</button>
      <small aria-live="polite">{{
        total ? '第 ' + page + ' / ' + pages + ' 页 · ' + total.toLocaleString() + ' 条' : '暂无记录'
      }}</small>
      <button :disabled="page >= pages || loading" @click="load(page + 1)">较新 →</button>
    </div>
  </section>
</template>
<script setup lang="ts">
import { computed, ref, shallowRef, onUnmounted, nextTick, watch, type ComponentPublicInstance } from 'vue'
import { useRoute } from 'vue-router'
import { useVirtualizer } from '@tanstack/vue-virtual'
import { getSessionDanmaku, type Danmaku, type SessionInfo, type MessageQuery } from '../../api/danmaku'
import { useDanmakuStore } from '../../stores/danmakuStore'
import {
  cancelSessionPrefetch,
  hydrateSessionFromIdb,
  querySessionDanmakuCache,
  recordSessionPage,
  startSessionBackgroundPrefetch,
  type CachedDanmakuPage,
} from '../../composables/danmakuCache'
import MessageRow from './MessageRow.vue'
const props = defineProps<{ session: SessionInfo; needsTimeline: boolean }>()
const emit = defineEmits<{
  overview: [total: number, bins?: [number, number][]]
  position: [time: number]
}>()
const store = useDanmakuStore(),
  route = useRoute()
const section = ref<HTMLElement>(),
  scroller = ref<HTMLElement>()
const keyword = ref(''),
  author = ref(''),
  kind = ref<MessageQuery['eventType'] | ''>(''),
  from = ref(''),
  to = ref('')
const invalid = ref(''),
  advanced = ref(false),
  loading = ref(false),
  failure = ref(false)
const filters = shallowRef<MessageQuery>({})
const context = shallowRef<{ query: MessageQuery; page: number; item: Danmaku }>()
const searching = computed(() => Object.values(filters.value).some((v) => v !== undefined && v !== ''))
const originalTotal = ref<number>(),
  total = ref(0),
  page = ref(1),
  pages = ref(0)
const highlight = ref('')
const rows = computed(() => store.danmakuList.filter((item) => !store.hiddenUsers.has(item.uid)))
const virtualizer = useVirtualizer(
  computed(() => ({
    count: rows.value.length,
    getScrollElement: () => scroller.value ?? null,
    getItemKey: (i: number) => rows.value[i]?.id ?? i,
    estimateSize: () => 38,
    overscan: 7,
  })),
)
function measure(el: Element | ComponentPublicInstance | null) {
  if (el instanceof HTMLElement) virtualizer.value.measureElement(el)
}
let controller: AbortController | undefined
let retry: () => void = () => {}
let moving = false
let renderSeq = 0
const isLiveSession = computed(() => !props.session.end_time || props.session.end_time <= 0)

function isSamePagePayload(nextList: Danmaku[], nextPage: number): boolean {
  const cur = store.danmakuList
  if (page.value !== nextPage || cur.length !== nextList.length) return false
  if (cur.length === 0) return true
  return cur[0].id === nextList[0].id && cur[cur.length - 1].id === nextList[nextList.length - 1].id
}

async function applyPageData(
  data: CachedDanmakuPage,
  query: MessageQuery,
  seq: number,
  emitPos = true,
) {
  if (!searching.value) {
    originalTotal.value = data.total
    emit('overview', data.total, data.timeline)
  }
  const samePage = isSamePagePayload(data.danmaku, data.page)
  total.value = data.total
  page.value = data.page
  pages.value = data.totalPages
  const selected = data.danmaku[data.seekIndex ?? 0]
  highlight.value = query.at != null ? selected?.id || '' : ''
  if (!samePage) {
    store.danmakuList = data.danmaku
  }
  loading.value = false
  moving = true
  if (!samePage) {
    await nextTick()
    if (seq !== renderSeq) return
  }
  const idx = Math.max(
    0,
    rows.value.findIndex((r) => r.id === selected?.id),
  )
  if (rows.value.length) {
    virtualizer.value.scrollToIndex(idx, {
      align: query.last ? 'end' : query.at != null ? 'center' : 'start',
    })
    if (emitPos) emit('position', rows.value[idx].timestamp)
  }
  requestAnimationFrame(() => {
    if (seq === renderSeq) moving = false
  })
}

async function load(target = 1, query: MessageQuery = {}) {
  controller?.abort()
  const seq = ++renderSeq
  retry = () => load(target, query)
  failure.value = false

  const needTimelineNow = props.needsTimeline && originalTotal.value == null
  const canUseCache = !searching.value
  if (canUseCache) {
    let cached = querySessionDanmakuCache(props.session.id, target, 200, query)
    if (!cached && !isLiveSession.value) {
      const hydrated = await hydrateSessionFromIdb(props.session.id, isLiveSession.value)
      if (seq !== renderSeq) return
      if (hydrated) {
        cached = querySessionDanmakuCache(props.session.id, target, 200, query)
      }
    }
    if (cached && (!needTimelineNow || cached.timeline?.length)) {
      await applyPageData(cached, query, seq)
      startSessionBackgroundPrefetch(props.session.id, cached.total, isLiveSession.value)
      return
    }
  }

  controller = new AbortController()
  const signal = controller.signal
  loading.value = true
  moving = true
  try {
    const data = await getSessionDanmaku(
      props.session.id,
      target,
      200,
      {
        ...filters.value,
        ...query,
        includeTimeline: needTimelineNow || undefined,
      },
      signal,
    )
    if (signal.aborted || seq !== renderSeq) return
    if (canUseCache) {
      recordSessionPage(props.session.id, data, isLiveSession.value)
      startSessionBackgroundPrefetch(props.session.id, data.total, isLiveSession.value)
    }
    await applyPageData(data, query, seq)
  } catch {
    if (!signal.aborted && seq === renderSeq) {
      failure.value = true
      loading.value = false
      moving = false
    }
  }
}

/** 拖动热度条时的实时预览：命中前端缓存则 0ms 跟手刷新，未命中时不发请求避免抖动。 */
function scrub(at: number) {
  if (searching.value || context.value) return
  const cached = querySessionDanmakuCache(props.session.id, 1, 200, { at })
  if (!cached) return
  controller?.abort()
  const seq = ++renderSeq
  failure.value = false
  void applyPageData(cached, { at }, seq, false)
}
function onScroll() {
  if (moving || loading.value || !scroller.value) return
  const top = scroller.value.scrollTop
  const visible = virtualizer.value.getVirtualItems().find((v) => v.end > top)
  if (visible && rows.value[visible.index]) emit('position', rows.value[visible.index].timestamp)
}
function readOffset(s: string) {
  if (!s.trim()) return undefined
  if (!/^\d{1,3}:[0-5]\d(?::[0-5]\d)?$/.test(s.trim())) return NaN
  const [h, m, sec = 0] = s.split(':').map(Number)
  return props.session.start_time + ((h * 60 + m) * 60 + sec) * 1000
}
function search() {
  const a = readOffset(from.value),
    b = readOffset(to.value)
  if (Number.isNaN(a) || Number.isNaN(b) || (a != null && b != null && a > b)) {
    invalid.value = '请输入有效的相对时间，如 00:15:00，起点不能晚于终点'
    return
  }
  context.value = undefined
  invalid.value = ''
  const user = author.value.trim()
  filters.value = {
    search: keyword.value.trim() || undefined,
    eventType: kind.value || undefined,
    ...(/^\d+$/.test(user) ? { authorUid: user } : { author: user || undefined }),
    from: a,
    to: b === undefined ? undefined : b + 999,
  }
  load()
}
function clear() {
  keyword.value = author.value = from.value = to.value = invalid.value = ''
  kind.value = ''
  filters.value = {}
  context.value = undefined
  advanced.value = false
}
function reset() {
  clear()
  load(1, { last: true })
}
function focusMessages() {
  const rect = section.value?.getBoundingClientRect()
  if (rect && (rect.top < 50 || rect.top > window.innerHeight / 2))
    section.value?.scrollIntoView({ block: 'start' })
}
function byUser(name: string, uid: string) {
  clear()
  author.value = uid || name
  advanced.value = true
  search()
  focusMessages()
}
function seek(at: number, focus = false) {
  clear()
  load(1, { at })
  if (focus) focusMessages()
}
function showContext(item: Danmaku) {
  context.value = { query: filters.value, page: page.value, item }
  filters.value = {}
  load(1, { at: item.timestamp, rowId: item.rowId })
}
function back() {
  const saved = context.value
  if (!saved) return
  filters.value = saved.query
  context.value = undefined
  load(saved.page, { at: saved.item.timestamp, rowId: saved.item.rowId })
}
watch(
  () => route.query.at,
  (at) => {
    if (Number(at) > 0) seek(Number(at), true)
    else reset()
  },
  { immediate: true },
)
onUnmounted(() => {
  controller?.abort()
  cancelSessionPrefetch(props.session.id)
})
defineExpose({ seek, scrub, byUser })
</script>
