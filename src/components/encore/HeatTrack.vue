<template>
  <div class="cue">
    <div class="readout">
      <div>
        <span class="pulse" aria-hidden="true"></span>
        <button class="chart-link" title="展开热度图" @click="$emit('expand')" :disabled="!timeline.length">
          弹幕热度 ↗
        </button>
        <small>条 / 分钟</small><span v-if="songs?.length" class="key">◆ 点歌</span>
      </div>
      <strong v-if="timeline.length" class="where"
        >{{ clock(Math.max(0, point - start)) }} · {{ frequency.get(bucket) || 0 }} 条</strong
      >
    </div>
    <div
      v-if="timeline.length"
      class="track"
      :style="{ '--pos': ratio(point) + '%' }"
      @pointerleave="onPointerLeave"
    >
      <div class="pillars" aria-hidden="true">
        <i
          v-for="(n, i) in bars"
          :key="i"
          :class="{ after: i / bars.length > ratio(cursor) / 100 }"
          :style="{ height: Math.max(3, (n / peak) * 100) + '%' }"
        ></i>
      </div>
      <div class="events">
        <b v-for="song in songs" :key="song.id" :style="{ left: ratio(song.created_at) + '%' }"></b>
      </div>
      <div class="line" aria-hidden="true"></div>
      <input
        type="range"
        min="0"
        step="1000"
        :max="span"
        :value="drag ?? cursor - start"
        aria-label="定位到本场时间"
        :aria-valuetext="clock(cursor - start, true)"
        @pointerdown="preview"
        @pointermove="preview"
        @input="onInput"
        @change="jump"
        @blur="clearPreview"
      />
    </div>
    <div v-if="timeline.length" class="scale">
      <span v-for="n in [0, 1, 2, 3, 4]" :key="n">{{ clock((n * span) / 4, span < 600000) }}</span>
    </div>
    <p v-else class="notice">暂无弹幕热度数据</p>
  </div>
</template>
<script setup lang="ts">
import { computed, onUnmounted, ref } from 'vue'
import { clock } from './format'
import type { SongRequest } from '../../api/danmaku'
const props = defineProps<{
  start: number
  duration: number
  timeline: [number, number][]
  cursor: number
  songs?: SongRequest[]
}>()
const emit = defineEmits<{ seek: [time: number]; scrub: [time: number]; expand: [] }>()
const hover = ref<number>()
const drag = ref<number>()
let scrubRaf = 0
let pendingScrub: number | undefined
let lastPointerType = ''
const minute = (t: number) => Math.floor(t / 60000) * 60000
const frequency = computed(() => new Map(props.timeline))
const span = computed(() =>
  Math.max(1000, props.duration || (props.timeline.at(-1)?.[0] ?? props.start) + 60000 - props.start),
)
const ratio = (t: number) => Math.min(100, Math.max(0, ((t - props.start) * 100) / span.value))
// 鼠标在轨道内时始终优先对齐指针位置，消除原生 range thumb 误差及点击松手时的回弹卡手感
const point = computed(() => (hover.value ?? (drag.value != null ? props.start + drag.value : props.cursor)))
const bucket = computed(() => minute(point.value))
const bars = computed(() => {
  const length = Math.min(144, Math.max(1, Math.ceil(span.value / 60000)))
  const values = Array<number>(length).fill(0)
  for (const [ts, n] of props.timeline) {
    const i = Math.min(length - 1, Math.floor((ratio(ts) * length) / 100))
    values[i] = Math.max(values[i], n)
  }
  return values
})
const peak = computed(() => Math.max(1, ...bars.value))
function preview(event: PointerEvent) {
  lastPointerType = event.pointerType
  if (event.pointerType === 'touch') return
  const rect = (event.currentTarget as HTMLElement).getBoundingClientRect()
  hover.value =
    props.start + Math.round(span.value * Math.min(1, Math.max(0, (event.clientX - rect.left) / rect.width)))
}
function onPointerLeave() {
  hover.value = undefined
}
function stopDrag() {
  drag.value = undefined
  if (scrubRaf) {
    cancelAnimationFrame(scrubRaf)
    scrubRaf = 0
  }
  pendingScrub = undefined
}
function clearPreview() {
  hover.value = undefined
  stopDrag()
}
function resolveTargetTime(inputValue: number) {
  return hover.value ?? props.start + inputValue
}
function onInput(e: Event) {
  const value = Number((e.target as HTMLInputElement).value)
  const targetTime = resolveTargetTime(value)
  drag.value = targetTime - props.start
  pendingScrub = targetTime
  if (!scrubRaf) {
    scrubRaf = requestAnimationFrame(() => {
      scrubRaf = 0
      if (pendingScrub != null) {
        const target = pendingScrub
        pendingScrub = undefined
        emit('scrub', target)
      }
    })
  }
}
function jump(e: Event) {
  const value = Number((e.target as HTMLInputElement).value)
  const targetTime = resolveTargetTime(value)
  // 鼠标点击/松手时保留 hover，指针未移出轨道前竖线稳定跟随鼠标不跳动
  if (lastPointerType === 'touch') hover.value = undefined
  stopDrag()
  emit('seek', targetTime)
}
onUnmounted(() => {
  if (scrubRaf) cancelAnimationFrame(scrubRaf)
})
</script>
