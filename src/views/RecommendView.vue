<template>
  <div class="encore" :style="{ background: style['--base'] }">
    <div class="venue stage-theme recommendations" :data-artist="light ? '1' : '0'" :style="style">
      <header class="stage-head">
        <SiteLogo />
        <router-link to="/" class="more recommend-link"><span>←</span> 返回主页</router-link>
        <router-link to="/vup-list" class="more artists-link">全部主播 <span>↗</span></router-link>
        <Header v-model:dark="dark" :theme-style="style" />
      </header>

      <StagePoster :key="active?.vup.uid" :vup="active?.vup" class="picks-poster" aria-label="当季推荐">
        <div class="byline">
          <div class="eyebrow">SEASONAL PICKS</div>
          <h1>当季推荐</h1>
          <p v-if="entries.length" class="bio">收录 {{ entries.length }} 位主播　·　{{ liveCount }} 位直播中</p>
        </div>
      </StagePoster>

      <main v-if="active" class="picks-desk">
        <nav class="tier-board" aria-label="当季推荐榜单">
          <section
            v-for="group in groups"
            :key="group.tier"
            class="tier-row"
            :aria-label="group.tier + ' 档'"
            :style="{ '--tier': group.accent }"
          >
            <div class="tier-label">
              <h2>{{ group.tier }}</h2>
              <small v-if="group.items.length">{{ group.items.length }} 位</small>
            </div>
            <div v-if="group.items.length" class="artists">
              <button
                v-for="entry in group.items"
                :key="entry.vup.uid"
                type="button"
                class="pick-artist"
                :aria-current="!narrow && entry === active ? 'true' : undefined"
                :aria-haspopup="narrow ? 'dialog' : undefined"
                :title="entry.vup.name + (entry.vup.isLiving ? ' · 直播中' : '') + ' · ' + actionLabel"
                :aria-label="[entry.vup.name, group.tier, entry.vup.isLiving && '直播中', actionLabel].filter(Boolean).join('，')"
                @pointerenter="onHover(entry.vup, $event)"
                @pointerleave="cancelPreview"
                @focus="preview(entry.vup)"
                @click="select(entry.vup)"
              >
                <span class="portrait" :class="{ living: entry.vup.isLiving }">
                  <img
                    v-if="!failedAvatars.has(entry.vup.uid)"
                    :src="entry.vup.avatarUrl"
                    loading="lazy"
                    alt=""
                    @error="failedAvatars.add(entry.vup.uid)"
                  />
                  <span v-else>{{ entry.vup.name.slice(0, 1) }}</span>
                </span>
                <span class="artist-name">{{ entry.vup.name }}</span>
              </button>
            </div>
            <small v-else class="tier-empty">暂未收录</small>
          </section>
        </nav>

        <RecommendProfile v-if="!narrow" :entry="active" :light="light" />
        <el-dialog
          v-else
          v-model="dialogVisible"
          :title="active.vup.name"
          width="min(92vw, 440px)"
          align-center
          destroy-on-close
          class="picks-dialog"
        >
          <RecommendProfile :entry="active" :light="light" />
        </el-dialog>
      </main>
      <div v-else class="empty" role="status">
        <template v-if="store.vupLoading">正在加载当季推荐…</template>
        <template v-else-if="loadFailed">
          推荐名单加载失败
          <button type="button" class="more" @click="loadArtists">重新加载</button>
        </template>
        <template v-else>
          本季暂无推荐主播
          <router-link to="/vup-list" class="more">浏览全部主播 ↗</router-link>
        </template>
      </div>

      <footer>
        <span>VUP 弹幕站</span>
        <div class="footer-links">
          <router-link to="/">返回主页</router-link>
          <router-link to="/vup-list">全部主播 ↗</router-link>
        </div>
      </footer>
    </div>
  </div>
</template>

