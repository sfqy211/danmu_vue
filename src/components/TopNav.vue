<template>
  <header class="top-nav" :class="{ 'is-scrolled': scrolled }">
    <div class="nav-inner">
      <!-- Brand Logo -->
      <button
        type="button"
        class="nav-logo"
        aria-label="返回弹幕站首页"
        @click="router.replace('/')"
      >
        <span class="logo-mark" aria-hidden="true">
          <span class="logo-dot"></span>
        </span>
        <span class="logo-text">弹幕站</span>
      </button>

      <!-- Center: Quick VUP Switcher Capsule (Home only) -->
      <div v-if="showSwitcher && currentVup" class="nav-switcher-wrap">
        <el-popover
          v-model:visible="popoverVisible"
          placement="bottom"
          :width="360"
          trigger="click"
          popper-class="dm-vup-switcher-popover"
          :show-arrow="false"
          :offset="10"
        >
          <template #reference>
            <button
              type="button"
              class="vup-capsule"
              :class="{ 'is-open': popoverVisible, 'is-living': currentVup.isLiving }"
              :aria-label="`当前主播 ${currentVup.name}，点击快速切换`"
              :aria-expanded="popoverVisible"
            >
              <span class="capsule-avatar-wrap">
                <img :src="currentVup.avatarUrl" :alt="currentVup.name" class="capsule-avatar" />
                <span v-if="currentVup.isLiving" class="capsule-live-dot" aria-hidden="true"></span>
              </span>
              <span class="capsule-name">{{ currentVup.name }}</span>
              <el-icon class="capsule-caret" aria-hidden="true"><ArrowDown /></el-icon>
            </button>
          </template>

          <div class="switcher-body">
            <div class="switcher-search">
              <el-input
                v-model="switcherQuery"
                placeholder="搜索主播名字或 UID"
                clearable
                size="small"
                :prefix-icon="Search"
              />
            </div>

            <div v-if="filteredSwitcherVups.length > 0" class="switcher-grid" role="listbox">
              <button
                v-for="vup in filteredSwitcherVups"
                :key="vup.uid"
                type="button"
                class="switcher-item"
                :class="{ 'is-active': vup.uid === currentVup.uid }"
                role="option"
                :aria-selected="vup.uid === currentVup.uid"
                @click="handleSelectVup(vup.uid)"
              >
                <span class="switcher-avatar-wrap" :class="{ 'is-living': vup.isLiving }">
                  <img :src="vup.avatarUrl" :alt="vup.name" class="switcher-avatar" loading="lazy" />
                  <span v-if="vup.isLiving" class="switcher-live-dot" aria-hidden="true"></span>
                </span>
                <span class="switcher-info">
                  <span class="switcher-name">{{ vup.name }}</span>
                  <span v-if="vup.isLiving" class="switcher-tag is-live">直播中</span>
                  <span v-else-if="vup.hasMonitor" class="switcher-tag is-monitor">监控中</span>
                </span>
              </button>
            </div>

            <div v-else class="switcher-empty">未找到匹配的主播</div>
          </div>
        </el-popover>
      </div>

      <!-- Right Navigation -->
      <nav class="nav-buttons" aria-label="主导航">
        <button
          type="button"
          class="nav-btn"
          :class="{ active: route.name === 'home' }"
          @click="router.replace('/')"
        >
          <el-icon aria-hidden="true"><HomeFilled /></el-icon>
          <span>主页</span>
        </button>
        <button
          type="button"
          class="nav-btn"
          :class="{ active: route.name === 'vup-list' }"
          @click="router.push('/vup-list')"
        >
          <el-icon aria-hidden="true"><List /></el-icon>
          <span>列表</span>
        </button>
      </nav>
    </div>
  </header>
</template>

<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { useRouter, useRoute } from 'vue-router';
import { ArrowDown, HomeFilled, List, Search } from '@element-plus/icons-vue';
import { useDanmakuStore } from '../stores/danmakuStore';

withDefaults(
  defineProps<{
    scrolled?: boolean;
  }>(),
  {
    scrolled: false
  }
);

const router = useRouter();
const route = useRoute();
const store = useDanmakuStore();

const popoverVisible = ref(false);
const switcherQuery = ref('');

const showSwitcher = computed(() => route.name === 'home');
const currentVup = computed(() => store.currentVup);

const sortedVups = computed(() => {
  return [...store.vups].sort((a, b) => {
    if (a.isLiving !== b.isLiving) return a.isLiving ? -1 : 1;
    if (a.hasMonitor !== b.hasMonitor) return a.hasMonitor ? -1 : 1;
    return a.name.localeCompare(b.name, 'zh-CN');
  });
});

const filteredSwitcherVups = computed(() => {
  const q = switcherQuery.value.trim().toLowerCase();
  if (!q) return sortedVups.value;
  return sortedVups.value.filter(
    v => v.name.toLowerCase().includes(q) || v.uid.includes(q)
  );
});

