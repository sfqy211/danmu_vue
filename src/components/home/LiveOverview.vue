<template>
  <GlassPanel title="直播概览" subtitle="近 30 天" :loading="loading">
    <template #skeleton>
      <div class="sk-overview" aria-hidden="true">
        <div class="sk-kpis">
          <div class="sk-box shimmer"></div>
          <div class="sk-box shimmer"></div>
        </div>
        <div class="sk-bars shimmer"></div>
      </div>
    </template>

    <div class="overview-body">
      <div class="kpi-grid">
        <div class="kpi-item">
          <span class="kpi-label">直播场次</span>
          <div class="kpi-val-row">
            <span class="kpi-value dm-num">{{ stats.count30d }}</span>
            <span class="kpi-unit">场</span>
          </div>
        </div>

        <div class="kpi-item">
          <span class="kpi-label">总时长</span>
          <div class="kpi-val-row">
            <span class="kpi-value dm-num">{{ stats.hours30d }}</span>
            <span class="kpi-unit">小时</span>
          </div>
        </div>
      </div>

      <div class="avg-row">
        <span class="avg-label">平均单场时长</span>
        <span class="avg-value dm-num">{{ formattedAvgDuration }}</span>
      </div>

      <div class="weekly-section">
        <div class="weekly-header">
          <span class="weekly-title">近 12 周场次</span>
          <span class="weekly-total dm-num">共 {{ weeklyTotal }} 场</span>
        </div>

        <div class="weekly-chart" role="img" :aria-label="`近12周共直播${weeklyTotal}场`">
          <div
            v-for="(count, idx) in stats.weekly"
            :key="idx"
            class="bar-col"
            :title="`${stats.weeklyLabels[idx] || ''} 周：${count} 场`"
          >
            <div class="bar-track">
              <div
                class="bar-fill"
                :class="{ 'is-empty': count === 0, 'is-current': idx === stats.weekly.length - 1 }"
                :style="{ height: getBarHeight(count) }"
              ></div>
            </div>
          </div>
        </div>

        <div class="weekly-axis dm-num">
          <span>{{ stats.weeklyLabels[0] || '12周前' }}</span>
          <span>{{ stats.weeklyLabels[6] || '' }}</span>
          <span>本周</span>
        </div>
      </div>
    </div>
  </GlassPanel>
</template>

<script setup lang="ts">
import { computed } from 'vue';
import type { VupSessionStats } from '../../composables/useVupSessions';
import GlassPanel from '../ui/GlassPanel.vue';

const props = withDefaults(
  defineProps<{
    stats: VupSessionStats;
    loading?: boolean;
  }>(),
  {
    loading: false
  }
);

const maxWeekly = computed(() => Math.max(1, ...props.stats.weekly));
const weeklyTotal = computed(() => props.stats.weekly.reduce((sum, n) => sum + n, 0));

const getBarHeight = (count: number): string => {
  if (count <= 0) return '6px';
  const pct = Math.max(18, Math.round((count / maxWeekly.value) * 100));
  return `${pct}%`;
};

const formattedAvgDuration = computed(() => {
  const ms = props.stats.avgDurationMs;
  if (!ms || ms <= 0) return '暂无';
  const totalMinutes = Math.floor(ms / 60_000);
  const h = Math.floor(totalMinutes / 60);
  const m = totalMinutes % 60;
  if (h === 0) return `${m}m`;
  return `${h}h${String(m).padStart(2, '0')}m`;
});
</script>

<style scoped>
.overview-body {
  display: flex;
  flex-direction: column;
  gap: var(--dm-space-4);
}

.kpi-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: var(--dm-space-3);
}

.kpi-item {
  padding: var(--dm-space-3);
  border-radius: var(--dm-radius-md);
  background: rgba(255, 255, 255, 0.04);
  border: 1px solid rgba(255, 255, 255, 0.06);
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.kpi-label {
  font-size: var(--dm-fs-xs);
  color: var(--dm-on-media-3);
}

.kpi-val-row {
  display: flex;
  align-items: baseline;
  gap: 4px;
}

.kpi-value {
  font-size: var(--dm-fs-2xl);
  font-weight: 700;
  line-height: 1.1;
  color: var(--dm-on-media-1);
}

.kpi-unit {
  font-size: var(--dm-fs-xs);
  color: var(--dm-on-media-2);
}

.avg-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 0 2px;
  font-size: var(--dm-fs-sm);
}

.avg-label {
  color: var(--dm-on-media-3);
}

.avg-value {
  font-weight: 600;
  color: var(--dm-on-media-1);
}

.weekly-section {
  display: flex;
  flex-direction: column;
  gap: var(--dm-space-2);
  padding-top: var(--dm-space-3);
  border-top: 1px solid var(--dm-glass-border);
}

.weekly-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  font-size: var(--dm-fs-xs);
}

.weekly-title {
  color: var(--dm-on-media-2);
  font-weight: 500;
}

.weekly-total {
  color: var(--dm-on-media-3);
}

.weekly-chart {
  display: grid;
  grid-template-columns: repeat(12, minmax(0, 1fr));
  gap: 6px;
  height: 68px;
  align-items: end;
  padding-top: 4px;
}

.bar-col {
  height: 100%;
  display: flex;
  align-items: flex-end;
}

.bar-track {
  width: 100%;
  height: 100%;
  display: flex;
  align-items: flex-end;
  border-radius: 4px;
  background: rgba(255, 255, 255, 0.03);
  overflow: hidden;
}

.bar-fill {
  width: 100%;
  border-radius: 4px;
  background: linear-gradient(180deg, #ff8eb0 0%, var(--dm-accent) 100%);
  opacity: 0.78;
  transition: height 280ms var(--dm-ease), opacity 180ms var(--dm-ease);
}

.bar-col:hover .bar-fill:not(.is-empty) {
  opacity: 1;
}

.bar-fill.is-current:not(.is-empty) {
  opacity: 1;
  box-shadow: 0 0 10px rgba(251, 114, 153, 0.45);
}

.bar-fill.is-empty {
  background: rgba(255, 255, 255, 0.10);
  opacity: 1;
}

.weekly-axis {
  display: flex;
  justify-content: space-between;
  font-size: 11px;
  color: var(--dm-on-media-3);
}

/* Skeleton */
.sk-overview {
  display: flex;
  flex-direction: column;
  gap: var(--dm-space-4);
}

.sk-kpis {
  display: grid;
  grid-template-columns: repeat(2, 1fr);
  gap: var(--dm-space-3);
}

.sk-box {
  height: 68px;
  border-radius: var(--dm-radius-md);
}

.sk-bars {
  height: 76px;
  border-radius: var(--dm-radius-sm);
}

.shimmer {
  background: linear-gradient(
    90deg,
    rgba(255, 255, 255, 0.05) 25%,
    rgba(255, 255, 255, 0.12) 50%,
    rgba(255, 255, 255, 0.05) 75%
  );
  background-size: 200% 100%;
  animation: dmShimmer 1.4s ease-in-out infinite;
}

@keyframes dmShimmer {
  0% { background-position: 200% 0; }
  100% { background-position: -200% 0; }
}
</style>