<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import Header from '../components/Header.vue'
import SiteLogo from '../components/SiteLogo.vue'
import StagePoster from '../components/encore/StagePoster.vue'
import RecommendProfile from '../components/RecommendProfile.vue'
import { useDanmakuStore } from '../stores/danmakuStore'
import { useStageTheme, prefetchStageTheme } from '../composables/useStageTheme'
import { prefetchVupSessions } from '../composables/useVupSessions'
import type { RecommendTier, VupInfo } from '../api/danmaku'
import '../components/encore/encore.css'

const router = useRouter()
const store = useDanmakuStore()
const { light, style, dark } = useStageTheme(computed(() => store.currentVup))
const previewUid = ref('')
const failedAvatars = ref(new Set<string>())
const loadFailed = ref(false)
const dialogVisible = ref(false)
const dialogQuery = window.matchMedia('(max-width: 760px), (hover: none)')
const narrow = ref(dialogQuery.matches)
const actionLabel = computed(() => (narrow.value ? '查看推荐详情' : '进入弹幕主页'))

const tiers: { tier: RecommendTier; dark: string; light: string }[] = [
  { tier: 'SSR', dark: '#e4be73', light: '#916116' },
  { tier: 'SR', dark: '#c4a8f2', light: '#6746a3' },
  { tier: 'R', dark: '#88c5cf', light: '#2f6d79' },
]

const groups = computed(() =>
  tiers.map(({ tier, light: day, dark: night }) => {
    const accent = light.value ? day : night
    const items = store.vups
      .flatMap((vup) => {
        if (vup.recommendConfig?.tier !== tier) return []
        const total = vup.recommendConfig.dimensions.reduce((sum, d) => sum + d.value, 0)
        return [{ vup, tier, accent, total, score: Math.round(total * 10) / 10 }]
      })
      .sort((a, b) =>
        b.total - a.total ||
        Number(b.vup.isLiving) - Number(a.vup.isLiving) ||
        a.vup.name.localeCompare(b.vup.name, 'zh-CN'),
      )
    return { tier, accent, items }
  }),
)

const entries = computed(() => groups.value.flatMap((group) => group.items))
const liveCount = computed(() => entries.value.filter((entry) => entry.vup.isLiving).length)
// 预览只更新本页，进入主播主页后才切换全站选中的主播。
const active = computed(() => entries.value.find((entry) => entry.vup.uid === previewUid.value) ?? entries.value[0])

let previewTimer: ReturnType<typeof setTimeout> | undefined
function cancelPreview() {
  clearTimeout(previewTimer)
}
function preview(vup: VupInfo) {
  cancelPreview()
  if (previewUid.value === vup.uid) return
  previewUid.value = vup.uid
  prefetchStageTheme(vup)
  prefetchVupSessions(vup)
}
function onHover(vup: VupInfo, event: PointerEvent) {
  // 横向移过多位主播时，只为停留的那位加载封面和场次。
  if (!narrow.value && event.pointerType === 'mouse') {
    previewTimer = setTimeout(() => preview(vup), 150)
  }
}
function select(vup: VupInfo) {
  if (narrow.value) {
    preview(vup)
    dialogVisible.value = true
  } else {
    router.push({ name: 'streamer-danmaku', params: { uid: vup.uid } })
  }
}
function updateLayout() {
  cancelPreview()
  narrow.value = dialogQuery.matches
  dialogVisible.value = false
}
async function loadArtists() {
  loadFailed.value = false
  try {
    await store.loadVups()
  } catch {
    loadFailed.value = true
  }
}
onMounted(() => {
  loadArtists()
  dialogQuery.addEventListener('change', updateLayout)
})
onUnmounted(() => {
  cancelPreview()
  dialogQuery.removeEventListener('change', updateLayout)
})
</script>

