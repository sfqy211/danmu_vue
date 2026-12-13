<template>
  <div ref="scrollRef" class="vup-list-page" @scroll.passive="handleScroll">
    <TopNav :scrolled="isScrolled" />

    <main class="vup-list-container">
      <div class="list-container">
        <!-- Header & Controls -->
        <header class="list-header">
          <div class="header-top">
            <div class="title-group">
              <h1 class="list-title">VUP 列表</h1>
              <span class="list-count dm-num">{{ filteredVups.length }}</span>
            </div>

            <div class="search-bar">
              <el-input
                v-model="searchQuery"
                placeholder="搜索 UID 或名字"
                clearable
                :prefix-icon="Search"
              />
            </div>
          </div>

          <div class="filter-chips" role="tablist" aria-label="主播状态筛选">
            <button
              type="button"
              class="filter-chip"
              :class="{ active: activeFilter === 'all' }"
              role="tab"
              :aria-selected="activeFilter === 'all'"
              @click="activeFilter = 'all'"
            >
              <span>全部</span>
              <span class="chip-count dm-num">{{ vups.length }}</span>
            </button>

            <button
              type="button"
              class="filter-chip"
              :class="{ active: activeFilter === 'living' }"
              role="tab"
              :aria-selected="activeFilter === 'living'"
              @click="activeFilter = 'living'"
            >
              <span class="chip-dot dot-live" aria-hidden="true"></span>
              <span>直播中</span>
              <span class="chip-count dm-num">{{ livingCount }}</span>
            </button>

            <button
              type="button"
              class="filter-chip"
              :class="{ active: activeFilter === 'monitor' }"
              role="tab"
              :aria-selected="activeFilter === 'monitor'"
              @click="activeFilter = 'monitor'"
            >
              <span class="chip-dot dot-monitor" aria-hidden="true"></span>
              <span>弹幕监控</span>
              <span class="chip-count dm-num">{{ monitorCount }}</span>
            </button>
          </div>
        </header>

        <!-- VUP Grid -->
        <div v-if="filteredVups.length > 0" class="streamer-grid">
          <button
            v-for="artist in filteredVups"
            :key="artist.uid"
            type="button"
            class="streamer-item"
            :class="{
              'is-living': artist.isLiving,
              'is-selected': store.currentVup?.uid === artist.uid
            }"
            :aria-label="`进入 ${artist.name} 的主页`"
            @pointerenter="prefetchArtist(artist)"
            @focus="prefetchArtist(artist)"
            @click="selectStreamer(artist.uid)"
          >
            <span class="avatar-ring" :class="{ 'is-living': artist.isLiving }">
              <img :src="artist.avatarUrl" :alt="artist.name" class="streamer-avatar" loading="lazy" />
            </span>

            <span class="streamer-info">
              <span class="streamer-name">{{ artist.name }}</span>
              <span class="streamer-sub" :class="getSubClass(artist)">
                <span v-if="artist.isLiving" class="live-dot" aria-hidden="true"></span>
                <span>{{ getSubtitle(artist) }}</span>
              </span>
            </span>

            <span
              v-if="artist.hasMonitor"
              class="monitor-indicator"
              :class="{ 'is-living': artist.isLiving }"
              :title="artist.isLiving ? '直播中 · 已开启监控' : '已开启弹幕监控'"
              aria-hidden="true"
            >
              <el-icon><DataLine /></el-icon>
            </span>
          </button>
        </div>

        <div v-else class="empty-state">
          <el-empty
            :description="
              store.vupLoading
                ? '正在加载 VUP 列表...'
                : searchQuery || activeFilter !== 'all'
                  ? '未找到匹配的 VUP'
                  : '暂无可展示的 VUP'
            "
          />
        </div>
      </div>
    </main>
  </div>
</template>

<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { useRouter } from 'vue-router';
import TopNav from './TopNav.vue';
import { DataLine, Search } from '@element-plus/icons-vue';
import { useDanmakuStore } from '../stores/danmakuStore';
import type { VupInfo } from '../api/danmaku';
import { prefetchStageTheme } from '../composables/useStageTheme';
import { prefetchVupSessions } from '../composables/useVupSessions';

const prefetchArtist = (artist: VupInfo) => {
  prefetchStageTheme(artist);
  prefetchVupSessions(artist);
};

type FilterType = 'all' | 'living' | 'monitor';

const router = useRouter();
const store = useDanmakuStore();

const scrollRef = ref<HTMLElement | null>(null);
const isScrolled = ref(false);
const searchQuery = ref('');
const activeFilter = ref<FilterType>('all');

const handleScroll = () => {
  const el = scrollRef.value;
  isScrolled.value = el ? el.scrollTop > 8 : false;
};

const vups = computed(() => store.vups);
const livingCount = computed(() => vups.value.filter(v => v.isLiving).length);
const monitorCount = computed(() => vups.value.filter(v => v.hasMonitor).length);