const handleSelectVup = (uid: string) => {
  store.setCurrentVup(uid);
  popoverVisible.value = false;
  switcherQuery.value = '';
};

watch(popoverVisible, (open) => {
  if (!open) {
    switcherQuery.value = '';
  }
});
</script>

<style scoped>
.top-nav {
  position: fixed;
  top: 0;
  left: 0;
  right: 0;
  z-index: 100;
  background: linear-gradient(
    180deg,
    rgba(8, 8, 12, 0.42) 0%,
    rgba(8, 8, 12, 0.14) 70%,
    rgba(8, 8, 12, 0) 100%
  );
  border-bottom: 1px solid transparent;
  transition: background-color 220ms var(--dm-ease),
    backdrop-filter 220ms var(--dm-ease),
    border-color 220ms var(--dm-ease);
}

.top-nav.is-scrolled {
  background: var(--dm-glass-bg);
  backdrop-filter: blur(var(--dm-glass-blur));
  -webkit-backdrop-filter: blur(var(--dm-glass-blur));
  border-bottom-color: var(--dm-glass-border);
}

.nav-inner {
  height: 56px;
  max-width: var(--dm-content-max);
  margin: 0 auto;
  display: flex;
  align-items: center;
  padding: 0 var(--dm-space-6);
  gap: var(--dm-space-4);
}

/* Brand */
.nav-logo {
  display: inline-flex;
  align-items: center;
  gap: 10px;
  flex-shrink: 0;
  padding: 4px 6px 4px 0;
  border: none;
  background: transparent;
  cursor: pointer;
  font-family: inherit;
}

