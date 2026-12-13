<template>
  <div class="songline">
    <div class="titling">
      <span class="date">{{ day(session.start_time) }}</span>
      <h2>{{ session.title || '无标题直播' }}</h2>
      <button class="expand-btn" type="button" :aria-pressed="full" @click="full = !full">
        {{ full ? '收起全场' : '显示全场' }}
      </button>
    </div>
    <small class="length" :title="new Date(session.start_time).toLocaleString()">{{
      duration ? clock(duration) : '—'
    }}</small>
  </div>
  <div v-if="store.summaryError" class="notice">统计摘要暂不可用，仍可查询弹幕和点歌。</div>
  <HeatTrack
    v-if="!full"
    :start="session.start_time"
    :duration="duration"
    :timeline="timeline"
    :songs="songs"
    :cursor="cursor"
    @scrub="scrub"
    @seek="seekFromTrack"
    @expand="$emit('timeline')"
  />
  <MessageStream
    v-if="mountedStream"
    v-show="!full"
    ref="messages"
    :session="session"
    :needs-timeline="!summary?.timeline?.length"
    @position="cursor = $event"
    @overview="onOverview"
  />
  <DanmakuList v-if="mountedFull" v-show="full" :session-id="session.id" />
  <div v-if="mountedStream" v-show="!full" class="panel-grid">
    <SongRequests :session="session" :vup="vup" @songs="songs = $event" @seek="go" />
    <section>
      <div class="sec-head">
        <h3>本场统计</h3>
        <button v-if="summary?.userStats" class="more" @click="$emit('stats')">详细统计 ↗</button>
      </div>
      <div class="statline">
        <div>
          <b>{{ (summary?.totalCount ?? recorded)?.toLocaleString() ?? '—' }}</b
          ><small>弹幕总数</small>
        </div>
        <div>
          <b>{{ summary?.userStats ? ranked.length.toLocaleString() : '—' }}</b
          ><small>参与人数</small>
        </div>
        <button :disabled="amount == null" @click="$emit('revenue')">
          <b>{{ amount != null ? '¥' + compact(amount) : '—' }}</b
          ><small>营收{{ amount != null ? ' ↗' : '' }}</small>
        </button>
        <div>
          <b>{{ songs ? new Set(songs.map((s) => s.uid || s.user_name)).size : '—' }}</b
          ><small>点歌人数</small>
        </div>
      </div>
      <div v-if="ranked.length" class="ranks">
        <small>弹幕发送排行</small>
        <div class="rank" v-for="([name, user], index) in ranked.slice(0, 5)" :key="name">
          <button @click="messages?.byUser(name, user.uid)">{{ pad(index + 1) }}　{{ name }}</button>
          <span>{{ user.count }} 条</span>
        </div>
      </div>
      <p v-else class="notice">暂无完整用户统计</p>
    </section>
  </div>
</template>
<script setup lang="ts">
import { computed, ref, shallowRef, watch } from 'vue'
import MessageStream from './MessageStream.vue'
import { useDanmakuStore } from '../../stores/danmakuStore'
import type { SessionInfo, SongRequest, VupInfo } from '../../api/danmaku'
import { day, pad, clock, compact } from './format'
import HeatTrack from './HeatTrack.vue'
import DanmakuList from '../DanmakuList.vue'
import SongRequests from '../SongRequests.vue'

const props = defineProps<{ session: SessionInfo; vup: VupInfo; duration: number }>()
defineEmits<{ stats: []; revenue: []; timeline: [] }>()
const store = useDanmakuStore()
const messages = ref<InstanceType<typeof MessageStream>>()
const full = defineModel<boolean>('full', { default: false })
const mountedStream = ref(!full.value)
const mountedFull = ref(full.value)
// 首次进入对应视图才挂载并请求；切换后保留实例，避免重复加载与丢失滚动位置。
watch(full, (value) => {
  if (value) mountedFull.value = true
  else mountedStream.value = true
})
const cursor = ref(props.session.start_time)
const recorded = ref<number>()
const fallback = shallowRef<[number, number][]>([])
const songs = shallowRef<SongRequest[]>()
const summary = computed(() => store.sessionSummary)
const amount = computed(() => summary.value?.giftSummary?.totalPrice ?? summary.value?.giftSummary?.TotalPrice)
const ranked = computed(() =>
  Object.entries<{ count: number; uid: string }>(summary.value?.userStats || {}).sort(
    (a, b) => b[1].count - a[1].count,
  ),
)
const timeline = computed<[number, number][]>(() =>
  summary.value?.timeline?.length ? summary.value.timeline : fallback.value,
)
function onOverview(total: number, bins?: [number, number][]) {
  recorded.value = total
  if (bins) {
    fallback.value = bins
    if (summary.value && !summary.value.timeline?.length)
      store.sessionSummary = { ...summary.value, timeline: bins }
  }
}
function scrub(t: number) {
  cursor.value = t
  messages.value?.scrub(t)
}
function seekFromTrack(t: number) {
  cursor.value = t
  messages.value?.seek(t, false)
}
function go(t: number) {
  cursor.value = t
  messages.value?.seek(t, true)
}
</script>
