<template>
  <section class="poster" :aria-label="vup.name + ' 主播信息'" @pointermove="shine">
    <div class="art" aria-hidden="true">
      <img
        v-if="image"
        :key="image"
        :src="image"
        alt=""
        referrerpolicy="no-referrer"
        fetchpriority="high"
        decoding="async"
        @load="onImageLoad"
        @error="imageIndex++"
      />
    </div>
    <div class="halo" aria-hidden="true"></div>
    <div class="beam" aria-hidden="true"></div>
    <div class="stars" aria-hidden="true"><i v-for="(star, i) in stars" :key="i" :style="star"></i></div>
    <div class="byline">
      <div class="eyebrow">
        <span class="status" :class="{ live: vup.isLiving }">{{ vup.isLiving ? '直播中' : '未开播' }}</span>
        <span class="elapsed">ROOM {{ vup.roomId }}</span>
      </div>
      <h1 :class="{ long: vup.name.length > 8 }" :title="vup.name">
        <a
          :href="vup.homepageUrl"
          target="_blank"
          rel="noopener noreferrer"
          :aria-label="vup.name + ' 的 B 站主页'"
          >{{ vup.name }}</a
        >
      </h1>
      <p class="bio">{{ bio }}</p>
      <div class="hero-actions">
        <a class="replay" :href="vup.livestreamUrl" rel="noopener noreferrer" target="_blank"
          >进入直播间 <span aria-hidden="true">↗</span></a
        >
        <a v-if="playlist" class="secondary" :href="playlist" rel="noopener noreferrer" target="_blank"
          >查看歌单 <span aria-hidden="true">↗</span></a
        >
        <a v-else class="secondary" :href="vup.homepageUrl" rel="noopener noreferrer" target="_blank"
          >B站主页 ↗</a
        >
      </div>
    </div>
    <div class="edition" aria-hidden="true">
      <span>{{ sign || 'Live Archive' }}</span
      ><b>V O C A L　 /　{{ vup.uid }}</b>
    </div>
  </section>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import type { VupInfo } from '../../api/danmaku'
import { stageImages } from '../../constants/vups'
import { sampleLoadedStageImage } from '../../composables/useStageTheme'
import { compact } from '../encore/format'

const props = defineProps<{ vup: VupInfo; sign?: string }>()
const playlist = computed(() => (/^https?:\/\//i.test(props.vup.playlistUrl) ? props.vup.playlistUrl : ''))
const imageIndex = ref(0)
const image = computed(() => stageImages(props.vup)[imageIndex.value])
function onImageLoad(event: Event) {
  const img = event.target as HTMLImageElement | null
  if (img && image.value) sampleLoadedStageImage(image.value, img)
}
const bio = computed(() => {
  const { followers, guardNum, videoCount } = props.vup
  return [
    ['粉丝', followers],
    ['舰长', guardNum],
    ['视频', videoCount],
  ]
    .filter(([, value]) => typeof value === 'number')
    .map(([name, value]) => name + ' ' + compact(Number(value)))
    .join('　·　')
})
const stars = computed(() => {
  const seed = Number(props.vup.uid.slice(-4)) || 31
  return Array.from({ length: 36 }, (_, i) => ({
    left: ((seed + i * 41) % 100) + '%',
    top: ((i * i * 17 + seed + i * 5) % 97) + '%',
    '--r': (i % 7 === 6 ? 16 : i % 5 === 4 ? 9 : 2) + 'px',
    opacity: 0.36 + (i % 6) / 11,
  }))
})
function shine(e: PointerEvent) {
  if (e.pointerType === 'touch' || matchMedia('(prefers-reduced-motion: reduce)').matches) return
  const target = e.currentTarget as HTMLElement
  const rect = target.getBoundingClientRect()
  target.style.setProperty('--px', e.clientX - rect.left + 'px')
  target.style.setProperty('--py', e.clientY - rect.top + 'px')
}
</script>
