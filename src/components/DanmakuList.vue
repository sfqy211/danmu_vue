<template>
  <div class="danmaku-container full-mode" :style="{'--full-font': (store.zoomLevel / 100 * 14)+'px'}"
    @mousemove="onMouseMove" @mouseup="stopResize" @mouseleave="stopResize"
    @touchmove="onTouchMove" @touchend="stopResize" @touchcancel="stopResize">

    <div class="full-controls">
      <form class="full-find" @submit.prevent="applySearchQuery">
        <input type="search" v-model="keyword" placeholder="搜索整场弹幕" maxlength="200" aria-label="全场关键词"/>
        <input type="search" v-model="author" placeholder="用户名或 UID" maxlength="100" aria-label="全场用户"/>
        <button>搜索</button>
        <button type="button" v-if="filtering" @click="clearFilters">清空</button>
      </form>
      <button v-if="isMobile || isLeftHidden || isRightHidden" @click="restorePanes">双栏</button>
      <small>{{danmakuList.length.toLocaleString()}} / {{total.toLocaleString()}}</small>
      <button v-if="failed || hasMore" :disabled="loading" @click="loadMore(!initialized)">{{failed?'加载失败，重试':loading?'加载中…':'加载更多'}}</button>
    </div>
    <div ref="splitContainer" class="split-container" :class="{ 'is-mobile': isMobile, 'is-resizing': isResizing }"
      v-loading="loading && !initialized" element-loading-text="正在加载弹幕…">

      <!-- ─── LEFT SECTION (flex column: top / bottom) ─── -->
      <div class="column-side column-left-section"
        :style="{ flex: flexLeft + ' 1 0px' }"
        :class="{ 'pane-hidden': isLeftHidden }">

        <!-- LEFT TOP: DANMU_MSG (normal comments) -->
        <div class="pane-inner pane-top"
          :style="{ flex: flexTop + ' 1 0px' }"
          :class="{ 'pane-hidden': isTopHidden }">
          <div class="pane-header">
            <span>普通弹幕</span>
            <span class="badge">{{ normalList.length }}</span>
          </div>
          <div ref="normalScroller" class="scrollable-list" @scroll="onNormalScroll">
            <div :style="{ height: normalVirtualizer.getTotalSize() + 'px', width: '100%', position: 'relative' }">
            <div v-for="virtualItem in normalVirtualItems"
              :key="String(virtualItem.key)"
              :ref="(el: any) => normalVirtualizer.measureElement(el as Element)"
              :data-index="virtualItem.index"
              :style="{ position: 'absolute', top: virtualItem.start + 'px', left: 0, width: '100%' }"
              class="danmaku-item">
              <span v-if="store.timeDisplayMode !== 'hidden'" class="dm-time">{{ store.timeDisplayMode === 'absolute' ? formatAbsoluteTime(virtualItem.item.timestamp) : virtualItem.item.timeStr }}</span>
              <div class="dm-info">
                <template v-if="store.showAvatar">
                  <img v-if="virtualItem.item.face && !isAvatarFailed(virtualItem.item.face)" class="dm-avatar" :src="getAvatarUrl(virtualItem.item.face)" referrerpolicy="no-referrer" @error="onAvatarError(virtualItem.item.face)" />
                  <span v-else class="dm-avatar-placeholder" :style="{ backgroundColor: getAvatarColor(virtualItem.item.user) }">{{ virtualItem.item.user.charAt(0) }}</span>
                </template>
                <img v-if="store.showWealthLevel && getWealthLevelUrl(virtualItem.item.wealthLevel)" class="wealth-level-img" :src="getWealthLevelUrl(virtualItem.item.wealthLevel)" :alt="'财' + virtualItem.item.wealthLevel" />
                <FansMedal v-if="store.showFanMedal" :item="virtualItem.item" />
                <span class="dm-user" :class="getGuardClass(virtualItem.item.guardLevel)" @click="openUserMenu($event, virtualItem.item)">{{ virtualItem.item.user }}</span>
              </div>
              <span class="dm-message" v-html="wrapRender(virtualItem.item.content, virtualItem.item.emots)"></span>
            </div>
            </div>
          </div>
          <div v-if="initialized && normalList.length === 0" class="pane-empty">暂无普通弹幕</div>
        </div>

      </div>

      <!-- Vertical Resizer 1 (left / right) -->
      <div class="resizer resizer-v"
        :class="{ 'resizer-hidden': isLeftHidden && isRightHidden }"
        @mousedown="startResize('v1', $event)" @touchstart="startResize('v1', $event)">
        <div class="resizer-handle"></div>
      </div>

      <!-- ─── RIGHT: PAID INTERACTIONS (SC + GIFT + GUARD) ─── -->
      <div class="column-side column-right"
        :style="{ flex: flexRight + ' 1 0px' }"
        :class="{ 'pane-hidden': isRightHidden }">
        <div class="pane-header">
          <span>付费互动</span>
          <div class="filter-toggles">
            <span class="filter-btn" :class="{ active: showSC }" @click="showSC = !showSC">SC</span>
            <span class="filter-btn" :class="{ active: showGift }" @click="showGift = !showGift">礼物</span>
            <span class="filter-btn" :class="{ active: showGuard }" @click="showGuard = !showGuard">航海</span>
          </div>
          <div class="header-stats">
            <span class="badge">{{ filteredMonetaryList.length }}</span>
            <span class="total-price">¥{{ formatPrice(monetaryTotal) }}</span>
          </div>
        </div>
        <div ref="monetaryScroller" class="scrollable-list" @scroll="onMonetaryScroll">
          <div :style="{ height: monetaryVirtualizer.getTotalSize() + 'px', width: '100%', position: 'relative' }">
            <div v-for="virtualItem in monetaryVirtualItems"
              :key="String(virtualItem.key)"
              :ref="(el: any) => monetaryVirtualizer.measureElement(el as Element)"
              :data-index="virtualItem.index"
              :class="['danmaku-item', 'monetary-item', `type-${getEventType(virtualItem.item)}`]"
              :style="{
                position: 'absolute', top: virtualItem.start + 'px', left: 0, width: '100%',
              }">

              <!-- ═══ SC: Two-segment card ═══ -->
              <template v-if="getEventType(virtualItem.item) === 'super_chat'">
                <div class="sc-card"
                  :style="{
                    borderColor: getSCStyle(virtualItem.item.price || 0).borderColor,
                  }">
                  <div class="sc-card-header"
                    :style="{
                      backgroundColor: getSCStyle(virtualItem.item.price || 0).lightBg,
                      borderColor: getSCStyle(virtualItem.item.price || 0).borderColor,
                    }">
                    <div v-if="store.showAvatar" class="sc-avatar-wrap">
                      <img v-if="virtualItem.item.face && !isAvatarFailed(virtualItem.item.face)" class="sc-avatar-img" :src="getAvatarUrl(virtualItem.item.face)" referrerpolicy="no-referrer" @error="onAvatarError(virtualItem.item.face)" />
                      <div v-else class="sc-avatar" :style="{ backgroundColor: getAvatarColor(virtualItem.item.user) }">
                        {{ virtualItem.item.user.charAt(0) }}
                      </div>
                    </div>
                    <div class="sc-header-info">
                      <div class="sc-header-top">
                        <img v-if="store.showWealthLevel && getWealthLevelUrl(virtualItem.item.wealthLevel)" class="wealth-level-img" :src="getWealthLevelUrl(virtualItem.item.wealthLevel)" :alt="'财' + virtualItem.item.wealthLevel" />
                        <FansMedal v-if="store.showFanMedal" :item="virtualItem.item" />
                        <span class="sc-username" @click="openUserMenu($event, virtualItem.item)">{{ virtualItem.item.user }}</span>
                      </div>
                      <div class="sc-header-bottom">
                        <span class="sc-price" :style="{ color: getSCStyle(virtualItem.item.price || 0).priceColor }">
                          ¥{{ formatPrice(virtualItem.item.price || 0) }}
                        </span>
                        <span v-if="store.timeDisplayMode !== 'hidden'" class="sc-time">{{ store.timeDisplayMode === 'absolute' ? formatAbsoluteTime(virtualItem.item.timestamp) : virtualItem.item.timeStr }}</span>
                      </div>
                    </div>
                  </div>
                  <div class="sc-card-body"
                    :style="{
                      backgroundColor: getSCStyle(virtualItem.item.price || 0).darkBg,
                      color: getSCStyle(virtualItem.item.price || 0).msgColor,
                    }">
                    {{ virtualItem.item.content }}
                    <span v-if="virtualItem.item.contentJpn" class="sc-jpn">{{ virtualItem.item.contentJpn }}</span>
                  </div>
                </div>
              </template>

              <!-- ═══ Guard: Toast-style card ═══ -->
              <template v-else-if="getEventType(virtualItem.item) === 'guard'">
                <div class="guard-card"
                  :style="{
                    backgroundColor: getSCStyle(virtualItem.item.price || 0).darkBg,
                  }">
                  <div v-if="store.showAvatar" class="guard-avatar-wrap">
                    <img v-if="virtualItem.item.face && !isAvatarFailed(virtualItem.item.face)" class="guard-avatar-img" :src="getAvatarUrl(virtualItem.item.face)" referrerpolicy="no-referrer" @error="onAvatarError(virtualItem.item.face)" />
                    <div v-else class="guard-avatar" :style="{ backgroundColor: getAvatarColor(virtualItem.item.user) }">
                      {{ virtualItem.item.user.charAt(0) }}
                    </div>
                  </div>
                  <div class="guard-content">
                    <div class="guard-top-row">
                      <img v-if="store.showWealthLevel && getWealthLevelUrl(virtualItem.item.wealthLevel)" class="wealth-level-img" :src="getWealthLevelUrl(virtualItem.item.wealthLevel)" :alt="'财' + virtualItem.item.wealthLevel" />
                      <FansMedal v-if="store.showFanMedal" :item="virtualItem.item" />
                      <span class="guard-username" @click="openUserMenu($event, virtualItem.item)">{{ virtualItem.item.user }}</span>
                    </div>
                    <div class="guard-price-row">
                      <span class="guard-price-currency">CN¥</span>
                      <span class="guard-price-figure">{{ formatPrice(virtualItem.item.price || 0) }}</span>
                    </div>
                    <div class="guard-message">
                      <span class="guard-action">{{ getGuardName(virtualItem.item.guardLevel) }}</span>
                      <span v-if="store.timeDisplayMode !== 'hidden'" class="guard-time">{{ store.timeDisplayMode === 'absolute' ? formatAbsoluteTime(virtualItem.item.timestamp) : virtualItem.item.timeStr }}</span>
                    </div>
                  </div>
                  <img v-if="getGuardIconUrl(virtualItem.item.guardLevel)" class="guard-icon" :src="getGuardIconUrl(virtualItem.item.guardLevel)" :alt="getGuardName(virtualItem.item.guardLevel)" />
                </div>
              </template>

              <!-- ═══ Gift: compact inline ═══ -->
              <template v-else>
                <span v-if="store.timeDisplayMode !== 'hidden'" class="dm-time">{{ store.timeDisplayMode === 'absolute' ? formatAbsoluteTime(virtualItem.item.timestamp) : virtualItem.item.timeStr }}</span>
                <div class="dm-info">
                <template v-if="store.showAvatar">
                  <img v-if="virtualItem.item.face && !isAvatarFailed(virtualItem.item.face)" class="dm-avatar" :src="getAvatarUrl(virtualItem.item.face)" referrerpolicy="no-referrer" @error="onAvatarError(virtualItem.item.face)" />
                  <span v-else class="dm-avatar-placeholder" :style="{ backgroundColor: getAvatarColor(virtualItem.item.user) }">{{ virtualItem.item.user.charAt(0) }}</span>
                </template>
                  <img v-if="store.showWealthLevel && getWealthLevelUrl(virtualItem.item.wealthLevel)" class="wealth-level-img" :src="getWealthLevelUrl(virtualItem.item.wealthLevel)" :alt="'财' + virtualItem.item.wealthLevel" />
                  <FansMedal v-if="store.showFanMedal" :item="virtualItem.item" />
                  <span class="dm-user" :class="getGuardClass(virtualItem.item.guardLevel)" @click="openUserMenu($event, virtualItem.item)">{{ virtualItem.item.user }}</span>
                  <span class="dm-meta">
                    <span class="gift-name">{{ virtualItem.item.name }}</span>
                    <span class="gift-count" :class="{ 'combo-count': getEventType(virtualItem.item) === 'gift_combo' }">x{{ virtualItem.item.count || 1 }}</span>
                    <span v-if="virtualItem.item.price" class="gift-price">¥{{ formatPrice(unitPrice(virtualItem.item)) }}</span>
                  </span>
                </div>
              </template>
            </div>
          </div>
        </div>
        <div v-if="initialized && filteredMonetaryList.length === 0" class="pane-empty">暂无付费互动</div>
      </div>
    </div>

    <!-- Shared user menu dropdown -->
    <el-dropdown
      ref="userMenuDropdown"
      :virtual-ref="virtualTriggerRef"
      virtual-triggering
      trigger="click"
      popper-class="user-menu-popover"
      @command="onUserMenuCommand"
    >
      <template #dropdown>
        <el-dropdown-menu>
          <el-dropdown-item command="filter"><span class="menu-icon">🔍</span><span>筛选此用户弹幕</span></el-dropdown-item>
          <el-dropdown-item command="hide"><span class="menu-icon">🚫</span><span>不看此用户弹幕</span></el-dropdown-item>
          <el-dropdown-item command="profile"><span class="menu-icon">👤</span><span>打开用户主页</span></el-dropdown-item>
          <el-dropdown-item command="laplace"><span class="menu-icon">🧪</span><span>查成分 (Laplace)</span></el-dropdown-item>
        </el-dropdown-menu>
      </template>
    </el-dropdown>
  </div>
