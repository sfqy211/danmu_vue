<template>
  <div class="encore-settings">
    <button class="tools" title="设置与工具" aria-label="设置与工具" @click="drawerVisible = true">
      <el-icon><Setting /></el-icon>
    </button>
    <!-- Settings Drawer -->
    <el-drawer
      v-model="drawerVisible"
      title="设置与工具"
      direction="rtl"
      size="320px"
      class="settings-drawer"
      :append-to-body="true"
    >
      <div class="drawer-content">
        <el-button v-if="store.hiddenUsers.size" @click="hiddenUsersDialogVisible = true"
          >已屏蔽用户 ({{ store.hiddenUsers.size }})</el-button
        >
        <!-- Data & Analysis -->
        <div class="drawer-section" v-if="store.currentSession">
          <div class="section-title">数据与分析</div>
          <div class="drawer-item clickable" @click="openStats">
            <div class="item-left">
              <el-icon><DataAnalysis /></el-icon>
              <span>弹幕发送统计</span>
            </div>
            <el-icon><ArrowRight /></el-icon>
          </div>
          <div class="drawer-item clickable" @click="openRevenue">
            <div class="item-left">
              <el-icon><Wallet /></el-icon>
              <span>营收统计</span>
            </div>
            <el-icon><ArrowRight /></el-icon>
          </div>
          <div class="drawer-item clickable" @click="openTimeline">
            <div class="item-left">
              <el-icon><Histogram /></el-icon>
              <span>弹幕时间轴分布</span>
            </div>
            <el-icon><ArrowRight /></el-icon>
          </div>
        </div>

        <el-divider v-if="store.currentSession" />

        <!-- Interface Settings -->
        <div class="drawer-section">
          <div class="section-title">界面设置</div>
          <div class="drawer-item">
            <div class="item-left">
              <el-icon><Moon /></el-icon>
              <span>深色模式</span>
            </div>
            <el-switch v-model="isDarkMode" @change="toggleTheme" />
          </div>
          <div class="drawer-item">
            <div class="item-left">
              <el-icon><Clock /></el-icon>
              <span>时间显示</span>
            </div>
            <el-segmented v-model="store.timeDisplayMode" :options="timeDisplayOptions" size="small" />
          </div>
          <div class="drawer-item">
            <div class="item-left">
              <el-icon><ZoomIn /></el-icon>
              <span>弹幕缩放</span>
            </div>
            <div class="zoom-control">
              <el-slider
                v-model="store.zoomLevel"
                :min="70"
                :max="160"
                :step="5"
                :format-tooltip="(val: number) => val + '%'"
                @input="(val: number) => handleZoom(val)"
                style="width: 100px"
              />
              <span class="zoom-value">{{ store.zoomLevel }}%</span>
            </div>
          </div>
          <div class="drawer-item">
            <div class="item-left">
              <el-icon><User /></el-icon>
              <span>显示头像</span>
            </div>
            <el-switch v-model="store.showAvatar" />
          </div>
          <div class="drawer-item">
            <div class="item-left">
              <el-icon><Trophy /></el-icon>
              <span>显示荣耀等级</span>
            </div>
            <el-switch v-model="store.showWealthLevel" />
          </div>
          <div class="drawer-item">
            <div class="item-left">
              <el-icon><Medal /></el-icon>
              <span>显示粉丝勋章</span>
            </div>
            <el-switch v-model="store.showFanMedal" />
          </div>
          <div class="drawer-item">
            <div class="item-left">
              <el-icon><Picture /></el-icon>
              <span>显示表情包</span>
            </div>
            <el-switch v-model="store.showEmoticon" />
          </div>
        </div>

        <el-divider />

        <!-- About & System -->
        <div class="drawer-section">
          <div class="drawer-item clickable" @click="about">
            <div class="item-left">
              <el-icon><InfoFilled /></el-icon>
              <span>关于本工具</span>
            </div>
            <el-icon><ArrowRight /></el-icon>
          </div>
          <div class="drawer-item">
            <div class="item-left">
              <el-icon><Monitor /></el-icon>
              <span>后端服务状态</span>
            </div>
            <el-icon class="status-icon" :class="recorderStatus">
              <component :is="recorderStatus === 'error' ? WarningFilled : CircleCheckFilled" />
            </el-icon>
          </div>
        </div>
      </div>

      <template #footer>
        <div class="drawer-footer">
          <p>BiliDanmu</p>
        </div>
      </template>
    </el-drawer>

    <!-- 弹窗挂到 body 后不能继承 .venue 的变量，显式复用同一份主题。 -->
    <el-dialog v-model="statsDialogVisible" title="弹幕发送统计" v-bind="statsDialog">
      <DanmakuStats v-if="statsDialogVisible" />
    </el-dialog>

    <!-- Revenue Dialog -->
    <el-dialog v-model="revenueDialogVisible" title="营收统计" v-bind="statsDialog">
      <RevenueStats v-if="revenueDialogVisible" />
    </el-dialog>

    <!-- Timeline Dialog -->
    <el-dialog v-model="timelineDialogVisible" title="弹幕时间轴分布" v-bind="statsDialog">
      <TimelineAnalysis v-if="timelineDialogVisible" />
    </el-dialog>

    <!-- About Dialog -->
    <el-dialog
      v-model="aboutDialogVisible"
      title="更新日志"
      :width="isMobile ? '90%' : '520px'"
      align-center
      append-to-body
      class="about-dialog"
    >
      <div class="changelog-scroll">
        <div v-if="changelogLoading" style="text-align: center; padding: 40px 0; color: var(--text-tertiary)">
          加载中...
        </div>
        <div v-else-if="changelogError" style="text-align: center; padding: 40px 0; color: var(--text-tertiary)">
          {{ changelogError }}
        </div>
        <div
          v-else-if="changelogEntries.length === 0"
          style="text-align: center; padding: 40px 0; color: var(--text-tertiary)"
        >
          暂无更新日志
        </div>
        <template v-else>
          <div class="changelog-version" v-for="(entry, idx) in changelogEntries" :key="entry.id">
            <div class="version-header">
              <span class="version-badge" :class="{ new: idx === 0 }">{{ entry.version }}</span>
              <span class="version-date">{{ formatDate(entry.date) }}</span>
            </div>
            <ul class="changelog-list">
              <li
                v-for="(line, lineIdx) in entry.content.split('\n').filter((l: string) => l.trim())"
                :key="lineIdx"
              >
                {{ line }}
              </li>
            </ul>
          </div>
        </template>
      </div>
    </el-dialog>

    <!-- Hidden Users Dialog -->
    <el-dialog v-model="hiddenUsersDialogVisible" title="已屏蔽用户" width="360px" append-to-body align-center>
      <div v-if="store.hiddenUsers.size === 0" class="hidden-empty">暂无屏蔽用户</div>
      <div v-else class="hidden-users-list">
        <div v-for="[uid, displayName] in store.hiddenUsers" :key="uid" class="hidden-user-item">
          <span class="hidden-user-name">{{ displayName }}</span>
          <el-button size="small" text type="primary" @click="store.toggleHideUser(uid, displayName)"
            >取消屏蔽</el-button
          >
        </div>
      </div>
    </el-dialog>
  </div>
