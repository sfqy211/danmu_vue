<template>
  <GlassPanel
    :title="title"
    :subtitle="panelSubtitle"
    :loading="loading"
    :variant="variant"
    class="recent-sessions-panel"
  >
    <template v-if="showViewAll && sessions.length > 0" #action>
      <button
        type="button"
        class="view-all-btn"
        :class="`is-${variant}`"
        aria-label="查看全部直播回放"
        @click="emit('view-all')"
      >
        <span>查看全部</span>
        <span class="arrow" aria-hidden="true">→</span>
      </button>
    </template>

    <template #skeleton>
      <div class="skeleton-wrap" :class="`is-${variant}`" aria-hidden="true">
        <div class="sk-featured shimmer"></div>
        <div v-for="i in 4" :key="i" class="sk-row">
          <div class="sk-date shimmer"></div>
          <div class="sk-lines">
            <div class="sk-line sk-title shimmer"></div>
            <div class="sk-line sk-sub shimmer"></div>
          </div>
          <div class="sk-dur shimmer"></div>
        </div>
      </div>
    </template>

    <div v-if="visibleSessions.length === 0" class="empty-sessions" :class="`is-${variant}`">
      <p>近 90 天暂无直播回放记录</p>
    </div>

    <div v-else class="sessions-content" :class="`is-${variant}`">
      <!-- Featured Latest Session -->
      <button
        v-if="latestSession"
        type="button"
        class="featured-card"
        :class="{ 'is-live': isLive(latestSession) }"
        :aria-label="`查看最新直播回放：${latestSession.title || '无标题'}`"
        @click="emit('select', latestSession)"
      >
        <div class="featured-top">
          <span v-if="isLive(latestSession)" class="featured-pill pill-live">
            <span class="live-dot" aria-hidden="true"></span>
            直播中
          </span>
          <span v-else class="featured-pill pill-latest">最新一场</span>

          <span class="featured-time dm-num">
            {{ formatDateWeekday(latestSession.start_time) }}
            {{ formatTimeRange(latestSession) }}
            <template v-if="formatDuration(latestSession)">
              · {{ formatDuration(latestSession) }}
            </template>
          </span>
        </div>

        <h3 class="featured-title">{{ latestSession.title || '无标题直播' }}</h3>

        <div class="featured-footer">
          <div class="featured-stats">
            <template v-if="hasSummaryStats">
              <span v-if="latestSummary?.totalCount != null" class="stat-chip">
                <span class="stat-label">弹幕</span>
                <span class="stat-val dm-num">{{ latestSummary.totalCount.toLocaleString('zh-CN') }}</span>
              </span>
              <span
                v-if="latestSummary?.totalCount != null && latestSummary?.totalPrice != null"
                class="stat-dot"
                aria-hidden="true"
              >·</span>
              <span v-if="latestSummary?.totalPrice != null" class="stat-chip">
                <span class="stat-label">营收</span>
                <span class="stat-val stat-price dm-num">¥{{ formatPrice(latestSummary.totalPrice) }}</span>
              </span>
            </template>
            <span v-else class="stat-hint">点击进入该场弹幕统计与回放</span>
          </div>

          <span class="featured-cta">
            <span>查看回放</span>
            <span class="cta-arrow" aria-hidden="true">→</span>
          </span>
        </div>
      </button>

      <!-- History List -->
      <div v-if="restSessions.length > 0" class="session-rows">
        <button
          v-for="session in restSessions"
          :key="session.id"
          type="button"
          class="session-row"
          :aria-label="`查看回放：${session.title || '无标题'}，${formatDateWeekday(session.start_time)}`"
          @click="emit('select', session)"
        >
          <div class="date-block">
            <span class="date-md dm-num">{{ formatMonthDay(session.start_time) }}</span>
            <span class="date-week">{{ formatWeekday(session.start_time) }}</span>
          </div>

          <div class="row-main">
            <div class="row-title">{{ session.title || '无标题直播' }}</div>
            <div class="row-sub dm-num">
              <span v-if="isLive(session)" class="row-live-badge">
                <span class="live-dot" aria-hidden="true"></span>
                直播中
              </span>
              <span>{{ formatTimeRange(session) }}</span>
            </div>
          </div>

          <div class="row-right">
            <span v-if="formatDuration(session)" class="row-duration dm-num">
              {{ formatDuration(session) }}
            </span>
            <span class="row-arrow" aria-hidden="true">→</span>
          </div>
        </button>
      </div>
    </div>
  </GlassPanel>
</template>

