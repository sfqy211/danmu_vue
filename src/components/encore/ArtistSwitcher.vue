<template>
  <div
    ref="root"
    class="artist-switcher"
    @pointerenter="onEnter"
    @pointerleave="onLeave"
    @keydown.esc.stop.prevent="close(true)"
    @focusout="onFocusOut"
    @keydown.down.prevent="step(1)"
    @keydown.up.prevent="step(-1)"
  >
    <button
      class="picker-trigger"
      ref="trigger"
      type="button"
      aria-controls="artist-panel"
      :aria-expanded="open"
      :aria-label="'切换主播，当前为' + current.name"
      @click="toggle"
    >
      <img v-if="!failed.has(current.uid)" :src="current.avatarUrl" alt="" @error="failed.add(current.uid)" />
      <span v-else class="avatar-placeholder">{{ current.name.slice(0, 1) }}</span>
      <span class="picker-name">{{ current.name }}</span>
      <el-icon><ArrowDown /></el-icon>
    </button>
    <div v-if="open" class="picker-anchor" id="artist-panel">
      <section class="picker-panel" aria-label="切换主播">
        <div class="picker-head">
          <strong>切换主播</strong>
          <small>{{ liveCount }} 位直播中 · 共 {{ artists.length }} 位</small>
          <button type="button" aria-label="关闭主播列表" @click="close(true)">
            <el-icon><Close /></el-icon>
          </button>
        </div>
        <label class="picker-search">
          <el-icon><Search /></el-icon>
          <input type="search" v-model="query" aria-label="搜索主播名字或 UID" placeholder="搜索主播名字或 UID" />
        </label>
        <div class="picker-list" ref="list">
          <button
            type="button"
            v-for="artist in filtered"
            :key="artist.uid"
            class="artist-row"
            :aria-current="artist.uid === current.uid ? 'true' : undefined"
            @pointerenter="prefetchArtist(artist)"
            @focus="prefetchArtist(artist)"
            @click="select(artist.uid)"
          >
            <span class="portrait" :class="{ broadcasting: artist.isLiving }">
              <img
                v-if="!failed.has(artist.uid)"
                :src="artist.avatarUrl"
                alt=""
                loading="lazy"
                @error="failed.add(artist.uid)"
              />
              <span v-else>{{ artist.name.slice(0, 1) }}</span>
            </span>
            <span class="artist-info">
              <strong>{{ artist.name }}</strong>
              <small>UID {{ artist.uid }}</small>
            </span>
            <span class="now" v-if="artist.isLiving">直播中</span>
            <el-icon v-if="artist.uid === current.uid" aria-label="当前主播"><Check /></el-icon>
          </button>
          <p v-if="!filtered.length" class="empty">没有匹配的主播</p>
        </div>
      </section>
    </div>
  </div>
</template>

<script setup lang="ts">
import { computed, nextTick, onUnmounted, ref, watch } from 'vue'
import { ArrowDown, Check, Close, Search } from '@element-plus/icons-vue'
import type { VupInfo } from '../../api/danmaku'
import { prefetchStageTheme } from '../../composables/useStageTheme'
import { prefetchVupSessions } from '../../composables/useVupSessions'

function prefetchArtist(artist: VupInfo) {
  prefetchStageTheme(artist)
  prefetchVupSessions(artist)
}

const props = defineProps<{ artists: VupInfo[]; current: VupInfo }>()
const emit = defineEmits<{ select: [uid: string] }>()
const root = ref<HTMLElement>()
const trigger = ref<HTMLButtonElement>()
const list = ref<HTMLElement>()
const open = ref(false)
const query = ref('')
const failed = ref(new Set<string>())
const liveCount = computed(() => props.artists.filter((artist) => artist.isLiving).length)
const sorted = computed(() => [...props.artists].sort((a, b) => Number(b.isLiving) - Number(a.isLiving)))
const filtered = computed(() => {
  const k = query.value.trim().toLowerCase()
  return sorted.value.filter((v) => v.name.toLowerCase().includes(k) || v.uid.includes(k))
})
watch(query, () => list.value?.scrollTo(0, 0))

let timer: ReturnType<typeof setTimeout> | undefined
let hoverOnly = false