</template>

<script setup lang="ts">
import { computed, defineAsyncComponent, provide, ref, onMounted, onUnmounted, watch, type CSSProperties } from 'vue'
import { chartThemeKey } from './encore/chartTheme'
import { useDanmakuStore } from '../stores/danmakuStore'
import { getChangelog, type ChangelogEntry } from '../api/danmaku'
import { getRecorderStatus } from '../api/danmaku'
import { ElMessage } from 'element-plus'
import {
  Setting,
  DataAnalysis,
  InfoFilled,
  ArrowRight,
  Moon,
  ZoomIn,
  Histogram,
  Monitor,
  CircleCheckFilled,
  WarningFilled,
  Wallet,
  Clock,
  User,
  Trophy,
  Medal,
  Picture,
} from '@element-plus/icons-vue'
// 统计与时间轴弹窗依赖重型 ECharts，按需打开弹窗时再加载，移出首屏打包体积
const DanmakuStats = defineAsyncComponent(() => import('./DanmakuStats.vue'))
const RevenueStats = defineAsyncComponent(() => import('./RevenueStats.vue'))
const TimelineAnalysis = defineAsyncComponent(() => import('./TimelineAnalysis.vue'))

const store = useDanmakuStore()

const timeDisplayOptions = [
  { label: '隐藏', value: 'hidden' },
  { label: '相对', value: 'relative' },
  { label: '实际', value: 'absolute' },
]

const statsDialogVisible = ref(false)
const revenueDialogVisible = ref(false)
const timelineDialogVisible = ref(false)
const aboutDialogVisible = ref(false)
function about() {
  aboutDialogVisible.value = true
  loadChangelog()
}
const hiddenUsersDialogVisible = ref(false)
const changelogEntries = ref<ChangelogEntry[]>([])
const changelogLoading = ref(false)
const changelogError = ref('')

const loadChangelog = async () => {
  changelogLoading.value = true
  changelogError.value = ''
  try {
    changelogEntries.value = await getChangelog()
  } catch (e: any) {
    changelogError.value = '加载失败，请稍后重试'
  } finally {
    changelogLoading.value = false
  }
}

const formatDate = (dateStr: string) => {
  if (!dateStr) return ''
  const d = new Date(dateStr)
  if (isNaN(d.getTime())) return dateStr
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
}