.logo-mark {
  width: 26px;
  height: 26px;
  border-radius: 8px;
  background: linear-gradient(135deg, #ff8eb0 0%, var(--dm-accent) 100%);
  display: inline-flex;
  align-items: center;
  justify-content: center;
  box-shadow: 0 4px 12px rgba(251, 114, 153, 0.35), inset 0 1px 0 rgba(255, 255, 255, 0.35);
}

.logo-dot {
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: #ffffff;
}

.logo-text {
  color: var(--dm-on-media-1);
  font-weight: 700;
  font-size: 15px;
  letter-spacing: 0.02em;
  white-space: nowrap;
}

/* Quick Switcher Capsule */
.nav-switcher-wrap {
  display: flex;
  align-items: center;
  min-width: 0;
}

.vup-capsule {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  height: 36px;
  max-width: 220px;
  padding: 4px 12px 4px 6px;
  border-radius: 999px;
  background: rgba(16, 16, 22, 0.48);
  border: 1px solid var(--dm-glass-border);
  backdrop-filter: blur(12px);
  -webkit-backdrop-filter: blur(12px);
  color: var(--dm-on-media-1);
  font-family: inherit;
  font-size: var(--dm-fs-sm);
  font-weight: 500;
  cursor: pointer;
  transition: background-color 180ms var(--dm-ease),
    border-color 180ms var(--dm-ease),
    transform 180ms var(--dm-ease);
}

.vup-capsule:hover,
.vup-capsule.is-open {
  background: var(--dm-glass-bg-hover);
  border-color: var(--dm-glass-border-strong);
  transform: translateY(-1px);
}

.capsule-avatar-wrap {
  position: relative;
  width: 24px;
  height: 24px;
  border-radius: 50%;
  flex-shrink: 0;
}

.capsule-avatar {
  width: 24px;
  height: 24px;
  border-radius: 50%;
  object-fit: cover;
  display: block;
}

.capsule-live-dot {
  position: absolute;
  right: -1px;
  bottom: -1px;
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: var(--dm-live);
  border: 1.5px solid rgba(16, 16, 22, 0.9);
}

.capsule-name {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.capsule-caret {
  font-size: 12px;
  color: var(--dm-on-media-2);
  flex-shrink: 0;
  transition: transform 180ms var(--dm-ease);
}

.vup-capsule.is-open .capsule-caret {
  transform: rotate(180deg);
}

/* Nav Buttons */
.nav-buttons {
  display: flex;
  align-items: center;
  gap: var(--dm-space-2);
  margin-left: auto;
  flex-shrink: 0;
}

.nav-btn {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  height: 36px;
  padding: 0 14px;
  border-radius: 999px;
  border: 1px solid transparent;
  background: rgba(255, 255, 255, 0.06);
  color: var(--dm-on-media-2);
  cursor: pointer;
  font-family: inherit;
  font-size: var(--dm-fs-sm);
  font-weight: 500;
  transition: background-color 180ms var(--dm-ease),
    color 180ms var(--dm-ease),
    border-color 180ms var(--dm-ease),
    transform 180ms var(--dm-ease);
  white-space: nowrap;
}

.nav-btn:hover {
  background: rgba(255, 255, 255, 0.14);
  color: var(--dm-on-media-1);
  transform: translateY(-1px);
}

.nav-btn.active {
  background: var(--dm-accent-soft);
  color: var(--dm-on-media-1);
  border-color: rgba(251, 114, 153, 0.35);
}

.nav-btn .el-icon {
  font-size: 15px;
}

@media (max-width: 1199px) {
  .nav-inner {
    padding: 0 var(--dm-space-5);
  }
}

@media (max-width: 767px) {
  .top-nav.is-scrolled {
    backdrop-filter: none;
    -webkit-backdrop-filter: none;
    background: rgba(16, 16, 22, 0.88);
  }

  .nav-inner {
    padding: 0 var(--dm-space-4);
    gap: var(--dm-space-2);
  }

  .logo-text {
    display: none;
  }

  .vup-capsule {
    max-width: 152px;
    backdrop-filter: none;
    -webkit-backdrop-filter: none;
    background: rgba(20, 20, 26, 0.72);
  }

  .nav-btn {
    padding: 0 12px;
    height: 34px;
  }
}
</style>

<style>
/* Teleported popover styles for VUP Quick Switcher */
.el-popover.el-popper.dm-vup-switcher-popover {
  background: rgba(18, 18, 24, 0.92) !important;
  backdrop-filter: blur(20px);
  -webkit-backdrop-filter: blur(20px);
  border: 1px solid rgba(255, 255, 255, 0.14) !important;
  border-radius: 16px !important;
  padding: 12px !important;
  box-shadow: 0 16px 40px rgba(0, 0, 0, 0.45) !important;
  max-width: calc(100vw - 24px);
}

.dm-vup-switcher-popover .switcher-body {
  display: flex;
  flex-direction: column;
  gap: 10px;
}

.dm-vup-switcher-popover .switcher-search .el-input__wrapper {
  background: rgba(255, 255, 255, 0.08);
  border: 1px solid rgba(255, 255, 255, 0.12);
  border-radius: 10px;
  box-shadow: none;
}

.dm-vup-switcher-popover .switcher-search .el-input__wrapper.is-focus {
  border-color: var(--dm-accent);
  box-shadow: none;
}

.dm-vup-switcher-popover .switcher-search .el-input__inner {
  color: rgba(255, 255, 255, 0.94);
}

.dm-vup-switcher-popover .switcher-search .el-input__inner::placeholder {
  color: rgba(255, 255, 255, 0.42);
}

.dm-vup-switcher-popover .switcher-search .el-icon {
  color: rgba(255, 255, 255, 0.5);
}

.dm-vup-switcher-popover .switcher-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 6px;
  max-height: 300px;
  overflow-y: auto;
  padding-right: 2px;
}

.dm-vup-switcher-popover .switcher-item {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 7px 8px;
  border: 1px solid transparent;
  border-radius: 10px;
  background: transparent;
  color: rgba(255, 255, 255, 0.92);
  font-family: inherit;
  text-align: left;
  cursor: pointer;
  min-width: 0;
  transition: background-color 160ms ease, border-color 160ms ease;
}

.dm-vup-switcher-popover .switcher-item:hover {
  background: rgba(255, 255, 255, 0.09);
}

.dm-vup-switcher-popover .switcher-item.is-active {
  background: rgba(251, 114, 153, 0.16);
  border-color: rgba(251, 114, 153, 0.4);
}

.dm-vup-switcher-popover .switcher-avatar-wrap {
  position: relative;
  width: 30px;
  height: 30px;
  border-radius: 50%;
  flex-shrink: 0;
  border: 1.5px solid rgba(255, 255, 255, 0.16);
}

.dm-vup-switcher-popover .switcher-avatar-wrap.is-living {
  border-color: var(--dm-live);
}

.dm-vup-switcher-popover .switcher-avatar {
  width: 100%;
  height: 100%;
  border-radius: 50%;
  object-fit: cover;
  display: block;
}

.dm-vup-switcher-popover .switcher-live-dot {
  position: absolute;
  right: -1px;
  bottom: -1px;
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: var(--dm-live);
  border: 1.5px solid rgba(18, 18, 24, 0.95);
}

.dm-vup-switcher-popover .switcher-info {
  display: flex;
  flex-direction: column;
  min-width: 0;
  flex: 1;
}

.dm-vup-switcher-popover .switcher-name {
  font-size: 13px;
  font-weight: 500;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.dm-vup-switcher-popover .switcher-tag {
  font-size: 11px;
  line-height: 1.2;
}

.dm-vup-switcher-popover .switcher-tag.is-live {
  color: #ff8e8e;
}

.dm-vup-switcher-popover .switcher-tag.is-monitor {
  color: rgba(95, 211, 141, 0.85);
}

.dm-vup-switcher-popover .switcher-empty {
  padding: 20px 0;
  text-align: center;
  font-size: 13px;
  color: rgba(255, 255, 255, 0.48);
}
</style>
