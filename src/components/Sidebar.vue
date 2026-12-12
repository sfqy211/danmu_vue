<template>
  <div class="sidebar-container" :class="{ collapsed: store.isSidebarCollapsed }">
    <div class="sidebar-header">
      <el-button 
        class="collapse-btn" 
        :icon="store.isSidebarCollapsed ? Expand : Fold" 
        link 
        @click="store.toggleSidebar"
      />
      <transition name="fade">
        <div class="header-content" v-show="!store.isSidebarCollapsed">
          <h3>直播回放列表</h3>
          <div class="session-count" v-show="selectedStreamer">
            <span class="current">{{ sessions.length }}</span>
            <span class="separator">/</span>
            <span class="total">{{ totalSessions }}</span>
          </div>
          <el-button 
            class="refresh-btn" 
            :icon="Refresh" 
            link 
            @click="handleRefresh"
          />
        </div>
      </transition>
    </div>
    
    <Teleport to="#header-dynamic-actions" :disabled="isMobile" v-if="isMountedFlag">
      <div class="sidebar-filter-wrapper" v-show="(!store.isSidebarCollapsed || !isMobile) && !isStreamerMode">
        <el-select 
          v-model="selectedStreamer" 
          placeholder="选择主播" 
          clearable 
          @change="handleStreamerChange" 
          class="streamer-select"
          :size="isMobile ? 'default' : 'default'"
        >
          <el-option
            v-for="streamer in streamers"
            :key="streamer.user_name"
            :label="streamer.user_name"
            :value="streamer.user_name"
          />
        </el-select>
      </div>
    </Teleport>

    <div class="filter-section" v-show="!store.isSidebarCollapsed && selectedStreamer">
      <div class="filter-row">
        <div class="filter-item-wrapper time-range-wrapper">
          <el-select 
            v-model="timeRange" 
            placeholder="范围"
            size="small"
            @change="handleTimeRangeChange"
            class="time-range-select"
          >
            <el-option label="最近7天" value="7d" />
            <el-option label="最近30天" value="30d" />
            <el-option label="最近180天" value="180d" />
            <el-option label="最近365天" value="365d" />
            <el-option-group label="按年份选择">
              <el-option 
                v-for="year in availableYears" 
                :key="year" 
                :label="`${year}年`" 
                :value="`year-${year}`"
              />
            </el-option-group>
          </el-select>
        </div>
        
        <div class="filter-item-wrapper date-picker-wrapper">
          <el-date-picker
            v-model="customDate"
            type="date"
            placeholder="选择具体日期"
            size="small"
            @change="handleCustomDateChange"
            class="date-picker"
            :clearable="true"
          />
        </div>
      </div>
      

    </div>

    <div class="session-list" v-show="!store.isSidebarCollapsed">
      <div v-if="!selectedStreamer" class="empty-list-tip">
        <el-empty description="请选择主播以查看回放列表" :image-size="60" />
      </div>
      <template v-else>
        <div 
          v-for="session in sessions" 
          :key="session.id"
          class="session-item"
          :class="{ active: activeSessionId === session.id.toString() }"
          @click="handleSelect(session)"
        >
          <div class="session-title" :title="session.title">{{ session.title || '无标题' }}</div>
          <div class="session-meta">
            <span class="user-name">{{ session.user_name }}</span>
            <span class="start-time">{{ formatTime(session.start_time) }}</span>
          </div>
        </div>
      </template>
    </div>
    
    <!-- Collapsed State Placeholder -->
    <div class="collapsed-placeholder" v-show="store.isSidebarCollapsed" @click="store.toggleSidebar">
      <div class="vertical-text">直播列表</div>
    </div>
  </div>
</template>

