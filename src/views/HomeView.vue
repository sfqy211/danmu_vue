<template>
  <div ref="scrollContainerRef" class="home-container" @scroll.passive="handleScroll">
    <TopNav :scrolled="isScrolled" />

    <main class="home-main">
      <template v-if="currentVupData">
        <Transition name="hero-fade" mode="out-in">
          <VupHero
            :key="currentVupData.uid"
            :vup="currentVupData"
            @navigate="handleNavigate"
            @open-live="openLivestream(currentVupData.livestreamUrl)"
          />
        </Transition>

        <div
          class="dashboard-grid"
          :class="{ 'no-monitor-grid': !currentVupData.hasMonitor }"
        >
          <!-- Left 8 columns -->
          <div class="col-main panel-enter" style="--enter-delay: 40ms">
            <RecentSessions
              v-if="currentVupData.hasMonitor"
              :sessions="sessions"
              :latest-summary="latestSummary"
              :loading="sessionsLoading"
              :live-session-id="liveSessionId"
              :limit="isMobile ? 5 : 8"
              variant="glass"
              @select="handleSelectSession"
              @view-all="handleNavigate('danmaku')"
            />

            <GlassPanel v-else title="弹幕监控状态" class="no-monitor-panel">
              <div class="no-monitor-body">
                <div class="no-monitor-icon" aria-hidden="true">
                  <el-icon><DataLine /></el-icon>
                </div>
                <div class="no-monitor-text">
                  <h3>暂未开启弹幕监控</h3>
                  <p>当前主播尚未接入自动弹幕录制，你可以直接前往 B 站直播间或个人主页关注最新动态。</p>
                </div>
                <div class="no-monitor-actions">
                  <a
                    :href="currentVupData.livestreamUrl"
                    target="_blank"
                    rel="noopener noreferrer"
                    class="notice-btn notice-btn-primary"
                  >
                    <el-icon aria-hidden="true"><VideoPlay /></el-icon>
                    <span>前往直播间</span>
                  </a>
                  <a
                    :href="currentVupData.homepageUrl"
                    target="_blank"
                    rel="noopener noreferrer"
                    class="notice-btn"
                  >
                    <el-icon aria-hidden="true"><User /></el-icon>
                    <span>B站主页</span>
                  </a>
                </div>
              </div>
            </GlassPanel>
          </div>

          <!-- Right 4 columns -->
          <div
            class="col-side"
            :class="{ 'has-two-panels': currentVupData.hasMonitor }"
          >
            <div
              v-if="currentVupData.hasMonitor"
              class="panel-enter"
              style="--enter-delay: 80ms"
            >
              <LiveOverview :stats="stats" :loading="sessionsLoading" />
            </div>

            <div class="panel-enter" style="--enter-delay: 120ms">
              <OtherVups
                :vups="store.vups"
                :current-uid="currentVupData.uid"
                @select="handleSwitchVup"
                @view-all="router.push('/vup-list')"
              />
            </div>
          </div>
        </div>
      </template>

      <div v-else class="empty-state">
        <el-empty :description="store.vupLoading ? '正在加载主页数据...' : '暂无可展示的 VUP'" />
      </div>
    </main>
  </div>
</template>

