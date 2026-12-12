<template>
  <section class="vup-hero" :aria-label="`${vup.name} 主播信息`">
    <div class="hero-identity">
      <button
        type="button"
        class="avatar-btn"
        :class="{ 'is-living': vup.isLiving }"
        :aria-label="`打开 ${vup.name} 的直播间`"
        @click="emit('open-live')"
      >
        <img :src="vup.avatarUrl" :alt="vup.name" class="hero-avatar" />
        <span class="avatar-hover-mask" aria-hidden="true">
          <el-icon><VideoPlay /></el-icon>
        </span>
      </button>

      <div class="identity-info">
        <div class="title-line">
          <h1 class="hero-name">{{ vup.name }}</h1>
        </div>

        <div v-if="vup.isLiving || vup.hasMonitor" class="status-badges">
          <span v-if="vup.isLiving" class="badge badge-live">
            <span class="live-dot" aria-hidden="true"></span>
            直播中
          </span>
          <span v-if="vup.hasMonitor" class="badge badge-monitor">
            <el-icon aria-hidden="true"><DataLine /></el-icon>
            弹幕监控
          </span>
        </div>

        <div v-if="metaItems.length > 0" class="meta-line">
          <template v-for="(item, index) in metaItems" :key="item.label">
            <span v-if="index > 0" class="meta-sep" aria-hidden="true">·</span>
            <span class="meta-item">
              <span class="meta-label">{{ item.label }}</span>
              <span class="meta-value dm-num">{{ item.value }}</span>
            </span>
          </template>
        </div>
      </div>
    </div>

    <div class="hero-actions">
      <a
        :href="vup.livestreamUrl"
        target="_blank"
        rel="noopener noreferrer"
        class="cta-primary"
        :class="{ 'is-live': vup.isLiving }"
        :aria-label="`进入 ${vup.name} 的 B 站直播间`"
      >
        <el-icon aria-hidden="true"><VideoPlay /></el-icon>
        <span>{{ vup.isLiving ? '进入直播间' : '前往直播间' }}</span>
      </a>

      <div class="cta-secondary-group">
        <button
          v-if="vup.hasMonitor"
          type="button"
          class="cta-btn"
          aria-label="查看弹幕历史"
          @click="emit('navigate', 'danmaku')"
        >
          <el-icon aria-hidden="true"><ChatDotRound /></el-icon>
          <span>弹幕历史</span>
        </button>

        <button
          v-if="vup.hasMonitor"
          type="button"
          class="cta-btn"
          aria-label="查看点歌历史"
          @click="emit('navigate', 'songs')"
        >
          <el-icon aria-hidden="true"><Headset /></el-icon>
          <span>点歌历史</span>
        </button>

        <a
          :href="vup.homepageUrl"
          target="_blank"
          rel="noopener noreferrer"
          class="cta-btn"
          aria-label="访问 B 站个人主页"
        >
          <el-icon aria-hidden="true"><User /></el-icon>
          <span>B站主页</span>
        </a>

        <a
          v-if="vup.playlistUrl"
          :href="vup.playlistUrl"
          target="_blank"
          rel="noopener noreferrer"
          class="cta-btn"
          aria-label="查看主播歌单"
        >
          <el-icon aria-hidden="true"><Promotion /></el-icon>
          <span>歌单</span>
        </a>
      </div>
    </div>
  </section>
</template>

<script setup lang="ts">
import { computed } from 'vue';
import type { VupInfo } from '../../api/danmaku';
import {
  ChatDotRound,
  DataLine,
  Headset,
  Promotion,
  User,
  VideoPlay
} from '@element-plus/icons-vue';

const props = defineProps<{
  vup: VupInfo;
}>();

const emit = defineEmits<{
  (e: 'navigate', type: 'danmaku' | 'songs'): void;
  (e: 'open-live'): void;
}>();

const formatNumber = (n: number): string => {
  if (n >= 10000) return `${(n / 10000).toFixed(1)}万`;
  return n.toLocaleString('zh-CN');
};

const formatRelativeTime = (ts: number): string => {
  const diff = Date.now() - ts;
  if (diff < 0) return '刚刚';
  const d = Math.floor(diff / 86_400_000);
  if (d === 0) return '今天';
  if (d === 1) return '昨天';
  if (d < 30) return `${d}天前`;
  if (d < 365) return `${Math.floor(d / 30)}个月前`;
  return `${Math.floor(d / 365)}年前`;
};