const drawerVisible = ref(false)
const isDarkMode = defineModel<boolean>('dark', { default: false })
const isMobile = ref(window.innerWidth <= 768)
const props = defineProps<{ themeStyle: CSSProperties }>()
const statsDialog = computed(() => ({
  class: 'stage-theme stage-stats',
  'data-artist': isDarkMode.value ? '0' : '1',
  style: props.themeStyle,
  width: isMobile.value ? '100%' : 'min(90%, 1100px)',
  fullscreen: isMobile.value,
  destroyOnClose: true,
  alignCenter: true,
  appendToBody: true,
}))
provide(chartThemeKey, statsDialog)
const recorderStatus = ref<'success' | 'error' | 'loading'>('loading')

const checkRecorderStatus = async () => {
  recorderStatus.value = 'loading'
  try {
    const data = await getRecorderStatus()
    recorderStatus.value = data.status === 'success' ? 'success' : 'error'
  } catch (e) {
    console.error('Failed to check recorder status:', e)
    recorderStatus.value = 'error'
  }
}

watch(drawerVisible, (val) => {
  if (val) {
    checkRecorderStatus()
  }
})

const handleResize = () => {
  isMobile.value = window.innerWidth <= 768
}

const openStats = () => {
  if (!store.currentSession) {
    ElMessage.warning('请在左侧直播回放中选择主播与具体场次')
    return
  }
  statsDialogVisible.value = true
}

const openRevenue = () => {
  if (!store.currentSession) {
    ElMessage.warning('请在左侧直播回放中选择主播与具体场次')
    return
  }
  revenueDialogVisible.value = true
}

const openTimeline = () => {
  if (!store.currentSession) {
    ElMessage.warning('请在左侧直播回放中选择主播与具体场次')
    return
  }
  timelineDialogVisible.value = true
}

defineExpose({ openStats, openRevenue, openTimeline })
const toggleTheme = (val: boolean) => {
  localStorage.setItem('encoreTheme', val ? 'dark' : 'light')
  if (val) {
    document.documentElement.classList.add('dark-mode')
    document.documentElement.classList.add('dark')
  } else {
    document.documentElement.classList.remove('dark-mode')
    document.documentElement.classList.remove('dark')
  }
}

const handleZoom = (val: number) => {
  store.setZoomLevel(val)
}

onMounted(() => {
  window.addEventListener('resize', handleResize)
})

onUnmounted(() => {
  window.removeEventListener('resize', handleResize)
})
</script>
<style scoped>
.encore-settings .tools {
  width: 32px;
  font-size: 18px;
  color: var(--minor);
}
.hidden-user-item {
  display: flex;
  align-items: center;
  justify-content: space-between;
}
.drawer-content {
  padding: 0 10px;
}
.section-title {
  font-size: 13px;
  color: var(--text-tertiary);
  margin-bottom: 12px;
  font-weight: 600;
  text-transform: uppercase;
  letter-spacing: 0.5px;
}
.drawer-item {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 10px 0;
  font-size: 14px;
  color: var(--text-primary);
}
.drawer-item.clickable {
  cursor: pointer;
  transition: color 0.2s;
}
.drawer-item.clickable:hover {
  color: var(--el-color-primary);
}

.drawer-item.clickable:hover .item-left {
  color: var(--el-color-primary);
}

.item-left {
  display: flex;
  align-items: center;
  gap: 10px;
}

.zoom-control {
  display: flex;
  align-items: center;
  gap: 10px;
}
.zoom-value {
  font-size: 12px;
  color: var(--text-secondary);
  font-weight: 600;
  width: 35px;
  text-align: right;
}
.drawer-footer {
  text-align: center;
  color: var(--text-tertiary);
  font-size: 12px;
}

:deep(.el-divider--horizontal) {
  margin: 16px 0;
}

.about-dialog .el-dialog__body {
  padding: 0 !important;
}

.changelog-scroll {
  max-height: 60vh;
  overflow-y: auto;
  padding: 16px 20px;
  overscroll-behavior: contain;
}

.changelog-version {
  margin-bottom: 20px;
}

.changelog-version:last-child {
  margin-bottom: 0;
}

.version-header {
  display: flex;
  align-items: center;
  gap: 10px;
  margin-bottom: 8px;
  padding-bottom: 6px;
  border-bottom: 1px solid var(--border);
}

.version-badge {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  padding: 2px 10px;
  border-radius: 4px;
  font-size: 13px;
  font-weight: 700;
  background-color: var(--el-color-primary-light-9);
  color: var(--el-color-primary);
  flex-shrink: 0;
  letter-spacing: 0.3px;
}

.version-badge.new {
  background: linear-gradient(135deg, var(--el-color-primary), var(--el-color-primary-dark-2));
  color: #fff;
  box-shadow: 0 2px 8px rgba(0, 0, 0, 0.15);
}

.version-date {
  font-size: 12px;
  color: var(--text-tertiary);
  flex-shrink: 0;
}

.changelog-list {
  margin: 0;
  padding-left: 18px;
  list-style-type: disc;
}

.changelog-list li {
  font-size: 13px;
  margin-bottom: 5px;
  line-height: 1.5;
  color: var(--text-secondary);
}

.changelog-list li strong {
  color: var(--text-primary);
}
</style>