<style scoped>
.recommendations .recommend-link {
  margin-left: auto;
}
.encore .recommendations .picks-poster {
  height: clamp(158px, 14.5cqw, 218px);
}
.picks-poster :deep(.art) {
  mask-image: linear-gradient(90deg, transparent 6%, #0004 33%, #000 70%);
}
.picks-poster .eyebrow {
  letter-spacing: 0.17em;
}
.picks-poster .bio {
  color: var(--fg);
  opacity: 0.85;
}
.picks-desk {
  padding: 0 var(--space);
}
.tier-board {
  margin: 6px 0 10px;
  border-top: 1px solid var(--rule);
}
.tier-board .tier-row {
  display: grid;
  grid-template-columns: clamp(80px, 8cqw, 116px) minmax(0, 1fr);
  align-items: stretch;
  border-bottom: 1px solid var(--rule);
}
.tier-label {
  display: grid;
  place-content: center;
  justify-items: center;
  gap: 3px;
  padding: 9px 0;
  color: var(--tier);
  border-left: 3px solid var(--tier);
  background: linear-gradient(90deg, color-mix(in srgb, var(--tier) 16%, transparent), transparent);
}
.tier-label h2 {
  font: italic 700 clamp(21px, 2.1cqw, 28px)/1 Georgia, serif;
}
.tier-label small {
  line-height: 1.1;
}
.tier-empty {
  align-self: center;
  padding-left: var(--pad);
}
.artists {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px 12px;
  padding: 12px 0 12px var(--pad);
}
.artists .pick-artist {
  max-width: min(100%, 240px);
  padding: 5px 14px 5px 6px;
  font-size: 13px;
  font-weight: 600;
  border-radius: 30px;
  background: color-mix(in srgb, var(--soft) 60%, transparent);
  border: 1px solid var(--rule);
}
.artists .pick-artist:is(:hover, :focus-visible, [aria-current]) {
  color: var(--tier);
  border-color: var(--tier);
  background: color-mix(in srgb, var(--tier) 10%, transparent);
}
.portrait {
  position: relative;
  display: grid;
  place-items: center;
  flex: none;
  width: 36px;
  height: 36px;
  background: var(--soft);
  border-radius: 50%;
}
.portrait img {
  width: 100%;
  height: 100%;
  object-fit: cover;
  border-radius: inherit;
}
.portrait.living::after {
  content: '';
  position: absolute;
  bottom: 0;
  right: 0;
  width: 8px;
  height: 8px;
  background: var(--live);
  border: 2px solid var(--base);
  border-radius: 50%;
}
.artist-name {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.empty .more {
  display: block;
  margin-top: 12px;
}
@container (max-width: 700px) {
  .picks-poster :deep(.art) {
    mask-image: linear-gradient(90deg, transparent 22%, #0003 48%, #000 75%);
  }
  .tier-board .tier-row {
    grid-template-columns: clamp(48px, 14cqw, 70px) minmax(0, 1fr);
  }
  .tier-label h2 {
    font-size: 18px;
  }
  .artists {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(72px, 1fr));
    gap: 8px 0;
    padding: 10px 0 10px 4px;
    align-items: start;
  }
  .artists .pick-artist {
    flex-direction: column;
    gap: 5px;
    background: none;
    border: none;
    padding: 2px 3px;
    font-size: 12px;
    border-radius: 6px;
  }
  .artist-name {
    width: 100%;
    display: -webkit-box;
    -webkit-box-orient: vertical;
    -webkit-line-clamp: 2;
    white-space: normal;
    overflow-wrap: anywhere;
  }
}
@media (max-width: 760px), (hover: none) {
  .picks-desk :deep(.picks-dialog) {
    --el-dialog-bg-color: var(--base);
    --el-dialog-padding-primary: 18px;
    border-radius: 12px;
    border: 1px solid var(--rule);
  }
  .picks-desk :deep(.el-dialog__header) {
    padding: 0;
  }
  .picks-desk :deep(.el-dialog__title) {
    display: none;
  }
}
</style>