</template>

<script setup lang="ts">
import { ref, shallowRef, computed, onMounted, onUnmounted, nextTick } from 'vue';
import { useVirtualizer, measureElement } from '@tanstack/vue-virtual';
import { useDanmakuStore } from '../stores/danmakuStore';
import {getSessionDanmaku,type Danmaku,type MessageQuery} from '../api/danmaku';
import { getCachedFullSessionDanmaku } from '../composables/danmakuCache';
import FansMedal from './FansMedal.vue';
import { getWealthLevelUrl } from '../constants/wealthLevel';
import { getGuardIconUrl } from '../constants/guardIcon';
import { renderTextWithEmoticons } from '../utils/emoticon';

const wrapRender = (text: string, emots?: Record<string, any>) => {
  if (store.showEmoticon) return renderTextWithEmoticons(text, emots);
  return escapeHtml(text || '');
};

function escapeHtml(str: string): string {
  return str.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/'/g, '&#039;');
}



const store = useDanmakuStore();
const props=defineProps<{sessionId:number}>()
const danmakuList=shallowRef<Danmaku[]>([])
const keyword=ref(''),author=ref('')
const loading=ref(false),failed=ref(false),initialized=ref(false),total=ref(0)
const fetchedCount=ref(0),exhausted=ref(false)
const hasMore=computed(()=>!exhausted.value && (!initialized.value || fetchedCount.value < total.value))
const query=shallowRef<MessageQuery>({})
const filtering=computed(()=>!!(query.value.search||query.value.author||query.value.authorUid))
let controller:AbortController|undefined

