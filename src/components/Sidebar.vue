<template>
  <aside class="sessions-rail">
    <div class="sec-head">
      <h3>
        直播场次 <small>{{ sessions.length }}</small>
      </h3>
      <button class="more" aria-label="刷新场次" title="刷新场次" @click="$emit('refresh')">
        <el-icon><Refresh /></el-icon>
      </button>
    </div>
    <div class="session-tools">
      <input type="search" v-model.trim="search" placeholder="标题或日期" aria-label="筛选场次标题或日期" />
      <select v-model="period" aria-label="选择日期范围">
        <option value="">全部时间</option>
        <option v-for="n in [7, 30, 180, 365]" :key="n" :value="String(n)">近 {{ n }} 天</option>
        <option v-for="y in years" :key="y" :value="'y' + y">{{ y }} 年</option>
        <option value="day">指定日期</option>
      </select>
    </div>
    <input v-if="period === 'day'" type="date" v-model="date" aria-label="指定开播日期" />
    <div class="sessions" ref="list">
      <button
        v-for="s in filtered.slice(0, limit)"
        :key="s.id"
        :aria-current="s.id === selected ? 'true' : undefined"
        @click="$emit('select', s.id)"
      >
        <small
          >{{ day(s.start_time) }} {{ time(s.start_time).slice(0, 5) }}
          <b v-if="isSessionLive(s, liveId)">● 直播中</b>
          <span v-else>{{ duration(s) }}</span>
        </small>
        <span>{{ s.title || '无标题直播' }}</span>
      </button>
      <button v-if="limit < filtered.length" class="more" @click="limit += 50">加载更多场次</button>
      <small v-if="sessions.length && !filtered.length">没有匹配的场次</small>
    </div>
    <div v-if="stats.count30d" class="overview">
      <small>近 30 天</small>
      <p>{{ stats.count30d }} 场 · {{ stats.hours30d }} 小时</p>
      <small>近 12 周场次</small>
      <div class="weeks">
        <i
          v-for="(n, i) in stats.weekly"
          :key="i"
          :title="stats.weeklyLabels[i] + ' 周 · ' + n + ' 场'"
          :style="{ height: Math.max(4, (n / Math.max(1, ...stats.weekly)) * 100) + '%' }"
        ></i>
      </div>
    </div>
  </aside>
  <div class="mobile-picker">
    <select
      class="pick"
      :value="selected"
      aria-label="切换直播场次"
      @change="$emit('select', Number(($event.target as HTMLSelectElement).value))"
    >
      <option v-for="s in sessions" :key="s.id" :value="s.id">
        {{ day(s.start_time, true) }}　{{ isSessionLive(s, liveId) ? '直播中 · ' : ''
        }}{{ s.title || '无标题直播' }}
      </option>
    </select>
    <button aria-label="刷新场次" @click="$emit('refresh')">
      <el-icon><Refresh /></el-icon>
    </button>
  </div>
</template>
<script setup lang="ts">
import { computed, ref, watch, nextTick } from 'vue'
import { Refresh } from '@element-plus/icons-vue'
import type { SessionInfo } from '../api/danmaku'
import { isSessionLive, getSessionDurationMs, type VupSessionStats } from '../composables/useVupSessions'
import { clock, day, time } from './encore/format'

const props = defineProps<{
  sessions: SessionInfo[]
  selected?: number
  liveId: number | null
  stats: VupSessionStats
}>()
defineEmits<{ select: [id: number]; refresh: [] }>()
const list = ref<HTMLElement>(),
  search = ref(''),
  period = ref(''),
  date = ref(''),
  limit = ref(50)
const years = computed(() => [...new Set(props.sessions.map((s) => new Date(s.start_time).getFullYear()))])
const duration = (s: SessionInfo) => (getSessionDurationMs(s) ? clock(getSessionDurationMs(s)) : '—')
const filtered = computed(() => {
  const query = search.value.toLowerCase()
  const now = Date.now()
  return props.sessions.filter((s) => {
    if (query && !day(s.start_time,true).includes(query.replace(/[-/]/g,'.')) && !s.title?.toLowerCase().includes(query)) return false
    if (period.value === 'day') return !date.value || day(s.start_time, true) === date.value.replaceAll('-', '.')
    if (period.value.startsWith('y')) return new Date(s.start_time).getFullYear() === Number(period.value.slice(1))
    return !period.value || s.start_time >= now - Number(period.value) * 86400000
  })
})
watch(
  [filtered, () => props.selected],
  async () => {
    limit.value = Math.max(50, filtered.value.findIndex((s) => s.id === props.selected) + 1)
    await nextTick()
    const button = list.value?.querySelector<HTMLElement>('[aria-current]')
    if (list.value && button) list.value.scrollTop = Math.max(0, button.offsetTop - list.value.clientHeight / 2)
  },
  { immediate: true },
)
</script>