const metaItems = computed(() => {
  const items: { label: string; value: string }[] = [];
  if (props.vup.followers != null) {
    items.push({ label: '粉丝', value: formatNumber(props.vup.followers) });
  }
  if (props.vup.guardNum != null) {
    items.push({ label: '舰长', value: props.vup.guardNum.toLocaleString('zh-CN') });
  }
  if (props.vup.videoCount != null) {
    items.push({ label: '视频', value: props.vup.videoCount.toLocaleString('zh-CN') });
  }
  if (props.vup.lastLiveTime) {
    items.push({ label: '最近直播', value: formatRelativeTime(props.vup.lastLiveTime) });
  }
  return items;
});
</script>

<style scoped>
.vup-hero {
  display: flex;
  align-items: flex-end;
  justify-content: space-between;
  gap: var(--dm-space-6);
  padding: var(--dm-space-4) 0 var(--dm-space-6);
}

.hero-identity {
  display: flex;
  align-items: center;
  gap: var(--dm-space-5);
  min-width: 0;
  flex: 1;
}

.avatar-btn {
  position: relative;
  width: 112px;
  height: 112px;
  padding: 0;
  border-radius: 50%;
  border: 2px solid rgba(255, 255, 255, 0.24);
  background: rgba(16, 16, 22, 0.4);
  overflow: hidden;
  cursor: pointer;
  flex-shrink: 0;
  box-shadow: 0 12px 32px rgba(0, 0, 0, 0.35);
  transition: transform 180ms var(--dm-ease), border-color 180ms var(--dm-ease);
}

.avatar-btn.is-living {
  border-color: var(--dm-live);
  box-shadow: 0 0 0 4px var(--dm-live-soft), 0 12px 32px rgba(0, 0, 0, 0.38);
}

.avatar-btn:hover {
  transform: translateY(-1px) scale(1.03);
  border-color: rgba(255, 255, 255, 0.55);
}

.avatar-btn.is-living:hover {
  border-color: var(--dm-live);
}

.hero-avatar {
  width: 100%;
  height: 100%;
  object-fit: cover;
  display: block;
}

.avatar-hover-mask {
  position: absolute;
  inset: 0;
  background: rgba(8, 8, 12, 0.52);
  display: flex;
  align-items: center;
  justify-content: center;
  color: var(--dm-on-media-1);
  font-size: 32px;
  opacity: 0;
  transition: opacity 180ms var(--dm-ease);
}

.avatar-btn:hover .avatar-hover-mask,
.avatar-btn:focus-visible .avatar-hover-mask {
  opacity: 1;
}

.identity-info {
  display: flex;
  flex-direction: column;
  gap: var(--dm-space-2);
  min-width: 0;
}

