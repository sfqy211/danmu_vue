<template>
  <article class="profile" :style="{ '--tier': accent }">
    <div class="profile-head">
      <div class="identity">
        <div class="title-line">
          <span class="tier">{{ entry.tier }}</span>
          <h2>{{ vup.name }}</h2>
          <span v-if="vup.isLiving" class="status live">直播中</span>
        </div>
        <p v-if="stats.length" class="stats">{{ stats.join('　·　') }}</p>
      </div>
      <div class="hero-actions">
        <router-link class="replay" :to="{ name: 'streamer-danmaku', params: { uid: vup.uid } }">
          弹幕主页 <span aria-hidden="true">↗</span>
        </router-link>
        <a v-if="vup.roomId" :href="vup.livestreamUrl" class="secondary" target="_blank" rel="noopener noreferrer">
          进入直播间 <span aria-hidden="true">↗</span>
        </a>
      </div>
    </div>
    <section>
      <div class="sec-head">
        <h3>六维评分</h3>
        <div class="score"><b>{{ entry.score }}</b> / 30</div>
      </div>
      <RadarHexChart
        :dimensions="vup.recommendConfig?.dimensions"
        :accent="accent"
        :theme="light ? 'light' : 'dark'"
      />
    </section>
    <section>
      <div class="sec-head"><h3>推荐语</h3></div>
      <MarkdownContent
        v-if="vup.recommendConfig?.description"
        :key="vup.uid"
        :content="vup.recommendConfig.description"
        :theme="light ? 'light' : 'dark'"
        class="review"
      />
      <p v-else class="review muted">暂无文字介绍</p>
    </section>
  </article>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import type { RecommendTier, VupInfo } from '../api/danmaku'
import { compact } from './encore/format'
import RadarHexChart from './RadarHexChart.vue'
import MarkdownContent from './MarkdownContent.vue'

const props = defineProps<{
  entry: { vup: VupInfo; tier: RecommendTier; score: number }
  accent: string
  light: boolean
}>()
const vup = computed(() => props.entry.vup)
const stats = computed(() => {
  const { followers, guardNum, videoCount } = vup.value
  return [
    followers != null && '粉丝 ' + compact(followers),
    guardNum != null && '舰长 ' + compact(guardNum),
    videoCount != null && '视频 ' + compact(videoCount),
  ].filter(Boolean)
})
</script>

<style scoped>
.profile {
  color: var(--fg);
  display: grid;
  grid-template-columns: minmax(250px, 24.5%) minmax(270px, 32%) minmax(0, 1fr);
  gap: 0 clamp(24px, 3.5cqw, 62px);
}
.title-line {
  display: flex;
  align-items: center;
  gap: 10px;
  flex-wrap: wrap;
  min-height: 47px;
  border-bottom: 1px solid var(--rule);
}
.profile-head {
  position: relative;
}
.profile-head::after {
  position: absolute;
  content: '';
  top: 47px;
  bottom: 0;
  right: clamp(-31px, -1.75cqw, -12px);
  width: 1px;
  background: linear-gradient(transparent, var(--rule), transparent);
}
.profile > * {
  min-width: 0;
}
.title-line h2 {
  overflow-wrap: anywhere;
}
.profile .sec-head h3 {
  font-size: clamp(16px, 1.1cqw, 19px);
}
.profile .sec-head h3::before {
  background: var(--highlight);
}
.tier {
  font: italic 800 clamp(17px, 1.24cqw, 22px) Arial, sans-serif;
  color: var(--tier);
}
.profile .stats {
  margin-top: 20px;
  font-size: clamp(12px, 0.88cqw, 15px);
  color: var(--minor);
}
.profile .hero-actions {
  margin-top: 26px;
  flex-wrap: wrap;
  gap: clamp(10px, 1.2cqw, 20px);
}
.profile .hero-actions a {
  height: clamp(36px, 2.65cqw, 46px);
  padding: 0 clamp(13px, 1.45cqw, 26px);
  font-size: clamp(13px, 0.87cqw, 15px);
  border-radius: 10px;
}
.profile .hero-actions .replay {
  background: var(--highlight);
  color: var(--base);
  box-shadow: 0 4px 22px color-mix(in srgb, var(--foil) 22%, transparent);
}
.profile .hero-actions .secondary {
  background: none;
  border: 1px solid color-mix(in srgb, var(--fg) 30%, transparent);
  color: var(--fg);
}
.score {
  color: var(--minor);
  font: 12px var(--mono);
}
.score b {
  font: italic 800 clamp(24px, 1.95cqw, 34px) Arial, sans-serif;
  color: var(--tier);
}
.radar-hex-chart {
  max-width: 360px;
  margin: 0 auto;
}
.profile .review {
  margin: 18px 0 20px;
  color: var(--fg);
  font-size: clamp(14px, 0.92cqw, 16px);
  line-height: 1.9;
  --md-link: var(--highlight);
  --md-strong: var(--fg);
  --md-muted: var(--minor);
  --md-border: var(--rule);
}
.review :deep(li::marker) {
  color: var(--highlight);
}
.profile .muted {
  color: var(--minor);
}
.review :deep(:is(h1, h2, h3)) {
  font-family: inherit;
  display: block;
  white-space: normal;
  text-shadow: none;
  letter-spacing: normal;
}
.review :deep(h1::after), .review :deep(h3::before) {
  content: none;
}
@media (max-width: 1120px), (hover: none) {
  .profile {
    grid-template-columns: minmax(270px, 42%) minmax(0, 1fr);
  }
  .profile-head {
    grid-column: 1 / -1;
    display: flex;
    align-items: center;
    justify-content: space-between;
    flex-wrap: wrap;
    gap: 12px;
    padding: 8px 0;
  }
  .title-line {
    min-height: 0;
    border: 0;
  }
  .profile-head::after {
    display: none;
  }
  .profile .stats {
    margin-top: 5px;
  }
  .profile .hero-actions {
    margin: 0;
  }
}
@media (max-width: 760px), (hover: none) {
  .profile, .profile-head {
    display: block;
    border: none;
    padding: 0;
  }
  .identity {
    padding-right: 22px;
  }
  .profile .hero-actions {
    width: 100%;
    margin: 16px 0 6px;
  }
  .profile .hero-actions a {
    flex: 1;
    padding: 0 6px;
  }
  .profile .review {
    margin: 10px 0 0;
    max-height: 25dvh;
    overflow-y: auto;
    overscroll-behavior: contain;
  }
}
</style>