<script setup lang="ts">
import { computed } from 'vue';
import type { SessionInfo } from '../../api/danmaku';
import type { SessionSummaryBrief } from '../../composables/useSessionSummary';
import { getSessionDurationMs, isSessionLive } from '../../composables/useVupSessions';
import GlassPanel from '../ui/GlassPanel.vue';

const props = withDefaults(
  defineProps<{
    sessions: SessionInfo[];
    latestSummary?: SessionSummaryBrief | null;
    loading?: boolean;
    limit?: number;
    variant?: 'glass' | 'plain';
    showViewAll?: boolean;
    title?: string;
    liveSessionId?: number | null;
  }>(),
  {
    latestSummary: null,
    loading: false,
    limit: 8,
    variant: 'glass',
    showViewAll: true,
    title: '最近直播',
    liveSessionId: null
  }
);

const emit = defineEmits<{
  (e: 'select', session: SessionInfo): void;
  (e: 'view-all'): void;
}>();

const WEEKDAYS = ['周日', '周一', '周二', '周三', '周四', '周五', '周六'];

const visibleSessions = computed(() => props.sessions.slice(0, props.limit));
const latestSession = computed(() => visibleSessions.value[0] ?? null);
const restSessions = computed(() => visibleSessions.value.slice(1));

const panelSubtitle = computed(() => {
  if (props.loading || props.sessions.length === 0) return '';
  return `近 90 天共 ${props.sessions.length} 场`;
});

const hasSummaryStats = computed(() => {
  return (
    props.latestSummary != null &&
    (props.latestSummary.totalCount != null || props.latestSummary.totalPrice != null)
  );
});

const isLive = (s: SessionInfo) => isSessionLive(s, props.liveSessionId);

const pad2 = (n: number) => String(n).padStart(2, '0');

const formatMonthDay = (ts: number): string => {
  if (!Number.isFinite(ts) || ts <= 0) return '--/--';
  const d = new Date(ts);
  return `${pad2(d.getMonth() + 1)}/${pad2(d.getDate())}`;
};

const formatWeekday = (ts: number): string => {
  if (!Number.isFinite(ts) || ts <= 0) return '';
  return WEEKDAYS[new Date(ts).getDay()] || '';
};

const formatDateWeekday = (ts: number): string => {
  return `${formatMonthDay(ts)} ${formatWeekday(ts)}`.trim();
};

const formatClock = (ts: number): string => {
  const d = new Date(ts);
  return `${pad2(d.getHours())}:${pad2(d.getMinutes())}`;
};

const formatTimeRange = (s: SessionInfo): string => {
  if (!Number.isFinite(s.start_time) || s.start_time <= 0) return '--:--';
  const start = formatClock(s.start_time);
  if (s.end_time && s.end_time > s.start_time) {
    return `${start}–${formatClock(s.end_time)}`;
  }
  return isLive(s) ? `${start}–至今` : start;
};

const formatDuration = (s: SessionInfo): string => {
  const ms = getSessionDurationMs(s, isLive(s));
  if (ms <= 0) return '';
  const totalMinutes = Math.floor(ms / 60_000);
  if (totalMinutes < 1) return '<1m';
  const h = Math.floor(totalMinutes / 60);
  const m = totalMinutes % 60;
  if (h === 0) return `${m}m`;
  return `${h}h${pad2(m)}m`;
};

const formatPrice = (price: number): string => {
  return Number(price.toFixed(2)).toLocaleString('zh-CN');
};
</script>

<style scoped>
.view-all-btn {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  background: transparent;
  border: none;
  padding: 4px 8px;
  border-radius: var(--dm-radius-sm);
  font-size: var(--dm-fs-sm);
  font-weight: 500;
  font-family: inherit;
  cursor: pointer;
  transition: color 180ms var(--dm-ease), background-color 180ms var(--dm-ease);
}

.view-all-btn.is-glass {
  color: var(--dm-on-media-2);
}

.view-all-btn.is-glass:hover {
  color: var(--dm-on-media-1);
  background: rgba(255, 255, 255, 0.08);
}

.view-all-btn.is-plain {
  color: var(--text-secondary);
}

.view-all-btn.is-plain:hover {
  color: var(--accent);
  background: var(--bg-hover);
}

.view-all-btn .arrow {
  transition: transform 180ms var(--dm-ease);
}

.view-all-btn:hover .arrow {
  transform: translateX(2px);
}

/* ===== Featured Latest Card ===== */
.sessions-content {
  display: flex;
  flex-direction: column;
  gap: var(--dm-space-3);
}

.featured-card {
  width: 100%;
  text-align: left;
  font-family: inherit;
  display: flex;
  flex-direction: column;
  gap: var(--dm-space-3);
  padding: var(--dm-space-4) var(--dm-space-5);
  border-radius: var(--dm-radius-md);
  cursor: pointer;
  transition: transform 180ms var(--dm-ease), background-color 180ms var(--dm-ease), border-color 180ms var(--dm-ease);
}

