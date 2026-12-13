<template>
  <div class="main-content">
    <template v-if="route.name === 'vup-list'">
      <div class="dynamic-bg" aria-hidden="true">
        <div class="bg-image" :style="{ backgroundImage: 'url(' + store.currentVup?.coverUrl + ')' }"></div>
      </div>
      <div class="bg-overlay" aria-hidden="true"></div>
    </template>
    <div class="content-area"><router-view /></div>
  </div>
</template>

<script setup lang="ts">
import { watch } from 'vue'
import { useRoute } from 'vue-router'
import { useDanmakuStore } from '../stores/danmakuStore'

const route = useRoute()
const store = useDanmakuStore()
watch(
  () => route.params.uid,
  (uid) => {
    store.initVupSelection(typeof uid === 'string' ? uid : undefined).catch(() => {
      // HomeView 提供重试入口。
    })
  },
  { immediate: true },
)
</script>

<style scoped>
.main-content,
.content-area {
  height: 100%;
  min-width: 0;
}
.content-area {
  position: relative;
  z-index: 3;
}
/* Dynamic Background Styles */
.dynamic-bg {
  position: fixed;
  inset: 0;
  z-index: 0;
  overflow: hidden;
  pointer-events: none;
}

.bg-image {
  position: absolute;
  width: 100%;
  height: 100%;
  background-size: cover;
  background-position: center;
  filter: blur(4px) brightness(0.8) saturate(1.1);
  transform: scale(1.02);
  transition: background-image 0.8s ease;
  z-index: 0;
}

.bg-overlay {
  position: fixed;
  inset: 0;
  background: linear-gradient(
    180deg,
    rgba(8, 8, 12, 0.25) 0%,
    rgba(8, 8, 12, 0.55) 45%,
    rgba(8, 8, 12, 0.82) 100%
  );
  z-index: 2;
  pointer-events: none;
}
</style>
