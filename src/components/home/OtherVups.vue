<template>
  <GlassPanel title="其他主播" class="other-vups-panel">
    <template #action>
      <button
        type="button"
        class="all-link-btn"
        aria-label="查看全部主播列表"
        @click="emit('view-all')"
      >
        <span>全部</span>
        <span class="arrow" aria-hidden="true">→</span>
      </button>
    </template>

    <div v-if="sortedVups.length === 0" class="empty-tip">
      暂无其他主播
    </div>

        <div v-else class="vup-items">
      <button
        v-for="vup in sortedVups"
        :key="vup.uid"
        type="button"
        class="vup-row"
        :aria-label="`切换到主播 ${vup.name}`"
        @click="emit('select', vup.uid)"
      >
        <span class="vup-avatar-wrap" :class="{ 'is-living': vup.isLiving }">
          <img :src="vup.avatarUrl" :alt="vup.name" class="vup-avatar" loading="lazy" />
          <span v-if="vup.isLiving" class="avatar-live-dot" aria-hidden="true"></span>
        </span>

        <span class="vup-name">{{ vup.name }}</span>

        <span class="vup-status" :class="{ 'is-live': vup.isLiving, 'is-monitor': !vup.isLiving && vup.hasMonitor }">
          <span v-if="vup.isLiving" class="status-dot" aria-hidden="true"></span>
          {{ getStatusText(vup) }}
        </span>
      </button>
    </div>
  </GlassPanel>
</template>

<script setup lang="ts">
import { computed } from 'vue';
import type { VupInfo } from '../../api/danmaku';
import GlassPanel from '../ui/GlassPanel.vue';

const props = defineProps<{
  vups: VupInfo[];
  currentUid: string;
}>();

const emit = defineEmits<{
  (e: 'select', uid: string): void;
  (e: 'view-all'): void;
}>();

const sortedVups = computed(() => {
  return props.vups
    .filter(v => v.uid !== props.currentUid)
    .sort((a, b) => {
      if (a.isLiving !== b.isLiving) return a.isLiving ? -1 : 1;
      if (a.hasMonitor !== b.hasMonitor) return a.hasMonitor ? -1 : 1;
      const aTime = a.lastLiveTime ?? 0;
      const bTime = b.lastLiveTime ?? 0;
      if (aTime !== bTime) return bTime - aTime;
      return a.name.localeCompare(b.name, 'zh-CN');
    })
    .slice(0, 8);
});

const getStatusText = (vup: VupInfo): string => {
  if (vup.isLiving) return '直播中';
  if (vup.lastLiveTime) {
    const diff = Date.now() - vup.lastLiveTime;
    const d = Math.floor(diff / 86_400_000);
    if (d <= 0) return '今天播过';
    if (d === 1) return '昨天';
    if (d < 30) return `${d}天前`;
    return `${Math.floor(d / 30)}月前`;
  }
  return vup.hasMonitor ? '监控中' : '未监控';
};
</script>

<style scoped>
.all-link-btn {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  background: transparent;
  border: none;
  padding: 4px 8px;
  border-radius: var(--dm-radius-sm);
  color: var(--dm-on-media-2);
  font-size: var(--dm-fs-sm);
  font-weight: 500;
  font-family: inherit;
  cursor: pointer;
  transition: color 180ms var(--dm-ease), background-color 180ms var(--dm-ease);
}

.all-link-btn:hover {
  color: var(--dm-on-media-1);
  background: rgba(255, 255, 255, 0.08);
}

.all-link-btn .arrow {
  transition: transform 180ms var(--dm-ease);
}

.all-link-btn:hover .arrow {
  transform: translateX(2px);
}

.empty-tip {
  padding: var(--dm-space-4) 0;
  text-align: center;
  font-size: var(--dm-fs-sm);
  color: var(--dm-on-media-3);
}

.vup-items {
  display: flex;
  flex-direction: column;
  gap: 2px;
}

.vup-row {
  width: 100%;
  display: flex;
  align-items: center;
  gap: var(--dm-space-3);
  padding: 8px 10px;
  border: none;
  border-radius: var(--dm-radius-md);
  background: transparent;
  color: var(--dm-on-media-1);
  font-family: inherit;
  text-align: left;
  cursor: pointer;
  transition: background-color 180ms var(--dm-ease), transform 180ms var(--dm-ease);
}

.vup-row:hover {
  background: var(--dm-glass-bg-hover);
  transform: translateY(-1px);
}

.vup-avatar-wrap {
  position: relative;
  width: 34px;
  height: 34px;
  border-radius: 50%;
  flex-shrink: 0;
  border: 1.5px solid rgba(255, 255, 255, 0.16);
}

.vup-avatar-wrap.is-living {
  border-color: var(--dm-live);
  box-shadow: 0 0 0 2px var(--dm-live-soft);
}

.vup-avatar {
  width: 100%;
  height: 100%;
  border-radius: 50%;
  object-fit: cover;
  display: block;
}

.avatar-live-dot {
  display: none;
}

.vup-name {
  flex: 1;
  min-width: 0;
  font-size: var(--dm-fs-md);
  font-weight: 500;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.vup-status {
  display: inline-flex;
  align-items: center;
  gap: 5px;
  font-size: var(--dm-fs-xs);
  color: var(--dm-on-media-3);
  flex-shrink: 0;
}

.vup-status.is-live {
  color: #ff8e8e;
  font-weight: 600;
}

.vup-status.is-monitor {
  color: var(--dm-on-media-2);
}

.status-dot {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: var(--dm-live);
}

/* Mobile: horizontal scrollable avatar strip */
@media (max-width: 767px) {
  .vup-items {
    flex-direction: row;
    gap: var(--dm-space-3);
    overflow-x: auto;
    padding-bottom: 4px;
    scrollbar-width: none;
  }

  .vup-items::-webkit-scrollbar {
    display: none;
  }

  .vup-row {
    flex-direction: column;
    align-items: center;
    gap: 6px;
    width: 72px;
    flex-shrink: 0;
    padding: 8px 4px;
    text-align: center;
  }

  .vup-avatar-wrap {
    width: 48px;
    height: 48px;
  }

  .avatar-live-dot {
    display: block;
    position: absolute;
    right: -1px;
    bottom: -1px;
    width: 10px;
    height: 10px;
    border-radius: 50%;
    background: var(--dm-live);
    border: 2px solid rgba(20, 20, 26, 0.9);
  }

  .vup-name {
    width: 100%;
    font-size: var(--dm-fs-xs);
  }

  .vup-status {
    display: none;
  }
}
</style>