.is-glass .featured-card {
  background: linear-gradient(135deg, rgba(251, 114, 153, 0.14) 0%, rgba(255, 255, 255, 0.05) 100%);
  border: 1px solid rgba(251, 114, 153, 0.28);
  color: var(--dm-on-media-1);
}

.is-glass .featured-card.is-live {
  background: linear-gradient(135deg, rgba(255, 92, 92, 0.16) 0%, rgba(255, 255, 255, 0.05) 100%);
  border-color: rgba(255, 92, 92, 0.36);
}

.is-glass .featured-card:hover {
  transform: translateY(-1px);
  background: linear-gradient(135deg, rgba(251, 114, 153, 0.20) 0%, rgba(255, 255, 255, 0.09) 100%);
  border-color: rgba(251, 114, 153, 0.45);
}

.is-glass .featured-card.is-live:hover {
  background: linear-gradient(135deg, rgba(255, 92, 92, 0.22) 0%, rgba(255, 255, 255, 0.09) 100%);
  border-color: rgba(255, 92, 92, 0.5);
}

.is-plain .featured-card {
  background: var(--bg-secondary);
  border: 1px solid var(--border);
  color: var(--text-primary);
}

.is-plain .featured-card:hover {
  transform: translateY(-1px);
  border-color: var(--accent);
  background: var(--bg-hover);
}

.featured-top {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: var(--dm-space-2);
}

.featured-pill {
  display: inline-flex;
  align-items: center;
  gap: 5px;
  padding: 2px 8px;
  border-radius: 999px;
  font-size: var(--dm-fs-xs);
  font-weight: 600;
}

.pill-latest {
  background: var(--dm-accent-soft);
  color: var(--dm-accent);
}

.is-plain .pill-latest {
  background: rgba(0, 113, 227, 0.12);
  color: var(--accent);
}

.pill-live {
  background: var(--dm-live-soft);
  color: #ff8e8e;
}

.is-plain .pill-live {
  color: var(--danger);
}

.featured-time {
  font-size: var(--dm-fs-sm);
  color: var(--dm-on-media-2);
}

.is-plain .featured-time {
  color: var(--text-secondary);
}

.featured-title {
  margin: 0;
  font-size: var(--dm-fs-lg);
  font-weight: 600;
  line-height: 1.4;
  display: -webkit-box;
  -webkit-line-clamp: 2;
  -webkit-box-orient: vertical;
  overflow: hidden;
}

.featured-footer {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--dm-space-3);
  padding-top: var(--dm-space-2);
  border-top: 1px solid rgba(255, 255, 255, 0.08);
}

.is-plain .featured-footer {
  border-top-color: var(--border);
}

.featured-stats {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: var(--dm-space-2);
  font-size: var(--dm-fs-sm);
}

.stat-chip {
  display: inline-flex;
  align-items: baseline;
  gap: 5px;
}

.stat-label {
  font-size: var(--dm-fs-xs);
  color: var(--dm-on-media-3);
}

.is-plain .stat-label {
  color: var(--text-tertiary);
}

.stat-val {
  font-weight: 600;
  color: var(--dm-on-media-1);
}

.is-plain .stat-val {
  color: var(--text-primary);
}

.stat-price {
  color: #f6c453;
}

.stat-dot {
  color: var(--dm-on-media-3);
}

.stat-hint {
  font-size: var(--dm-fs-xs);
  color: var(--dm-on-media-3);
}

.is-plain .stat-hint {
  color: var(--text-tertiary);
}

.featured-cta {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  font-size: var(--dm-fs-sm);
  font-weight: 600;
  color: var(--dm-accent);
  flex-shrink: 0;
}

.is-plain .featured-cta {
  color: var(--accent);
}

.featured-cta .cta-arrow {
  transition: transform 180ms var(--dm-ease);
}

.featured-card:hover .cta-arrow {
  transform: translateX(3px);
}

/* ===== Session List Rows ===== */
.session-rows {
  display: flex;
  flex-direction: column;
  gap: 2px;
}

.session-row {
  position: relative;
  width: 100%;
  display: flex;
  align-items: center;
  gap: var(--dm-space-3);
  padding: var(--dm-space-2) var(--dm-space-3);
  border: none;
  border-radius: var(--dm-radius-md);
  background: transparent;
  text-align: left;
  font-family: inherit;
  cursor: pointer;
  overflow: hidden;
  transition: background-color 180ms var(--dm-ease), transform 180ms var(--dm-ease);
}