.hero-name {
  margin: 0;
  font-size: var(--dm-fs-3xl);
  font-weight: 700;
  line-height: 1.12;
  letter-spacing: -0.02em;
  color: var(--dm-on-media-1);
  text-shadow: 0 2px 14px rgba(0, 0, 0, 0.35);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.status-badges {
  display: flex;
  align-items: center;
  gap: var(--dm-space-2);
  flex-wrap: wrap;
}

.badge {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  height: 26px;
  padding: 0 10px;
  border-radius: 999px;
  font-size: var(--dm-fs-xs);
  font-weight: 600;
  letter-spacing: 0.01em;
}

.badge-live {
  background: var(--dm-live-soft);
  color: #ff9a9a;
  border: 1px solid rgba(255, 92, 92, 0.36);
}

.badge-monitor {
  background: var(--dm-monitor-soft);
  color: #8ee5b0;
  border: 1px solid rgba(95, 211, 141, 0.32);
}

.live-dot {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: var(--dm-live);
  box-shadow: 0 0 8px var(--dm-live);
  animation: dmLivePulse 1.4s ease-in-out infinite;
}

@keyframes dmLivePulse {
  0%, 100% { opacity: 1; transform: scale(1); }
  50% { opacity: 0.45; transform: scale(1.3); }
}

.meta-line {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: var(--dm-space-2);
  margin-top: 2px;
  font-size: var(--dm-fs-md);
  color: var(--dm-on-media-2);
}

.meta-item {
  display: inline-flex;
  align-items: baseline;
  gap: 5px;
}

.meta-label {
  color: var(--dm-on-media-3);
  font-size: var(--dm-fs-sm);
}

.meta-value {
  color: var(--dm-on-media-1);
  font-weight: 600;
}

.meta-sep {
  color: var(--dm-on-media-3);
  user-select: none;
}

/* ===== Actions ===== */
.hero-actions {
  display: flex;
  flex-direction: column;
  align-items: flex-end;
  gap: var(--dm-space-3);
  flex-shrink: 0;
}

.cta-primary {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  gap: var(--dm-space-2);
  height: 42px;
  padding: 0 20px;
  border-radius: var(--dm-radius-md);
  background: var(--dm-accent);
  color: #ffffff;
  font-size: var(--dm-fs-md);
  font-weight: 600;
  text-decoration: none;
  border: 1px solid rgba(255, 255, 255, 0.14);
  box-shadow: 0 8px 20px rgba(251, 114, 153, 0.28);
  transition: transform 180ms var(--dm-ease), background-color 180ms var(--dm-ease), box-shadow 180ms var(--dm-ease);
}

.cta-primary:hover {
  transform: translateY(-1px);
  background: #ff82a6;
  box-shadow: 0 10px 24px rgba(251, 114, 153, 0.38);
}

.cta-primary.is-live {
  background: var(--dm-live);
  box-shadow: 0 8px 22px rgba(255, 92, 92, 0.36);
}

.cta-primary.is-live:hover {
  background: #ff7070;
  box-shadow: 0 10px 26px rgba(255, 92, 92, 0.48);
}

.cta-primary .el-icon {
  font-size: 18px;
}

.cta-secondary-group {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  justify-content: flex-end;
  gap: var(--dm-space-2);
}

.cta-btn {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  gap: 6px;
  height: 36px;
  padding: 0 14px;
  border-radius: var(--dm-radius-md);
  background: var(--dm-glass-bg);
  backdrop-filter: blur(var(--dm-glass-blur));
  -webkit-backdrop-filter: blur(var(--dm-glass-blur));
  border: 1px solid var(--dm-glass-border);
  color: var(--dm-on-media-1);
  font-size: var(--dm-fs-sm);
  font-weight: 500;
  font-family: inherit;
  text-decoration: none;
  cursor: pointer;
  transition: transform 180ms var(--dm-ease), background-color 180ms var(--dm-ease), border-color 180ms var(--dm-ease);
  white-space: nowrap;
}

.cta-btn:hover {
  transform: translateY(-1px);
  background: var(--dm-glass-bg-hover);
  border-color: var(--dm-glass-border-strong);
}

.cta-btn .el-icon {
  font-size: 15px;
  color: var(--dm-on-media-2);
}

.cta-btn:hover .el-icon {
  color: var(--dm-accent);
}

/* Tablet */
@media (max-width: 1024px) {
  .vup-hero {
    flex-direction: column;
    align-items: flex-start;
    gap: var(--dm-space-4);
  }

  .hero-actions {
    width: 100%;
    align-items: flex-start;
  }

  .cta-secondary-group {
    justify-content: flex-start;
  }
}

/* Mobile */
@media (max-width: 767px) {
  .vup-hero {
    padding: var(--dm-space-2) 0 var(--dm-space-4);
    gap: var(--dm-space-4);
  }

  .hero-identity {
    gap: var(--dm-space-3);
    width: 100%;
  }

  .avatar-btn {
    width: 72px;
    height: 72px;
  }

  .hero-name {
    font-size: 24px;
  }

  .meta-line {
    font-size: var(--dm-fs-xs);
    gap: 6px;
  }

  .hero-actions {
    width: 100%;
    gap: var(--dm-space-2);
  }

  .cta-primary {
    width: 100%;
    height: 40px;
  }

  .cta-secondary-group {
    width: 100%;
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
    gap: var(--dm-space-2);
  }

  .cta-btn {
    width: 100%;
    height: 38px;
    backdrop-filter: none;
    -webkit-backdrop-filter: none;
    background: rgba(20, 20, 26, 0.72);
  }
}
</style>