// 首屏先取 500 条快速出图，随后后台平滑补齐至 2000 条，后续按 2000 条/批滚动或手动加载。
// 每批 offset = (page - 1) * pageSize 严格衔接，无需改动后端分页契约。
const AUTO_PREFETCH_TARGET = 2000
function getNextBatch(loaded: number): { page: number; pageSize: number } {
  if (loaded === 0) return { page: 1, pageSize: 500 }
  if (loaded === 500) return { page: 2, pageSize: 500 }
  if (loaded === 1000) return { page: 2, pageSize: 1000 }
  return { page: Math.floor(loaded / 2000) + 1, pageSize: 2000 }
}

function appendMergedMessages(base: Danmaku[], incoming: Danmaku[]): Danmaku[] {
  const combined = base.slice()
  // 保留旧录制中相邻双语 SC 的合并，含分页边界。
  for (const msg of incoming) {
    const prev = combined.at(-1)
    if (
      msg.isSC &&
      prev?.isSC &&
      msg.uid === prev.uid &&
      msg.price === prev.price &&
      Math.abs(msg.timestamp - prev.timestamp) <= 2000 &&
      msg.content !== prev.content &&
      !prev.contentJpn
    ) {
      combined[combined.length - 1] = { ...prev, contentJpn: msg.content }
    } else {
      combined.push(msg)
    }
  }
  return combined
}

async function loadMore(autoPrefetch = false){
  if(loading.value||!hasMore.value)return
  if(!filtering.value && !initialized.value && fetchedCount.value===0){
    const fullCached = getCachedFullSessionDanmaku(props.sessionId)
    if(fullCached){
      danmakuList.value = appendMergedMessages([], fullCached)
      total.value = fullCached.length
      fetchedCount.value = fullCached.length
      initialized.value = true
      exhausted.value = true
      return
    }
  }
  const activeController=new AbortController()
  controller=activeController
  const {signal}=activeController
  const { page: reqPage, pageSize } = getNextBatch(fetchedCount.value)
  loading.value=true
  failed.value=false
  let shouldContinuePrefetch = false
  try {
    const data=await getSessionDanmaku(props.sessionId,reqPage,pageSize,query.value,signal)
    if(signal.aborted)return
    danmakuList.value=appendMergedMessages(danmakuList.value, data.danmaku)
    total.value=data.total
    fetchedCount.value+=data.danmaku.length
    initialized.value=true
    if(data.danmaku.length < pageSize || fetchedCount.value >= data.total){
      exhausted.value=true
    } else if(autoPrefetch && fetchedCount.value < AUTO_PREFETCH_TARGET){
      shouldContinuePrefetch = true
    }
  } catch {
    if(!signal.aborted)failed.value=true
  } finally {
    if(!signal.aborted)loading.value=false
  }
  if(shouldContinuePrefetch && !signal.aborted){
    void loadMore(true)
  }
}
function applySearchQuery(){
  controller?.abort()
  const user=author.value.trim()
  query.value={search:keyword.value.trim()||undefined,...(/^\d+$/.test(user)?{authorUid:user}:{author:user||undefined})}
  loading.value=false
  initialized.value=false;fetchedCount.value=0;exhausted.value=false;total.value=0
  danmakuList.value=[]
  normalScroller.value?.scrollTo(0,0)
  monetaryScroller.value?.scrollTo(0,0)
  loadMore(true)
}
function clearFilters(){keyword.value=author.value='';applySearchQuery()}
function restorePanes(){flexLeft.value=flexRight.value=5}

const getEventType = (d: Danmaku): string => {
  if (d.type) return d.type;
  return d.isSC ? 'super_chat' : 'comment';
};

const getGuardName = (level?: number) => {
  switch (level) {
    case 1: return '总督';
    case 2: return '提督';
    case 3: return '舰长';
    default: return '';
  }
};

const getGuardClass = (level?: number) => {
  switch (level) {
    case 1: return 'guard-governor';
    case 2: return 'guard-admiral';
    case 3: return 'guard-captain';
    default: return '';
  }
};




const formatAbsoluteTime = (timestamp: number) => {
  if (!timestamp) return '';
  return new Date(timestamp).toLocaleTimeString('zh-CN', { hour12: false });
};

const getSCLevel = (price: number) => {
  if (price >= 2000) return 6;
  if (price >= 1000) return 5;
  if (price >= 500) return 4;
  if (price >= 100) return 3;
  if (price >= 50) return 2;
  return 1;
};