.session-row::before {
  content: '';
  position: absolute;
  left: 0;
  top: 10px;
  bottom: 10px;
  width: 2px;
  border-radius: 2px;
  background: var(--dm-accent);
  opacity: 0;
  transition: opacity 180ms var(--dm-ease);
}

.is-plain .session-row::before {
  background: var(--accent);
}

.is-glass .session-row {
  color: var(--dm-on-media-1);
}

.is-glass .session-row:hover {
  background: var(--dm-glass-bg-hover);
  transform: translateY(-1px);
}

.is-plain .session-row {
  color: var(--text-primary);
}

.is-plain .session-row:hover {
  background: var(--bg-hover);
  transform: translateY(-1px);
}

.session-row:hover::before {
  opacity: 1;
}

.date-block {
  width: 44px;
  height: 44px;
  border-radius: var(--dm-radius-md);
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
  line-height: 1.15;
}

.is-glass .date-block {
  background: rgba(255, 255, 255, 0.06);
  border: 1px solid rgba(255, 255, 255, 0.08);
}

.is-plain .date-block {
  background: var(--bg-secondary);
  border: 1px solid var(--border);
}

.date-md {
  font-size: var(--dm-fs-xs);
  font-weight: 700;
  color: var(--dm-on-media-1);
}

.is-plain .date-md {
  color: var(--text-primary);
}

.date-week {
  font-size: 11px;
  margin-top: 2px;
  color: var(--dm-on-media-3);
}

.is-plain .date-week {
  color: var(--text-tertiary);
}

.row-main {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 3px;
}

.row-title {
  font-size: var(--dm-fs-md);
  font-weight: 500;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.row-sub {
  display: flex;
  align-items: center;
  gap: var(--dm-space-2);
  font-size: var(--dm-fs-xs);
  color: var(--dm-on-media-3);
}

.is-plain .row-sub {
  color: var(--text-secondary);
}

.row-live-badge {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  color: #ff8e8e;
  font-weight: 600;
}

.is-plain .row-live-badge {
  color: var(--danger);
}

.row-right {
  display: flex;
  align-items: center;
  gap: var(--dm-space-2);
  flex-shrink: 0;
}

.row-duration {
  font-size: var(--dm-fs-xs);
  color: var(--dm-on-media-2);
}

.is-plain .row-duration {
  color: var(--text-secondary);
}

.row-arrow {
  font-size: var(--dm-fs-sm);
  color: var(--dm-on-media-3);
  transition: transform 180ms var(--dm-ease), color 180ms var(--dm-ease);
}

.is-plain .row-arrow {
  color: var(--text-tertiary);
}

.session-row:hover .row-arrow {
  transform: translateX(2px);
  color: var(--dm-accent);
}

.is-plain .session-row:hover .row-arrow {
  color: var(--accent);
}

.live-dot {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: var(--dm-live);
}

/* ===== Empty ===== */
.empty-sessions {
  padding: var(--dm-space-6) var(--dm-space-4);
  text-align: center;
  font-size: var(--dm-fs-md);
}

.empty-sessions.is-glass {
  color: var(--dm-on-media-3);
}

.empty-sessions.is-plain {
  color: var(--text-tertiary);
}

/* ===== Skeleton ===== */
.skeleton-wrap {
  display: flex;
  flex-direction: column;
  gap: var(--dm-space-3);
}

.sk-featured {
  height: 112px;
  border-radius: var(--dm-radius-md);
}

.sk-row {
  display: flex;
  align-items: center;
  gap: var(--dm-space-3);
  padding: 6px 4px;
}

.sk-date {
  width: 44px;
  height: 44px;
  border-radius: var(--dm-radius-md);
  flex-shrink: 0;
}

.sk-lines {
  flex: 1;
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.sk-line {
  height: 12px;
  border-radius: 6px;
}

.sk-title {
  width: 68%;
}

.sk-sub {
  width: 38%;
  height: 10px;
}

.sk-dur {
  width: 44px;
  height: 12px;
  border-radius: 6px;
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

.is-plain .shimmer {
  background: linear-gradient(
    90deg,
    var(--bg-secondary) 25%,
    var(--bg-hover) 50%,
    var(--bg-secondary) 75%
  );
  background-size: 200% 100%;
}

@keyframes dmShimmer {
  0% { background-position: 200% 0; }
  100% { background-position: -200% 0; }
}

@media (max-width: 767px) {
  .featured-card {
    padding: var(--dm-space-4);
  }

  .featured-footer {
    flex-direction: column;
    align-items: flex-start;
    gap: var(--dm-space-2);
  }
}
</style>
