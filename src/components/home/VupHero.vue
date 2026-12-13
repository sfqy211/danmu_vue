<template>
  <StagePoster :vup="vup" :aria-label="vup.name + ' 主播信息'">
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
  </StagePoster>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import type { VupInfo } from '../../api/danmaku'
import StagePoster from '../encore/StagePoster.vue'
import { compact } from '../encore/format'

const props = defineProps<{ vup: VupInfo; sign?: string }>()
const playlist = computed(() => (/^https?:\/\//i.test(props.vup.playlistUrl) ? props.vup.playlistUrl : ''))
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
</script>