<script setup lang="ts">
import { computed, onMounted, onUnmounted, reactive, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import { DataLine, User, VideoPlay } from '@element-plus/icons-vue';
import TopNav from '../components/TopNav.vue';
import GlassPanel from '../components/ui/GlassPanel.vue';
import VupHero from '../components/home/VupHero.vue';
import RecentSessions from '../components/home/RecentSessions.vue';
import LiveOverview from '../components/home/LiveOverview.vue';
import OtherVups from '../components/home/OtherVups.vue';
import { useDanmakuStore } from '../stores/danmakuStore';
import { getVup, type SessionInfo, type VupInfo } from '../api/danmaku';
import { useVupSessions } from '../composables/useVupSessions';
import { useSessionSummary } from '../composables/useSessionSummary';

const router = useRouter();
const store = useDanmakuStore();

const scrollContainerRef = ref<HTMLElement | null>(null);
const isScrolled = ref(false);

const handleScroll = () => {
  const el = scrollContainerRef.value;
  isScrolled.value = el ? el.scrollTop > 8 : false;
};

const mql = window.matchMedia('(max-width: 767px)');
const isMobile = ref(mql.matches);
const updateMobile = (e: MediaQueryListEvent) => {
  isMobile.value = e.matches;
};

onMounted(() => {
  mql.addEventListener('change', updateMobile);
});

onUnmounted(() => {
  mql.removeEventListener('change', updateMobile);
});

// Local cache for dynamic VUP details (followers, guardNum, videoCount, lastLiveTime)
const vupDataMap = reactive<Record<string, VupInfo>>({});

const activeStreamer = computed(() => store.currentVup);

const currentVupData = computed<VupInfo | null>(() => {
  const staticData = activeStreamer.value;
  if (!staticData) return null;
  const dynamicData = vupDataMap[staticData.uid];
  return dynamicData ? { ...staticData, ...dynamicData } : staticData;
});

const fetchVupData = async (uid: string) => {
  if (vupDataMap[uid]) return;
  try {
    const data = await getVup(uid);
    vupDataMap[uid] = data;
  } catch (e) {
    console.error('Failed to fetch vup data:', e);
  }
};

watch(
  () => activeStreamer.value?.uid,
  (newUid) => {
    if (newUid) {
      fetchVupData(newUid);
    }
  },
  { immediate: true }
);

const {
  sessions,
  latest,
  liveSessionId,
  loading: sessionsLoading,
  stats
} = useVupSessions(currentVupData);

const latestSessionId = computed(() => latest.value?.id ?? null);
const { summary: latestSummary } = useSessionSummary(latestSessionId);

const handleNavigate = (type: 'danmaku' | 'songs') => {
  const uid = currentVupData.value?.uid;
  if (!uid) return;
  if (type === 'danmaku') {
    router.push(`/vup/${uid}`);
  } else {
    router.push(`/vup/${uid}/songs`);
  }
};

const handleSelectSession = (session: SessionInfo) => {
  const uid = currentVupData.value?.uid;
  if (!uid) return;
  store.loadSession(session);
  router.push({
    name: 'streamer-danmaku',
    params: { uid },
    query: { session: String(session.id) }
  });
};

const handleSwitchVup = (uid: string) => {
  store.setCurrentVup(uid);
  scrollContainerRef.value?.scrollTo({ top: 0, behavior: 'smooth' });
};

const openLivestream = (url: string) => {
  if (url) window.open(url, '_blank', 'noopener,noreferrer');
};
</script>

<style scoped>
.home-container {
  height: 100%;
  width: 100%;
  position: relative;
  overflow-y: auto;
  overflow-x: hidden;
  -webkit-overflow-scrolling: touch;
}

.home-main {
  position: relative;
  z-index: 2;
  width: 100%;
  max-width: var(--dm-content-max);
  margin: 0 auto;
  padding: 76px var(--dm-space-6) var(--dm-space-7);
  box-sizing: border-box;
  min-height: 100%;
  display: flex;
  flex-direction: column;
}

.dashboard-grid {
  display: grid;
  grid-template-columns: repeat(12, minmax(0, 1fr));
  gap: var(--dm-space-5);
  align-items: start;
}

.col-main {
  grid-column: span 8;
  min-width: 0;
}

.col-side {
  grid-column: span 4;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: var(--dm-space-5);
}

/* Entrance animations */
.panel-enter {
  animation: dmPanelIn 280ms var(--dm-ease) both;
  animation-delay: var(--enter-delay, 0ms);
}

@keyframes dmPanelIn {
  from {
    opacity: 0;
    transform: translateY(8px);
  }
  to {
    opacity: 1;
    transform: translateY(0);
  }
}

.hero-fade-enter-active,
.hero-fade-leave-active {
  transition: opacity 200ms var(--dm-ease), transform 200ms var(--dm-ease);
}

.hero-fade-enter-from {
  opacity: 0;
  transform: translateY(6px);
}

.hero-fade-leave-to {
  opacity: 0;
  transform: translateY(-4px);
}

/* No-monitor notice card */
.no-monitor-body {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: var(--dm-space-4);
  padding: var(--dm-space-3) 0 var(--dm-space-2);
}

.no-monitor-icon {
  width: 48px;
  height: 48px;
  border-radius: var(--dm-radius-md);
  background: rgba(255, 255, 255, 0.06);
  border: 1px solid var(--dm-glass-border);
  display: flex;
  align-items: center;
  justify-content: center;
  font-size: 22px;
  color: var(--dm-on-media-2);
}

.no-monitor-text h3 {
  margin: 0 0 6px;
  font-size: var(--dm-fs-lg);
  font-weight: 600;
  color: var(--dm-on-media-1);
}

.no-monitor-text p {
  margin: 0;
  font-size: var(--dm-fs-md);
  line-height: 1.6;
  color: var(--dm-on-media-2);
  max-width: 520px;
}

.no-monitor-actions {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: var(--dm-space-3);
}

.notice-btn {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  height: 38px;
  padding: 0 16px;
  border-radius: var(--dm-radius-md);
  background: rgba(255, 255, 255, 0.08);
  border: 1px solid var(--dm-glass-border);
  color: var(--dm-on-media-1);
  font-size: var(--dm-fs-sm);
  font-weight: 500;
  text-decoration: none;
  transition: transform 180ms var(--dm-ease), background-color 180ms var(--dm-ease), border-color 180ms var(--dm-ease);
}

.notice-btn:hover {
  transform: translateY(-1px);
  background: var(--dm-glass-bg-hover);
  border-color: var(--dm-glass-border-strong);
}

.notice-btn-primary {
  background: var(--dm-accent-soft);
  border-color: rgba(251, 114, 153, 0.35);
  color: #ffb3c9;
}

.notice-btn-primary:hover {
  background: rgba(251, 114, 153, 0.24);
  border-color: rgba(251, 114, 153, 0.55);
}

.empty-state {
  flex: 1;
  display: flex;
  align-items: center;
  justify-content: center;
}

/* Tablet: 768px - 1199px */
@media (max-width: 1199px) {
  .home-main {
    padding: 72px var(--dm-space-5) var(--dm-space-6);
  }

  .dashboard-grid {
    grid-template-columns: 1fr;
  }

  .col-main,
  .col-side {
    grid-column: span 1;
  }

  .col-side.has-two-panels {
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
    gap: var(--dm-space-5);
    align-items: start;
  }
}

/* Mobile: < 768px */
@media (max-width: 767px) {
  .home-main {
    padding: 66px var(--dm-space-4) var(--dm-space-6);
  }

  .dashboard-grid {
    gap: var(--dm-space-4);
  }

  .col-side.has-two-panels {
    grid-template-columns: 1fr;
    gap: var(--dm-space-4);
  }
}
</style>
