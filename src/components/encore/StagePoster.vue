<template>
  <section class="poster" @pointermove="shine">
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
    <slot />
  </section>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import type { VupInfo } from '../../api/danmaku'
import { stageImages } from '../../constants/vups'
import { sampleLoadedStageImage } from '../../composables/useStageTheme'

const props = defineProps<{ vup?: VupInfo }>()
const imageIndex = ref(0)
const image = computed(() => props.vup && stageImages(props.vup)[imageIndex.value])
function onImageLoad(event: Event) {
  const img = event.target as HTMLImageElement | null
  if (img && image.value) sampleLoadedStageImage(image.value, img)
}
const stars = computed(() => {
  const seed = Number(props.vup?.uid.slice(-4)) || 31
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