function onEnter(e: PointerEvent) {
  clearTimeout(timer)
  if (e.pointerType === 'mouse' && !open.value) {
    hoverOnly = true
    open.value = true
  }
}
function onLeave(e: PointerEvent) {
  if (e.pointerType !== 'mouse') return
  timer = setTimeout(() => {
    if (!list.value?.parentElement?.contains(document.activeElement)) close()
  }, 180)
}
function toggle() {
  clearTimeout(timer)
  if (open.value && !hoverOnly) close()
  else open.value = true
  hoverOnly = false
}
function close(focus = false) {
  clearTimeout(timer)
  open.value = false
  hoverOnly = false
  query.value = ''
  if (focus) trigger.value?.focus({ preventScroll: true })
}
function select(uid: string) {
  close(true)
  emit('select', uid)
}
function onFocusOut(e: FocusEvent) {
  if (e.relatedTarget instanceof Node && !root.value?.contains(e.relatedTarget)) close()
}
function outside(e: PointerEvent) {
  if (!root.value?.contains(e.target as Node)) close()
}
async function step(direction: number) {
  open.value = true
  await nextTick()
  const buttons = Array.from(list.value?.querySelectorAll('button') ?? [])
  const current = buttons.findIndex((el) => el === document.activeElement)
  const next = current < 0 && direction < 0 ? buttons.length - 1 : current + direction
  buttons[Math.max(0, Math.min(buttons.length - 1, next))]?.focus()
}
watch(open, (visible) => {
  if (visible) document.addEventListener('pointerdown', outside)
  else document.removeEventListener('pointerdown', outside)
})
onUnmounted(() => {
  clearTimeout(timer)
  document.removeEventListener('pointerdown', outside)
})
</script>

<style scoped>
.artist-switcher {
  margin-left: auto;
  min-width: 0;
}
.artist-switcher .picker-trigger {
  padding: 4px 11px 4px 5px;
  border-radius: 22px;
  background: var(--soft);
  border: 1px solid var(--rule);
  font-weight: 600;
  font-size: 13px;
  max-width: min(230px, 40vw, 100%);
}
.picker-trigger > span {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.picker-trigger[aria-expanded='true'],
.picker-trigger:hover {
  border-color: var(--tone);
}
.picker-trigger[aria-expanded='true'] .el-icon {
  transform: rotate(180deg);
}
.picker-trigger img,
.picker-trigger .avatar-placeholder {
  flex: none;
  border-radius: 50%;
  height: 26px;
  width: 26px;
  object-fit: cover;
}
.picker-trigger .avatar-placeholder {
  display: grid;
  place-items: center;
  background: var(--tone);
  color: var(--ink);
}
@container (max-width: 400px) {
  .artist-switcher .picker-trigger {
    padding: 4px;
    gap: 4px;
  }
}
@container (max-width: 355px) {
  .picker-trigger .picker-name {
    display: none;
  }
}
@container (max-width: 320px) {
  .picker-trigger .el-icon {
    display: none;
  }
}
.picker-anchor {
  position: absolute;
  top: calc(100% - 6px);
  right: var(--space);
  width: min(348px, 100% - 2 * var(--space));
  padding-top: 12px;
}
.artist-switcher .picker-panel {
  display: flex;
  flex-direction: column;
  max-height: min(560px, 100dvh - 76px);
  background: var(--base);
  box-shadow: 0 16px 48px #09042042;
  border: 1px solid var(--rule);
  border-radius: 16px;
  overflow: hidden;
  padding: 8px 10px 10px;
}
.picker-head,
.picker-search {
  display: flex;
  align-items: center;
  gap: 9px;
  padding-left: 8px;
}
.picker-head button {
  width: 36px;
  margin-left: auto;
  color: var(--minor);
}
.picker-search {
  flex: none;
  margin: 5px 4px 9px;
  padding: 0 12px;
  border-radius: 9px;
  background: var(--soft);
  color: var(--minor);
  border: 1px solid var(--rule);
}
.picker-search input {
  width: 100%;
  min-width: 0;
  outline: none;
  color: var(--fg);
  height: 36px;
  font-size: 13px;
}
.picker-search:focus-within {
  border-color: var(--tone);
}
.picker-search input::placeholder {
  color: var(--minor);
}
.picker-list {
  overflow-y: auto;
  overscroll-behavior: contain;
  scrollbar-width: thin;
  scrollbar-color: var(--tone) var(--soft);
  scroll-snap-type: y proximity;
  touch-action: pan-y;
}
.picker-list .artist-row {
  width: 100%;
  padding: 9px 10px;
  text-align: left;
  gap: 12px;
  min-height: 60px;
  border-radius: 10px;
  scroll-snap-align: start;
}
.artist-row:hover,
.artist-row:focus-visible {
  background: var(--soft);
}
.artist-row[aria-current] {
  color: var(--tone);
  background: color-mix(in srgb, var(--tone) 11%, var(--base));
}
.portrait {
  flex: none;
  width: 38px;
  height: 38px;
  border-radius: 50%;
  background: var(--soft);
  display: grid;
  place-items: center;
}
.portrait img {
  width: 100%;
  height: 100%;
  object-fit: cover;
  border-radius: 50%;
}
.portrait.broadcasting {
  outline: 2px solid var(--live);
  outline-offset: 1px;
}
.artist-info {
  flex: 1;
  min-width: 0;
}
.artist-info strong {
  display: block;
  overflow-wrap: anywhere;
  font-weight: 600;
}
.artist-info small {
  font-size: 11px;
  overflow-wrap: anywhere;
}
.now {
  color: var(--live);
  font-size: 12px;
  font-weight: 600;
}
[data-artist='1'] .now {
  color: #ba2554;
}
@media (pointer: coarse) {
  .picker-search input {
    font-size: 16px;
  }
}
</style>