interface SCStyleResult {
  main: string;
  bg: string;
  lightBg: string;
  darkBg: string;
  priceColor: string;
  msgColor: string;
  borderColor: string;
}

const getSCStyle = (price: number): SCStyleResult => {
  const level = getSCLevel(price);
  const styles: Record<number, SCStyleResult> = {
    1: { main: '#2A60B2', bg: 'rgba(42, 96, 178, 0.08)', lightBg: '#EDF5FF', darkBg: '#2A60B2', priceColor: '#7497CD', msgColor: '#FFFFFF', borderColor: '#2A60B2' },
    2: { main: '#427D9E', bg: 'rgba(66, 125, 158, 0.08)', lightBg: '#EBF4F8', darkBg: '#427D9E', priceColor: '#6DAABB', msgColor: '#FFFFFF', borderColor: '#427D9E' },
    3: { main: '#E2B52B', bg: 'rgba(226, 181, 43, 0.08)', lightBg: '#FFF8E1', darkBg: '#E2B52B', priceColor: '#C9A020', msgColor: '#FFFFFF', borderColor: '#E2B52B' },
    4: { main: '#E09443', bg: 'rgba(224, 148, 67, 0.08)', lightBg: '#FFF3E0', darkBg: '#E09443', priceColor: '#D08030', msgColor: '#FFFFFF', borderColor: '#E09443' },
    5: { main: '#E54D4D', bg: 'rgba(229, 77, 77, 0.08)', lightBg: '#FFEBEE', darkBg: '#E54D4D', priceColor: '#D43030', msgColor: '#FFFFFF', borderColor: '#E54D4D' },
    6: { main: '#AB1A32', bg: 'rgba(171, 26, 50, 0.08)', lightBg: '#FCE4EC', darkBg: '#AB1A32', priceColor: '#AB1A32', msgColor: '#FFFFFF', borderColor: '#AB1A32' }
  };
  return styles[level] || styles[1];
};

/** Generate a placeholder avatar color from username for visual consistency */
const getAvatarColor = (name: string): string => {
  let hash = 0;
  for (let i = 0; i < name.length; i++) {
    hash = name.charCodeAt(i) + ((hash << 5) - hash);
  }
  const hue = Math.abs(hash) % 360;
  return `hsl(${hue}, 45%, 55%)`;
};

const formatPrice = (price: number) => Number(price.toFixed(2)).toString();