const filteredVups = computed(() => {
  const q = searchQuery.value.trim().toLowerCase();

  return vups.value
    .filter(v => {
      if (activeFilter.value === 'living' && !v.isLiving) return false;
      if (activeFilter.value === 'monitor' && !v.hasMonitor) return false;
      if (!q) return true;
      return v.name.toLowerCase().includes(q) || v.uid.includes(q);
    })
    .sort((a, b) => {
      if (a.isLiving !== b.isLiving) return a.isLiving ? -1 : 1;
      if (a.hasMonitor !== b.hasMonitor) return a.hasMonitor ? -1 : 1;
      return a.name.localeCompare(b.name, 'zh-CN');
    });
});

const formatRelativeTime = (ts: number): string => {
  const diff = Date.now() - ts;
  if (diff < 0) return '刚刚';
  const d = Math.floor(diff / 86_400_000);
  if (d === 0) return '今天';
  if (d === 1) return '昨天';
  if (d < 30) return `${d} 天前`;
  if (d < 365) return `${Math.floor(d / 30)} 个月前`;
  return `${Math.floor(d / 365)} 年前`;
};

const getSubtitle = (artist: VupInfo): string => {
  if (artist.isLiving) return '直播中';
  if (artist.lastLiveTime) return `最近直播 ${formatRelativeTime(artist.lastLiveTime)}`;
  return artist.hasMonitor ? '弹幕监控中' : '未开启监控';
};

const getSubClass = (artist: VupInfo) => ({
  'is-live': artist.isLiving,
  'is-muted': !artist.isLiving && !artist.hasMonitor
});

onMounted(() => {
  store.loadVups();
});

const selectStreamer = (uid: string) => {
  store.setCurrentVup(uid);
  router.replace('/');
};
</script>

<style scoped>
.vup-list-page {
  height: 100%;
  width: 100%;
  position: relative;
  overflow-y: auto;
  overflow-x: hidden;
  -webkit-overflow-scrolling: touch;
}

.vup-list-container {
  position: relative;
  z-index: 2;
  width: 100%;
  max-width: var(--dm-content-max);
  margin: 0 auto;
  padding: 76px var(--dm-space-6) var(--dm-space-7);
  box-sizing: border-box;
  min-height: 100%;
}

.list-container {
  display: flex;
  flex-direction: column;
  gap: var(--dm-space-5);
  width: 100%;
}

/* ===== Header ===== */
.list-header {
  display: flex;
  flex-direction: column;
  gap: var(--dm-space-4);
}

.header-top {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--dm-space-4);
  flex-wrap: wrap;
}

.title-group {
  display: flex;
  align-items: center;
  gap: var(--dm-space-3);
}

.list-title {
  font-size: var(--dm-fs-xl);
  font-weight: 600;
  color: var(--dm-on-media-1);
  margin: 0;
  letter-spacing: -0.01em;
}

.list-count {
  font-size: var(--dm-fs-xs);
  font-weight: 600;
  background: var(--dm-glass-bg);
  border: 1px solid var(--dm-glass-border);
  padding: 3px 10px;
  border-radius: 999px;
  color: var(--dm-on-media-2);
}

/* Filter chips */
.filter-chips {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: var(--dm-space-2);
}

.filter-chip {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  height: 34px;
  padding: 0 14px;
  border-radius: 999px;
  border: 1px solid var(--dm-glass-border);
  background: var(--dm-glass-bg);
  backdrop-filter: blur(12px);
  -webkit-backdrop-filter: blur(12px);
  color: var(--dm-on-media-2);
  font-family: inherit;
  font-size: var(--dm-fs-sm);
  font-weight: 500;
  cursor: pointer;
  transition: background-color 180ms var(--dm-ease),
    border-color 180ms var(--dm-ease),
    color 180ms var(--dm-ease),
    transform 180ms var(--dm-ease);
}

.filter-chip:hover {
  background: var(--dm-glass-bg-hover);
  border-color: var(--dm-glass-border-strong);
  color: var(--dm-on-media-1);
  transform: translateY(-1px);
}

.filter-chip.active {
  background: var(--dm-accent-soft);
  border-color: rgba(251, 114, 153, 0.45);
  color: var(--dm-on-media-1);
}

.chip-dot {
  width: 6px;
  height: 6px;
  border-radius: 50%;
}

.dot-live {
  background: var(--dm-live);
}

.dot-monitor {
  background: var(--dm-monitor);
}

.chip-count {
  font-size: var(--dm-fs-xs);
  color: var(--dm-on-media-3);
}

.filter-chip.active .chip-count {
  color: var(--dm-accent);
}

/* Search Bar */
.search-bar {
  width: 260px;
}