<script setup lang="ts">
import { ref, onMounted, onUnmounted, computed, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { getStreamers, getSessions, getSessionsTotal, type SessionInfo, type StreamerInfo } from '../api/danmaku';
import { useDanmakuStore } from '../stores/danmakuStore';
import { Fold, Expand, Refresh } from '@element-plus/icons-vue';

const store = useDanmakuStore();
const route = useRoute();
const router = useRouter();

const getQuerySessionId = (): string => {
  const raw = route.query.session;
  if (Array.isArray(raw)) return raw[0] ? String(raw[0]) : '';
  return raw ? String(raw) : '';
};

const streamers = ref<StreamerInfo[]>([]);
const sessions = ref<SessionInfo[]>([]);
const selectedStreamer = ref('');
const activeSessionId = ref('');
const isMobile = ref(window.innerWidth <= 768);
const isMountedFlag = ref(false);

const timeRange = ref<string>('30d');
const customDate = ref<Date | null>(null);
const totalSessions = ref(0);
const availableYears = ref<number[]>([]);

const formatTime = (ts: number) => {
  if (!Number.isFinite(ts) || ts <= 0) return '-';
  const date = new Date(ts);
  if (Number.isNaN(date.getTime())) return '-';
  return `${date.getFullYear()}/${date.getMonth() + 1}/${date.getDate()} ${date.getHours().toString().padStart(2, '0')}:${date.getMinutes().toString().padStart(2, '0')}`;
};

const fetchSessions = async () => {
  if (!selectedStreamer.value) {
    sessions.value = [];
    return;
  }
  
  const filters: any = {
    userName: selectedStreamer.value
  };
  
  if (timeRange.value) {
    const now = Date.now();
    
    if (timeRange.value === '7d') {
      filters.startTime = now - 7 * 24 * 60 * 60 * 1000;
    } else if (timeRange.value === '30d') {
      filters.startTime = now - 30 * 24 * 60 * 60 * 1000;
    } else if (timeRange.value === '180d') {
      filters.startTime = now - 180 * 24 * 60 * 60 * 1000;
    } else if (timeRange.value === '365d') {
      filters.startTime = now - 365 * 24 * 60 * 60 * 1000;
    } else if (timeRange.value.startsWith('year-')) {
      const year = parseInt(timeRange.value.split('-')[1]);
      filters.startTime = new Date(year, 0, 1).getTime();
      filters.endTime = new Date(year + 1, 0, 1).getTime();
    }
  } else if (customDate.value) {
    const selectedDate = new Date(customDate.value);
    const startOfDay = new Date(selectedDate.getFullYear(), selectedDate.getMonth(), selectedDate.getDate(), 0, 0, 0);
    const endOfDay = new Date(selectedDate.getFullYear(), selectedDate.getMonth(), selectedDate.getDate(), 23, 59, 59, 999);
    filters.startTime = startOfDay.getTime();
    filters.endTime = endOfDay.getTime();
  }
  
  try {
    sessions.value = await getSessions(filters);
  } catch (e) {
    console.error(e);
  }
};

const fetchTotalSessions = async () => {
  if (!selectedStreamer.value) {
    totalSessions.value = 0;
    return;
  }
  
  try {
    const result = await getSessionsTotal({ userName: selectedStreamer.value });
    totalSessions.value = result.total;
  } catch (e) {
    console.error(e);
  }
};

const handleStreamerChange = async () => {
  timeRange.value = '30d'; // 默认选择最近7天
  customDate.value = null;
  await Promise.all([fetchSessions(), fetchTotalSessions(), updateAvailableYears()]);
};

const handleTimeRangeChange = async () => {
  if (!timeRange.value) return;
  if (customDate.value !== null) {
    customDate.value = null;
  }
  await fetchSessions();
};

const handleCustomDateChange = async () => {
  if (!customDate.value) return;
  if (timeRange.value) {
    timeRange.value = '';
  }
  await fetchSessions();
};

const applyQuerySession = () => {
  const querySessionId = getQuerySessionId();
  if (!querySessionId) return;
  const parsedId = Number(querySessionId);
  if (!Number.isFinite(parsedId) || parsedId <= 0) return;

  activeSessionId.value = querySessionId;
  if (store.currentSession && store.currentSession.id === parsedId) {
    return;
  }

  const found = sessions.value.find(s => s.id === parsedId);
  if (found) {
    store.loadSession(found);
  } else {
    store.loadSession(parsedId);
  }
};

const syncStreamerName = async () => {
  const uid = Array.isArray(route.params.uid) ? route.params.uid[0] : route.params.uid;
  if (!uid) return;

  const vup = store.getVupByUid(uid);
  if (!vup) return;
  
  let targetName = vup.name;
  
  if (streamers.value.length > 0 && vup.roomId) {
    const backendStreamer = streamers.value.find(s => s.room_id?.toString() === vup.roomId);
    if (backendStreamer) {
      targetName = backendStreamer.user_name;
    }
  }
  
  if (selectedStreamer.value !== targetName || !sessions.value.length) {
    const querySessionId = getQuerySessionId();
    const isMatchingQuerySession = Boolean(
      querySessionId && store.currentSession && String(store.currentSession.id) === querySessionId
    );
    if (store.currentSession && store.currentSession.user_name !== targetName && !isMatchingQuerySession) {
      store.clearSession();
      activeSessionId.value = '';
    }
    
    selectedStreamer.value = targetName;
    timeRange.value = '30d'; // 默认选择最近7天
    customDate.value = null;
    await Promise.all([fetchSessions(), fetchTotalSessions(), updateAvailableYears()]);
  }

  applyQuerySession();
};

const updateAvailableYears = async () => {
  if (!selectedStreamer.value) {
    availableYears.value = [];
    return;
  }
  
  try {
    const allSessions = await getSessions({ userName: selectedStreamer.value });
    const years = new Set<number>();
    allSessions.forEach(session => {
      if (!Number.isFinite(session.start_time) || session.start_time <= 0) return;
      const year = new Date(session.start_time).getFullYear();
      if (!Number.isFinite(year)) return;
      years.add(year);
    });
    availableYears.value = Array.from(years).sort((a, b) => b - a);
  } catch (e) {
    console.error(e);
  }
};

const isStreamerMode = computed(() => !!route.params.uid);

watch(() => route.params.uid, async () => {
  await syncStreamerName();
}, { immediate: true });

watch(() => route.query.session, () => {
  applyQuerySession();
});

const handleResize = () => {
  isMobile.value = window.innerWidth <= 768;
};

const handleSelect = (session: SessionInfo) => {
  activeSessionId.value = session.id.toString();
  store.loadSession(session);
  router.replace({ query: { ...route.query, session: String(session.id) } });
  if (!store.isSidebarCollapsed) {
    store.isSidebarCollapsed = true;
  }
};

const handleRefresh = async () => {
  try {
    streamers.value = await getStreamers();
    if (selectedStreamer.value) {
      await Promise.all([fetchSessions(), fetchTotalSessions(), updateAvailableYears()]);
    }
  } catch (e) {
    console.error(e);
  }
};

onMounted(async () => {
  isMountedFlag.value = true;
  window.addEventListener('resize', handleResize);
  try {
    await store.loadVups();
    streamers.value = await getStreamers();
    await syncStreamerName();
  } catch (e) {
    console.error(e);
  }
});

onUnmounted(() => {
  window.removeEventListener('resize', handleResize);
});
</script>

<style scoped>
/* 覆盖 Element Plus 组件内部样式 */
:deep(.el-select .el-input.is-focus .el-input__wrapper) {
  box-shadow: 0 0 0 1px var(--el-color-primary) !important;
}

:deep(.el-input.is-active .el-input__wrapper),
:deep(.el-input:focus-within .el-input__wrapper) {
  box-shadow: 0 0 0 1px var(--el-color-primary) !important;
}

:deep(.el-select-dropdown__item.is-selected) {
  color: var(--el-color-primary) !important;
}

:deep(.el-select-dropdown__item:hover) {
  background-color: var(--el-color-primary-light-9) !important;
}

.sidebar-container {
  height: 100%;
  display: flex;
  flex-direction: column;
  background-color: var(--bg-secondary);
  transition: width 0.3s cubic-bezier(0.4, 0, 0.2, 1);
  width: 300px;
  overflow: hidden;
  border-right: 1px solid var(--border);
}

@media (max-width: 768px) {
  .sidebar-container {
    position: fixed;
    left: 0;
    top: 0;
    z-index: 1000;
    box-shadow: 2px 0 12px rgba(0,0,0,0.1);
  }
  .sidebar-container.collapsed {
    width: 0 !important;
    border-right: none;
  }
}

.sidebar-container.collapsed {
  width: 50px;
}

.sidebar-header {
  display: flex;
  align-items: center;
  justify-content: flex-start;
  padding: 0 16px;
  height: 60px;
  min-height: 60px;
  box-sizing: border-box;
  border-bottom: 1px solid var(--border);
  overflow: hidden;
}

.collapsed .sidebar-header {
  padding: 0;
  justify-content: center;
}

.header-content {
  display: flex;
  align-items: center;
  flex: 1;
  gap: 8px;
  overflow: hidden;
  white-space: nowrap;
}

.header-content h3 {
  margin: 0;
  font-size: 1rem;
  font-weight: 600;
  color: var(--text-primary);
  flex-shrink: 0;
}

.collapse-btn {
  font-size: 1.2rem;
  color: var(--text-secondary);
  padding: 8px;
  margin-left: -4px;
  flex-shrink: 0;
}

.collapsed .collapse-btn {
  margin-left: 0;
}

.refresh-btn {
  font-size: 1rem;
  color: var(--text-secondary);
  padding: 8px;
  margin-left: auto;
  transition: color 0.2s;
  flex-shrink: 0;
}

.refresh-btn:hover {
  color: var(--el-color-primary);
}

.filter-section {
  padding: 12px 16px;
  border-bottom: 1px solid var(--border);
}

.filter-row {
  display: flex;
  flex-direction: row;
  gap: 8px;
  margin-bottom: 8px;
  width: 100%;
  box-sizing: border-box;
}

.filter-item-wrapper {
  min-width: 0;
  display: flex;
  box-sizing: border-box;
  flex: 1;
}

.time-range-wrapper {
  /* flex: 0 0 30%; Removed to allow equal width */
}

.date-picker-wrapper {
  /* flex: 0 0 70%; Removed to allow equal width */
}

/* 确保内部组件占满宽度 */
.filter-item-wrapper :deep(.el-select),
.filter-item-wrapper :deep(.el-date-editor) {
  width: 100% !important;
}

.filter-item-wrapper :deep(.el-select__wrapper),
.filter-item-wrapper :deep(.el-input__wrapper) {
  width: 100% !important;
  box-sizing: border-box !important;
}

.session-count {
  display: flex;
  align-items: center;
  justify-content: center;
  font-size: 0.85rem;
  color: var(--text-tertiary);
  margin: 0 4px;
  flex: 1;
  text-align: center;
  min-width: 0;
  white-space: nowrap;
}

/* Fade Transition */
.fade-enter-active,
.fade-leave-active {
  transition: opacity 0.3s ease, transform 0.3s ease;
}

.fade-enter-from,
.fade-leave-to {
  opacity: 0;
  transform: translateX(-10px);
}

.session-count .current {
  color: var(--el-color-primary);
  font-weight: 600;
}

.session-count .separator {
  margin: 0 4px;
  color: var(--text-tertiary);
  opacity: 0.4;
}

.session-count .total {
  color: var(--text-secondary);
  opacity: 0.6;
}

.collapsed-placeholder {
  flex: 1;
  display: flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
}

.vertical-text {
  writing-mode: vertical-lr;
  text-orientation: mixed;
  color: var(--text-tertiary);
  letter-spacing: 4px;
  font-weight: 500;
  font-size: 0.9rem;
  opacity: 0.6;
  transition: opacity 0.2s;
}

.collapsed-placeholder:hover .vertical-text {
  opacity: 1;
  color: var(--el-color-primary);
}

.streamer-select {
  width: 100%;
}
.sidebar-filter-wrapper {
  width: 160px;
}
@media (max-width: 768px) {
  .sidebar-filter-wrapper {
    width: 100%;
    padding: 0 16px 12px;
  }
}
.streamer-select :deep(.el-select__wrapper) {
  border-radius: 8px;
  background-color: var(--bg-card);
  box-shadow: none;
  border: 1px solid var(--border);
}

.empty-list-tip {
  height: 100%;
  display: flex;
  align-items: center;
  justify-content: center;
  padding-top: 40px;
}

.empty-list-tip :deep(.el-empty__description p) {
  color: var(--text-tertiary);
  font-size: 0.85rem;
}

.session-list {
  flex: 1;
  overflow-y: auto;
  padding: 8px 0;
}

.session-item {
  padding: 12px 16px;
  cursor: pointer;
  transition: background-color 0.2s;
  border-bottom: 1px solid var(--border-light);
}

.session-item:hover {
  background-color: var(--bg-hover);
}

.session-item.active {
  background-color: var(--el-color-primary-light-9);
  border-left: 3px solid var(--el-color-primary);
  margin: 4px 12px;
  border-radius: 8px;
  padding-left: 12px;
}

.session-item.active .session-title {
  color: var(--el-color-primary);
}

:deep(.el-select .el-input.is-focus .el-input__wrapper) {
  box-shadow: 0 0 0 1px var(--el-color-primary) !important;
}

:deep(.el-input.is-active .el-input__wrapper),
:deep(.el-input:focus-within .el-input__wrapper) {
  box-shadow: 0 0 0 1px var(--el-color-primary) !important;
}

.session-title {
  font-size: 0.95rem;
  font-weight: 500;
  color: var(--text-primary);
  margin-bottom: 4px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.session-meta {
  display: flex;
  justify-content: space-between;
  align-items: center;
  font-size: 0.8rem;
  color: var(--text-secondary);
}

.user-name {
  font-weight: 500;
}

.start-time {
  /* 使用默认字体，与主播名字保持一致 */
}
</style>