const normalizeAvatarUrl = (face?: string) => {
  if (!face) return '';
  if (face.startsWith('//')) return `https:${face}`;
  if (face.startsWith('http://')) return face.replace(/^http:\/\//i, 'https://');
  return face;
};

/** Cached normalization to avoid triple calls in template (v-if, :src, @error) */
const avatarUrlCache = new Map<string, string>();
const getAvatarUrl = (face?: string): string => {
  if (!face) return '';
  const cached = avatarUrlCache.get(face);
  if (cached !== undefined) return cached;
  const normalized = normalizeAvatarUrl(face);
  avatarUrlCache.set(face, normalized);
  return normalized;
};

/** Track avatar URL failures so repeated rows do not re-request the same CDN image */
const failedAvatarUrls = ref(new Set<string>());
const onAvatarError = (face?: string) => {
  const normalized = getAvatarUrl(face);
  if (normalized) failedAvatarUrls.value.add(normalized);
};

/** Check if avatar has failed (uses cache) */
const isAvatarFailed = (face?: string): boolean => {
  const normalized = getAvatarUrl(face);
  return normalized ? failedAvatarUrls.value.has(normalized) : false;
};

// ==================== Computed filtered lists ====================

/** Compute the actual total price for a single gift record */
const actualTotalPrice = (d: Danmaku): number => {
  if (!d.price) return 0;
  if (d.isPriceTotal) return d.price;
  return d.price * (d.count || 1);
};

/** Compute the unit price for display (original per-unit price, not accumulated total) */
const unitPrice = (d: Danmaku): number => {
  if (!d.price) return 0;
  if (d.isPriceTotal) return d.price / (d.count || 1);
  return d.price;
};

/** Single-pass split of danmakuList into normal comments and chronologically merged monetary items */
const partitionedLists = computed(() => {
  const hidden = store.hiddenUsers;
  const hasHidden = hidden.size > 0;
  const normal: Danmaku[] = [];
  const scs: Danmaku[] = [];
  const groupedGifts: Danmaku[] = [];

  for (const d of danmakuList.value) {
    if (hasHidden && hidden.has(d.uid)) continue;
    const t = getEventType(d);
    if (t === 'comment') {
      normal.push(d);
    } else if (t === 'super_chat') {
      scs.push(d);
    } else if (t === 'give_gift' || t === 'guard' || t === 'gift_combo') {
      const prev = groupedGifts[groupedGifts.length - 1];
      const prevType = prev ? getEventType(prev) : '';
      if (prev && t !== 'guard' && prevType !== 'guard'
          && prev.uid === d.uid && prev.user === d.user && prev.name === d.name) {
        const totalCount = (prev.count || 1) + (d.count || 1);
        const totalAmount = actualTotalPrice(prev) + actualTotalPrice(d);
        groupedGifts[groupedGifts.length - 1] = {
          ...prev,
          count: totalCount,
          type: 'give_gift',
          price: totalAmount,
          isPriceTotal: true,
        };
      } else {
        groupedGifts.push(d);
      }
    }
  }

  // Merge two already-sorted lists (scs & groupedGifts) in linear O(M) time
  const monetary: Danmaku[] = [];
  let i = 0;
  let j = 0;
  while (i < scs.length && j < groupedGifts.length) {
    if (scs[i].timestamp <= groupedGifts[j].timestamp) {
      monetary.push(scs[i++]);
    } else {
      monetary.push(groupedGifts[j++]);
    }
  }
  while (i < scs.length) monetary.push(scs[i++]);
  while (j < groupedGifts.length) monetary.push(groupedGifts[j++]);

  return { normal, monetary };
});

const normalList = computed(() => partitionedLists.value.normal);

// ==================== Monetary Filters ====================

const showSC = ref(true);
const showGift = ref(true);
const showGuard = ref(true);

const filteredMonetaryList = computed(() => {
  const list = partitionedLists.value.monetary;
  if (showSC.value && showGift.value && showGuard.value) return list;
  return list.filter(d => {
    const t = getEventType(d);
    if (t === 'super_chat') return showSC.value;
    if (t === 'guard') return showGuard.value;
    if (t === 'give_gift' || t === 'gift_combo') return showGift.value;
    return true;
  });
});

const monetaryTotal = computed(() => {
  return filteredMonetaryList.value.reduce((sum, d) => sum + actualTotalPrice(d), 0);
});

// ==================== Virtual Scrolling ====================

const NORMAL_ROW_HEIGHT = 32;
const SC_CARD_HEIGHT = 90;
const GUARD_CARD_HEIGHT = 80;

const normalScroller = ref<HTMLElement | null>(null);
const monetaryScroller = ref<HTMLElement | null>(null);

const normalVirtualizer = useVirtualizer(computed(() => ({
  count: normalList.value.length,
  getItemKey: (index: number) => normalList.value[index]?.id ?? index,
  getScrollElement: () => normalScroller.value,
  estimateSize: () => NORMAL_ROW_HEIGHT,
  overscan: 10,
  measureElement,
})));

const monetaryVirtualizer = useVirtualizer(computed(() => ({
  count: filteredMonetaryList.value.length,
  getItemKey: (index: number) => filteredMonetaryList.value[index]?.id ?? index,
  getScrollElement: () => monetaryScroller.value,
  estimateSize: (index: number) => {
    const item = filteredMonetaryList.value[index];
    if (!item) return NORMAL_ROW_HEIGHT;
    const t = getEventType(item);
    if (t === 'super_chat') return SC_CARD_HEIGHT;
    if (t === 'guard') return GUARD_CARD_HEIGHT;
    return NORMAL_ROW_HEIGHT;
  },
  overscan: 10,
  measureElement,
})));

const normalVirtualItems = computed(() => {
  const items = normalVirtualizer.value.getVirtualItems();
  const list = normalList.value;
  return items.filter(vi=>list[vi.index]).map((vi: any) => ({ ...vi, item: list[vi.index] }));
});

const monetaryVirtualItems = computed(() => {
  const items = monetaryVirtualizer.value.getVirtualItems();
  const list = filteredMonetaryList.value;
  return items.filter(vi=>list[vi.index]).map((vi: any) => ({ ...vi, item: list[vi.index] }));
});

// ==================== Scroll / Load More ====================

const onNormalScroll = (e: Event) => {
  const t = e.target as HTMLElement;
  if (t.scrollTop + t.clientHeight >= t.scrollHeight - 400) loadMore();
};
const onMonetaryScroll = (e: Event) => {
  const t = e.target as HTMLElement;
  if (t.scrollTop + t.clientHeight >= t.scrollHeight - 400) loadMore();
};

// ==================== Shared User Menu ====================

const userMenuDropdown = ref<any>(null);
const activeUser = ref<Danmaku | null>(null);
const virtualTriggerRef = ref<HTMLElement>({
  getBoundingClientRect: () => DOMRect.fromRect({ x: 0, y: 0, width: 0, height: 0 }),
} as any);

const openUserMenu = (event: MouseEvent, item: Danmaku) => {
  activeUser.value = item;
  const rect = (event.target as HTMLElement).getBoundingClientRect();
  virtualTriggerRef.value = {
    getBoundingClientRect: () => new DOMRect(rect.left, rect.bottom + 4, rect.width, 0),
  } as any;
  nextTick(() => {
    if (userMenuDropdown.value) userMenuDropdown.value.handleOpen();
  });
};

const onUserMenuCommand = (command: string) => {
  if (!activeUser.value) return;
  const user = activeUser.value.user;
  const uid = activeUser.value.uid;
  switch (command) {
    case 'filter': keyword.value='';author.value=uid||user;applySearchQuery();break;
    case 'hide': store.toggleHideUser(uid, user); break;
    case 'profile': if (uid) window.open(`https://space.bilibili.com/${uid}`, '_blank'); break;
    case 'laplace': if (uid) window.open(`https://laplace.live/user/${uid}`, '_blank'); break;
  }
};

// ==================== Resizer State ====================

const splitContainer = ref<HTMLElement | null>(null);


const isResizing = ref(false);
const activeResizer = ref<string | null>(null);
const isMobile = ref(window.innerWidth <= 768);

// ==================== Pane Sizing (flex-grow values) ====================
// These are relative flex-grow values. The ratios determine space distribution.
// MIN_FLEX = below this, a pane auto-hides.

const MIN_FLEX = 0.3;

// Vertical panes (two-column: left / right)
const flexLeft = ref(5);
const flexRight = ref(5);

const flexTop = ref(6);

// Computed hidden states
const isLeftHidden = computed(() => flexLeft.value < MIN_FLEX);
const isRightHidden = computed(() => flexRight.value < MIN_FLEX);
const isTopHidden = computed(() => flexTop.value < MIN_FLEX);

// On mobile, hide right (gifts) by default
onMounted(() => {
  loadMore(true);
  updateMobileStatus();
  if (isMobile.value) {
    flexRight.value = 0;
  }
  window.addEventListener('resize', updateMobileStatus);
  window.addEventListener('mouseup', stopResize);
  window.addEventListener('touchend', stopResize);
  window.addEventListener('touchcancel', stopResize);
});

const updateMobileStatus = () => {
  isMobile.value = window.innerWidth <= 768;
};

// ==================== Resize Logic ====================

let rafId = 0;

const startResize = (id: string, e: MouseEvent | TouchEvent) => {
  activeResizer.value = id;
  isResizing.value = true;
  const cursorMap: Record<string, string> = {
    v1: 'col-resize',
  };
  document.body.style.cursor = cursorMap[id] || 'col-resize';
  document.body.style.userSelect = 'none';
  if ('preventDefault' in e) e.preventDefault();
};

const stopResize = () => {
  if (!isResizing.value) return;
  isResizing.value = false;
  activeResizer.value = null;
  document.body.style.cursor = '';
  document.body.style.userSelect = '';
  if (rafId) { cancelAnimationFrame(rafId); rafId = 0; }
};

const onMouseMove = (e: MouseEvent) => {
  if (!isResizing.value || !activeResizer.value) return;
  if (rafId) return;
  rafId = requestAnimationFrame(() => {
    rafId = 0;
    handleResizeMove(e.clientX, e.clientY);
  });
};

const onTouchMove = (e: TouchEvent) => {
  if (!isResizing.value || !activeResizer.value || e.touches.length === 0) return;
  e.preventDefault();
  if (rafId) return;
  rafId = requestAnimationFrame(() => {
    rafId = 0;
    handleResizeMove(e.touches[0].clientX, e.touches[0].clientY);
  });
};

/**
 * Core resize handler.
 * Uses pointer position relative to splitContainer to directly set flex-grow
 * ratios for the two panes adjacent to the active resizer.
 * Panes that fall below MIN_FLEX auto-hide; hidden panes auto-restore when
 * the resizer is dragged to give them space.
 */
const handleResizeMove = (clientX: number, clientY: number) => {
  const container = splitContainer.value;
  if (!container || !activeResizer.value) return;

  // On mobile (column layout) use Y axis. On desktop for v1/v2 use X axis.
  const useYAxis = isMobile.value;

  let relPos: number;
  let containerSize: number;

  if (useYAxis) {
    // For mobile v1/v2, compute relative to the main container.
    const parentEl = container;
    const parentRect = parentEl?.getBoundingClientRect();
    if (!parentRect) return;
    relPos = Math.max(0, Math.min(parentRect.height, clientY - parentRect.top));
    containerSize = parentRect.height;
  } else {
    const rect = container.getBoundingClientRect();
    relPos = Math.max(0, Math.min(rect.width, clientX - rect.left));
    containerSize = rect.width;
  }

  const fraction = containerSize > 0 ? relPos / containerSize : 0.5;

  if (activeResizer.value === 'v1') {
    // Between left and right
    const totalFlex = flexLeft.value + flexRight.value;
    let newLeft = fraction * totalFlex;
    newLeft = Math.max(0, Math.min(totalFlex, newLeft));

    if (newLeft < MIN_FLEX) {
      flexLeft.value = 0;
      flexRight.value = totalFlex;
    } else if (totalFlex - newLeft < MIN_FLEX) {
      flexRight.value = 0;
      flexLeft.value = totalFlex;
    } else {
      flexLeft.value = newLeft;
      flexRight.value = totalFlex - newLeft;
    }
  }
};

// ==================== Lifecycle ====================

onUnmounted(() => {
  window.removeEventListener('resize', updateMobileStatus);
  window.removeEventListener('mouseup', stopResize);
  window.removeEventListener('touchend', stopResize);
  window.removeEventListener('touchcancel', stopResize);
  if (rafId) cancelAnimationFrame(rafId);
  controller?.abort();
  stopResize();
});
</script>

<style scoped>
.danmaku-container {
  flex: 1;
  display: flex;
  flex-direction: column;
  background-color: var(--bg-primary);
  overflow: hidden;
}

.split-container {
  flex: 1;
  display: flex;
  flex-direction: row;
  overflow: hidden;
  position: relative;
  min-height: 0;
}
.split-container.is-mobile {
  flex-direction: column;
}
.split-container.is-resizing .column-side,
.split-container.is-resizing .pane-inner {
  transition: none !important;
}

/* ═══════ Column Side (vertical panes) ═══════ */
.column-side {
  display: flex;
  flex-direction: column;
  flex: 1 1 0px;
  min-width: 0;
  min-height: 0;
  background-color: var(--bg-primary);
  position: relative;
  overflow: hidden;
  transition: flex 0.15s ease;
}

.column-side.pane-hidden {
  display: none;
}

/* ═══════ Inner pane (within left section) ═══════ */
.pane-inner {
  display: flex;
  flex-direction: column;
  flex: 1 1 0px;
  min-height: 0;
  overflow: hidden;
  transition: flex 0.15s ease;
}
.pane-inner.pane-hidden {
  display: none;
}

/* ═══════ Pane Header ═══════ */
.pane-header {
  padding: 10px 14px;
  font-weight: 600;
  color: var(--text-secondary);
  border-bottom: 1px solid var(--border);
  display: flex;
  justify-content: space-between;
  align-items: center;
  background-color: var(--bg-primary);
  z-index: 10;
  flex-shrink: 0;
  font-size: 1.0rem;
}

.badge {
  background-color: var(--el-color-primary-light-9);
  padding: 1px 7px;
  border-radius: 10px;
  font-size: 0.85rem;
  color: var(--el-color-primary);
  font-weight: 500;
}

/* ═══════ Filter Toggles ═══════ */
.filter-toggles {
  display: inline-flex;
  gap: 4px;
  align-items: center;
  margin: 0 8px;
}

.filter-btn {
  font-size: 0.8rem;
  padding: 2px 8px;
  border-radius: 4px;
  cursor: pointer;
  color: var(--text-tertiary);
  background: var(--bg-secondary);
  border: 1px solid var(--border);
  user-select: none;
  transition: all 0.15s ease;
}

.filter-btn.active {
  color: #fff;
  background: var(--accent);
  border-color: var(--accent);
}

.header-stats {
  display: inline-flex;
  align-items: center;
  gap: 8px;
}

.total-price {
  font-weight: 700;
  font-size: 0.9rem;
  color: #E2B52B;
  white-space: nowrap;
}

/* ═══════ Scrollable List ═══════ */
.scrollable-list {
  flex: 1;
  min-height: 0;
  overflow-y: auto;
  position: relative;
  overscroll-behavior: contain;
}

.pane-empty {
  display: flex;
  justify-content: center;
  align-items: center;
  padding: 20px;
  color: var(--text-tertiary);
  font-size: 0.95rem;
}

/* ═══════ Resizer — vertical ═══════ */
.resizer {
  position: relative;
  z-index: 20;
  display: flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
  touch-action: none;
  user-select: none;
  -webkit-user-select: none;
  outline: none;
  transition: background-color 0.15s ease;
}

.resizer-hidden {
  display: none;
}

.split-container:not(.is-mobile) .resizer.resizer-v {
  width: 1px;
  height: 100%;
  cursor: col-resize;
  background-color: var(--border);
}
.split-container:not(.is-mobile) .resizer.resizer-v::after {
  content: '';
  position: absolute;
  inset: 0;
  left: -4px;
  right: -4px;
  z-index: -1;
}
.split-container:not(.is-mobile) .resizer.resizer-v:hover,
.split-container:not(.is-mobile) .resizer.resizer-v[data-resize-active] {
  background-color: var(--el-color-primary);
}

.split-container:not(.is-mobile) .resizer .resizer-handle {
  display: none;
  border-radius: 4px;
  background-color: var(--el-color-primary);
  opacity: 0;
  transition: opacity 0.15s ease;
}
.split-container:not(.is-mobile) .resizer.resizer-v .resizer-handle {
  width: 4px;
  height: 48px;
}
.split-container:not(.is-mobile) .resizer:hover .resizer-handle,
.split-container:not(.is-mobile) .resizer[data-resize-active] .resizer-handle {
  display: block;
  opacity: 1;
}

/* Mobile resizers (column layout → row-resize) */
.split-container.is-mobile .resizer.resizer-v {
  height: 1px;
  width: 100%;
  cursor: row-resize;
  background-color: var(--border);
}
.split-container.is-mobile .resizer::after {
  content: '';
  position: absolute;
  inset: 0;
  top: -4px;
  bottom: -4px;
  z-index: -1;
}
.split-container.is-mobile .resizer:hover {
  background-color: var(--el-color-primary);
}
.split-container.is-mobile .resizer .resizer-handle {
  display: none;
  width: 48px;
  height: 4px;
  border-radius: 4px;
  background-color: var(--el-color-primary);
  opacity: 0;
  transition: opacity 0.15s ease;
}
.split-container.is-mobile .resizer:hover .resizer-handle {
  display: block;
  opacity: 1;
}

/* ═══════ Danmaku Items ═══════ */
.danmaku-item {
  display: block;
  padding: 3px 10px;
  font-size: 1.0rem;
  line-height: 1.5;
  border: none !important;
  border-radius: 0 !important;
  margin: 0 !important;
  min-height: auto !important;
  box-sizing: border-box;
  border-bottom: 1px solid rgba(128, 128, 128, 0.06) !important;
}

.danmaku-item:last-child {
  border-bottom: none !important;
}

/* ─── Avatar (normal danmaku & gift) ─── */
.dm-avatar {
  width: 20px;
  height: 20px;
  min-width: 20px;
  border-radius: 50%;
  object-fit: cover;
  flex-shrink: 0;
  vertical-align: middle;
}

.dm-avatar-placeholder {
  width: 20px;
  height: 20px;
  min-width: 20px;
  border-radius: 50%;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  color: #fff;
  font-weight: 700;
  font-size: 0.65rem;
  flex-shrink: 0;
  vertical-align: middle;
  line-height: 1;
}

.dm-time {
  display: inline-block;
  margin-right: 4px;
  font-size: 0.9rem;
  line-height: 1.5;
  color: var(--text-tertiary);
  opacity: 0.45;
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
  overflow: hidden;
  vertical-align: middle;
}

.dm-info {
  display: inline-flex;
  align-items: center;
  gap: 3px;
  vertical-align: middle;
}

.dm-meta {
  display: inline-flex;
  align-items: center;
  gap: 2px;
}

.dm-user {
  display: inline-block;
  max-width: 120px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-weight: 600;
  color: var(--text-primary);
  font-size: 0.9rem;
  cursor: pointer;
  line-height: 1.5;
  vertical-align: middle;
}

.dm-user:hover {
  text-decoration: underline;
}

.dm-user.guard-captain {
  color: var(--guard-captain);
}

.dm-user.guard-admiral {
  color: var(--guard-admiral);
}

.dm-user.guard-governor {
  color: var(--guard-governor);
}

.dm-message {
  display: inline;
  color: var(--text-primary);
  white-space: normal;
  word-break: break-all;
  line-height: 1.5;
  vertical-align: middle;
  margin-left: 6px;
}

.dm-jpn {
  color: var(--text-secondary);
  font-size: 0.9rem;
  margin-left: 4px;
  opacity: 0.75;
}

/* ═══════ Monetary Items ═══════ */
.monetary-item {
  padding: 4px 8px;
  line-height: 1.5;
}

/* ═══════ SC Two-Segment Card ═══════ */
.sc-card {
  border-radius: 8px;
  overflow: hidden;
  border: 1.5px solid transparent;
  margin: 2px 0;
}

.sc-card-header {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 8px;
  border-bottom: 1.5px solid transparent;
}

.sc-card-body {
  padding: 8px 10px;
  line-height: 1.6;
  word-break: break-all;
  font-size: 0.9rem;
}

/* Avatar placeholder (shared between SC & Guard) */
.sc-avatar-wrap {
  width: 36px;
  height: 36px;
  min-width: 36px;
  border-radius: 50%;
  overflow: hidden;
  flex-shrink: 0;
}

.sc-avatar-img {
  width: 100%;
  height: 100%;
  object-fit: cover;
  border-radius: 50%;
}

.sc-avatar {
  width: 100%;
  height: 100%;
  border-radius: 50%;
  display: flex;
  align-items: center;
  justify-content: center;
  color: #fff;
  font-weight: 700;
  font-size: 0.9rem;
}

.sc-header-info {
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
  flex: 1;
}

.sc-header-top {
  display: flex;
  align-items: center;
  gap: 4px;
  min-width: 0;
}

.sc-header-bottom {
  display: flex;
  align-items: center;
  gap: 8px;
}

.sc-username {
  font-weight: 600;
  font-size: 0.9rem;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  cursor: pointer;
  color: var(--text-primary);
}

.sc-username:hover {
  text-decoration: underline;
}

.sc-price {
  font-weight: 700;
  font-size: 0.9rem;
  flex-shrink: 0;
}

.sc-time {
  font-size: 0.9rem;
  opacity: 0.55;
  white-space: nowrap;
}

.sc-jpn {
  opacity: 0.7;
  font-size: 0.9rem;
  margin-left: 4px;
}

/* ═══════ Guard Toast-Style Card ═══════ */
.guard-card {
  border-radius: 8px;
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 10px 12px;
  margin: 2px 0;
  color: rgba(0, 0, 0, 0.85);
}

html.dark-mode .guard-card,
html.dark .guard-card {
  color: #fff;
}

.guard-avatar-wrap {
  width: 40px;
  height: 40px;
  min-width: 40px;
  border-radius: 50%;
  overflow: hidden;
  flex-shrink: 0;
  border: 2px solid rgba(255, 255, 255, 0.3);
}

html.dark-mode .guard-avatar-wrap,
html.dark .guard-avatar-wrap {
  border-color: rgba(255, 255, 255, 0.3);
}

html:not(.dark-mode):not(.dark) .guard-avatar-wrap {
  border-color: rgba(0, 0, 0, 0.15);
}

.guard-avatar-img {
  width: 100%;
  height: 100%;
  object-fit: cover;
  border-radius: 50%;
}

.guard-avatar {
  width: 100%;
  height: 100%;
  border-radius: 50%;
  display: flex;
  align-items: center;
  justify-content: center;
  color: #fff;
  font-weight: 700;
  font-size: 0.9rem;
}

.guard-content {
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
  flex: 1;
}

.guard-top-row {
  display: flex;
  align-items: center;
  gap: 8px;
  min-width: 0;
}

.guard-username {
  font-weight: 600;
  font-size: 0.9rem;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  cursor: pointer;
  color: var(--text-primary);
}

.guard-username:hover {
  text-decoration: underline;
  opacity: 0.9;
}

.guard-price-row {
  display: flex;
  align-items: baseline;
  gap: 1px;
}

.guard-price-currency {
  font-size: 0.9rem;
  font-weight: 500;
  opacity: 0.8;
}

.guard-price-figure {
  font-size: 1.1rem;
  font-weight: 800;
  letter-spacing: -0.02em;
}

.guard-message {
  font-size: 0.9rem;
  opacity: 0.8;
  line-height: 1.4;
  display: flex;
  align-items: center;
  gap: 6px;
}

.guard-action {
  font-weight: 600;
}

.guard-time {
  font-size: 0.9rem;
  opacity: 0.5;
  white-space: nowrap;
}

.guard-icon {
  height: 60px;
  min-height: 60px;
  width: auto;
  flex-shrink: 0;
  object-fit: contain;
  align-self: center;
  opacity: 0.9;
  filter: drop-shadow(0 1px 2px rgba(0, 0, 0, 0.2));
}

.gift-name {
  font-weight: 600;
  color: var(--gift-name);
  font-size: 0.9rem;
  flex-shrink: 0;
}

.gift-count {
  color: var(--text-secondary);
  font-size: 0.9rem;
  font-weight: 500;
}

.combo-count {
  color: #E09443;
  font-weight: 700;
}

.gift-price {
  color: var(--text-secondary);
  font-size: 0.9rem;
  opacity: 0.8;
}

.guard-badge-inline {
  display: inline-flex;
  align-items: center;
  padding: 1px 6px;
  border-radius: 4px;
  font-size: 0.85rem;
  font-weight: 700;
  background-color: rgba(171, 26, 50, 0.12);
  color: #AB1A32;
  flex-shrink: 0;
}

.guard-price {
  color: var(--text-secondary);
  font-size: 0.85rem;
  opacity: 0.8;
}

.generic-type {
  display: inline-flex;
  align-items: center;
  padding: 1px 6px;
  border-radius: 4px;
  font-size: 0.85rem;
  font-weight: 600;
  background-color: var(--el-color-primary-light-9);
  color: var(--el-color-primary);
  flex-shrink: 0;
}

/* ═══════ User Menu Dropdown ═══════ */
:deep(.user-menu-popover) {
  padding: 8px !important;
  border-radius: 12px !important;
  box-shadow: var(--shadow-md) !important;
  border: 1px solid var(--border) !important;
  background-color: var(--bg-card) !important;
}
:deep(.user-menu-popover .el-dropdown-menu) {
  border: none !important;
  box-shadow: none !important;
  background-color: transparent !important;
  padding: 0 !important;
}
:deep(.user-menu-popover .el-dropdown-menu__item) {
  padding: 8px 12px !important;
  display: flex !important;
  align-items: center !important;
  gap: 12px !important;
  font-size: 0.9rem !important;
  color: var(--text-primary) !important;
  border-radius: 6px !important;
}
:deep(.user-menu-popover .el-dropdown-menu__item:hover) {
  background-color: var(--bg-hover) !important;
  color: var(--accent) !important;
}
:deep(.user-menu-popover .el-dropdown-menu__item.is-disabled) {
  opacity: 0.5 !important;
  cursor: not-allowed !important;
}

.menu-icon {
  font-size: 1.1rem;
  width: 20px;
  display: flex;
  justify-content: center;
}

/* ═══════ Wealth Level (荣耀等级) ═══════ */
.wealth-level-img {
  display: inline-block;
  flex-shrink: 0;
  height: 18px;
  width: auto;
  object-fit: contain;
  vertical-align: middle;
}

/* ═══════ Emoticons (表情) ═══════ */
:deep(.emoticon-img) {
  display: inline-block;
  height: 1.2em;
  width: auto;
  max-height: 24px;
  vertical-align: middle;
  margin: 0 1px;
  object-fit: contain;
}

.full-mode {
  --bg-primary:var(--base);
  --bg-secondary:var(--soft);
  --text-primary:var(--fg);
  --text-secondary:var(--minor);
  --text-tertiary:var(--minor);
  --border:var(--rule);
  --el-color-primary:var(--tone);
  --el-color-primary-light-9:var(--soft);
  --el-mask-color:color-mix(in srgb, color-mix(in srgb, var(--base) 90%, var(--tone) 10%) 92%, transparent);
  --gift-name:var(--hot);
  height: max(520px, calc(100dvh - 116px));
  min-height:0;
}
.full-mode :deep(.el-loading-mask) {
  background-color: var(--el-mask-color);
  backdrop-filter: blur(4px);
  -webkit-backdrop-filter: blur(4px);
}
.full-mode :deep(.el-loading-spinner .path) {
  stroke: var(--tone);
}
.full-mode :deep(.el-loading-spinner .el-loading-text) {
  color: var(--minor);
  font-size: 13px;
  margin-top: 8px;
}
.full-controls,.full-find{display:flex;align-items:center;gap:10px;flex-wrap:wrap}
.full-controls{padding:4px 0 10px;flex:none}
.full-find{margin-right:auto}
.full-mode .full-controls button{font-size:13px;color:var(--tone);min-height:33px}
.full-mode .filter-btn.active{color:var(--ink);background:var(--tone);border-color:var(--tone)}
.full-mode .sc-card-header{color:#192744;--text-primary:#192744}
.full-mode .sc-time{opacity:.82}
.full-mode .sc-username,.full-mode .guard-username{color:inherit}
.full-mode .guard-top-row{color:inherit}
.full-mode .sc-price{filter:brightness(.75)}
.full-mode .dm-user{margin-right:4px}
.full-mode .dm-message{margin-left:4px}
.full-mode .dm-meta{gap:4px}
.full-mode .total-price{color:var(--tone)}
.full-mode .full-controls input{background:var(--soft);padding:7px 10px;width:145px;font-size:13px;border:1px solid var(--rule);border-radius:6px}
.full-mode input::placeholder{color:var(--minor)}
.full-mode .danmaku-item{font-size:var(--full-font);overflow-wrap:anywhere}
.full-mode .dm-time{opacity:1;font-size:.83em;min-width:auto}
.full-mode .dm-user{font-size:.94em;white-space:normal;max-width:none;overflow-wrap:anywhere}
.full-mode .dm-message{font-size:1em}
.full-mode :is(.dm-info,.guard-top-row,.sc-header-top,.pane-header){flex-wrap:wrap;max-width:100%;height:auto;row-gap:3px}
.full-mode .resizer.resizer-v{min-width:5px}
.full-mode .is-mobile .resizer.resizer-v{min-height:8px}
.full-mode .pane-header{font-size:14px;gap:5px;padding:5px 9px}
.full-mode :is(.sc-username,.guard-username){white-space:normal;overflow:visible}
@media(max-width:768px){
 .full-mode{height:max(480px,calc(100dvh - 160px))}
 .full-controls,.full-find{gap:5px}
 .full-find{order:4;flex:1 1 100%}
 .full-mode .full-controls input{min-width:0;flex:1;font-size:13px}
}
</style>