.search-bar :deep(.el-input__wrapper) {
  background: var(--dm-glass-bg);
  border: 1px solid var(--dm-glass-border);
  border-radius: var(--dm-radius-md);
  box-shadow: none;
  backdrop-filter: blur(12px);
  -webkit-backdrop-filter: blur(12px);
}

.search-bar :deep(.el-input__wrapper:hover),
.search-bar :deep(.el-input__wrapper.is-focus) {
  border-color: var(--dm-glass-border-strong);
  box-shadow: none;
}

.search-bar :deep(.el-input__inner) {
  color: var(--dm-on-media-1);
}

.search-bar :deep(.el-input__inner::placeholder) {
  color: var(--dm-on-media-3);
}

.search-bar :deep(.el-input__prefix .el-icon),
.search-bar :deep(.el-input__suffix .el-icon) {
  color: var(--dm-on-media-2);
}

/* ===== Grid ===== */
.streamer-grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(240px, 1fr));
  gap: var(--dm-space-3);
}

.streamer-item {
  position: relative;
  display: flex;
  align-items: center;
  gap: var(--dm-space-3);
  padding: 12px 14px;
  background: var(--dm-glass-bg);
  border: 1px solid var(--dm-glass-border);
  border-radius: var(--dm-radius-lg);
  backdrop-filter: blur(var(--dm-glass-blur));
  -webkit-backdrop-filter: blur(var(--dm-glass-blur));
  box-shadow: 0 4px 16px rgba(0, 0, 0, 0.16);
  color: var(--dm-on-media-1);
  font-family: inherit;
  text-align: left;
  cursor: pointer;
  min-width: 0;
  transition: transform 180ms var(--dm-ease),
    background-color 180ms var(--dm-ease),
    border-color 180ms var(--dm-ease),
    box-shadow 180ms var(--dm-ease);
}

.streamer-item:hover {
  background: var(--dm-glass-bg-hover);
  border-color: var(--dm-glass-border-strong);
  transform: translateY(-1px);
  box-shadow: 0 8px 24px rgba(0, 0, 0, 0.24);
}

.streamer-item.is-selected {
  border-color: rgba(251, 114, 153, 0.45);
}

.avatar-ring {
  width: 48px;
  height: 48px;
  border-radius: 50%;
  padding: 2px;
  border: 1.5px solid rgba(255, 255, 255, 0.18);
  flex-shrink: 0;
  transition: border-color 180ms var(--dm-ease);
}

.avatar-ring.is-living {
  border-color: var(--dm-live);
  animation: dmLivingRing 2s ease-in-out infinite;
}

@keyframes dmLivingRing {
  0%, 100% {
    box-shadow: 0 0 0 0 rgba(255, 92, 92, 0.45);
  }
  50% {
    box-shadow: 0 0 0 4px rgba(255, 92, 92, 0.12);
  }
}

.streamer-avatar {
  width: 100%;
  height: 100%;
  border-radius: 50%;
  object-fit: cover;
  display: block;
}

.streamer-info {
  display: flex;
  flex-direction: column;
  gap: 4px;
  flex: 1;
  min-width: 0;
}

.streamer-name {
  font-size: 15px;
  font-weight: 600;
  color: var(--dm-on-media-1);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.streamer-sub {
  display: inline-flex;
  align-items: center;
  gap: 5px;
  font-size: var(--dm-fs-xs);
  color: var(--dm-on-media-2);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.streamer-sub.is-live {
  color: #ff8e8e;
  font-weight: 600;
}

.streamer-sub.is-muted {
  color: var(--dm-on-media-3);
}

.live-dot {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: var(--dm-live);
  flex-shrink: 0;
}

.monitor-indicator {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 26px;
  height: 26px;
  border-radius: 50%;
  background: var(--dm-monitor-soft);
  border: 1px solid rgba(95, 211, 141, 0.3);
  color: var(--dm-monitor);
  flex-shrink: 0;
}

.monitor-indicator.is-living {
  background: var(--dm-live-soft);
  border-color: rgba(255, 92, 92, 0.35);
  color: #ff8e8e;
}

.monitor-indicator .el-icon {
  font-size: 14px;
}

.empty-state {
  min-height: 260px;
  display: flex;
  align-items: center;
  justify-content: center;
}

@media (max-width: 1199px) {
  .vup-list-container {
    padding: 72px var(--dm-space-5) var(--dm-space-6);
  }
}

@media (max-width: 767px) {
  .vup-list-container {
    padding: 66px var(--dm-space-4) var(--dm-space-6);
  }

  .search-bar {
    width: 100%;
  }

  .filter-chip,
  .search-bar :deep(.el-input__wrapper),
  .streamer-item {
    backdrop-filter: none;
    -webkit-backdrop-filter: none;
    background: rgba(20, 20, 26, 0.72);
  }

  .filter-chip.active {
    background: rgba(251, 114, 153, 0.24);
  }

  .streamer-grid {
    grid-template-columns: 1fr;
  }
}
</style>
