<template>
  <div class="encore" :style="{ background: style['--base'] }">
    <div class="venue stage-theme recommendations" :data-artist="light ? '1' : '0'" :style="style">
      <header class="stage-head">
        <SiteLogo />
        <router-link to="/" class="more artists-link home-link"><span>←</span> 返回主页</router-link>
        <router-link to="/vup-list" class="more artists-link">全部主播 <span>↗</span></router-link>
        <Header v-model:dark="dark" :theme-style="style" />
      </header>

      <StagePoster :key="active?.vup.uid" :vup="active?.vup" class="picks-poster" aria-label="当季推荐">
        <div class="byline">
          <div class="eyebrow">SEASONAL PICKS</div>
          <h1>当季推荐</h1>
          <p v-if="entries.length" class="bio">
            收录 {{ entries.length }} 位主播
            <span aria-hidden="true">·</span>
            <span class="live-count">{{ liveCount }} 位直播中</span>
          </p>
        </div>
      </StagePoster>

      <main v-if="active" class="picks-desk">
        <nav class="tier-board" aria-label="当季推荐榜单">
          <section
            v-for="group in groups"
            :key="group.tier"
            class="tier-row"
            :aria-label="group.tier + ' 档'"
            :style="{ '--tier': accents[group.tier] }"
          >
            <h2 class="tier-label">{{ group.tier }}</h2>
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
            <small class="tier-count">
              <template v-if="group.items.length">
                <svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
                  <path d="M3 7l5 4 4-7 4 7 5-4-2 11H5zm2 12h14v2H5z" />
                  <circle cx="3" cy="7" r="1.5" />
                  <circle cx="12" cy="4" r="1.5" />
                  <circle cx="21" cy="7" r="1.5" />
                </svg>
                {{ group.items.length }} 位
              </template>
              <span v-else>—</span>
            </small>
          </section>
        </nav>

        <RecommendProfile v-if="!narrow" :entry="active" :accent="accents[active.tier]" :light="light" />
        <el-dialog
          v-else
          v-model="dialogVisible"
          :title="active.vup.name"
          width="min(92vw, 440px)"
          align-center
          destroy-on-close
          class="picks-dialog"
        >
          <RecommendProfile :entry="active" :accent="accents[active.tier]" :light="light" />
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
import { useStageTheme } from '../composables/useStageTheme'
import { prefetchVupSessions } from '../composables/useVupSessions'
import type { RecommendTier, VupInfo } from '../api/danmaku'
import '../components/encore/encore.css'

const router = useRouter()
const store = useDanmakuStore()
const previewUid = ref('')
const failedAvatars = ref(new Set<string>())
const loadFailed = ref(false)
const dialogVisible = ref(false)
const dialogQuery = window.matchMedia('(max-width: 760px), (hover: none)')
const narrow = ref(dialogQuery.matches)
const actionLabel = computed(() => (narrow.value ? '查看推荐详情' : '进入弹幕主页'))

const tiers: RecommendTier[] = ['SSR', 'SR', 'R']

const groups = computed(() =>
  tiers.map((tier) => {
    const items = store.vups
      .flatMap((vup) => {
        if (vup.recommendConfig?.tier !== tier) return []
        const total = vup.recommendConfig.dimensions.reduce((sum, d) => sum + d.value, 0)
        return [{ vup, tier, total, score: Math.round(total * 10) / 10 }]
      })
      .sort((a, b) =>
        b.total - a.total ||
        Number(b.vup.isLiving) - Number(a.vup.isLiving) ||
        a.vup.name.localeCompare(b.vup.name, 'zh-CN'),
      )
    return { tier, items }
  }),
)

const entries = computed(() => groups.value.flatMap((group) => group.items))
const liveCount = computed(() => entries.value.filter((entry) => entry.vup.isLiving).length)
// 预览只更新本页，进入主播主页后才切换全站选中的主播。
const active = computed(() => entries.value.find((entry) => entry.vup.uid === previewUid.value) ?? entries.value[0])
const { light, style, dark } = useStageTheme(computed(() => active.value?.vup ?? null))
const accents = computed<Record<RecommendTier, string>>(() =>
  light.value
    ? { SSR: '#88570f', SR: '#6746a3', R: '#1e6878' }
    : { SSR: '#ffd474', SR: '#d6b4ff', R: '#89def1' },
)

let previewTimer: ReturnType<typeof setTimeout> | undefined
function cancelPreview() {
  clearTimeout(previewTimer)
}
function preview(vup: VupInfo) {
  cancelPreview()
  if (previewUid.value === vup.uid) return
  previewUid.value = vup.uid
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
.encore .recommendations {
  --space: max(clamp(16px, 3.65cqw, 64px), (100cqw - 1660px) / 2);
  --nav-height: clamp(50px, 3.1cqw, 56px);
  --intro-height: clamp(166px, 13cqw, 230px);
  --bleed: clamp(132px, 11cqw, 195px);
  --glow: var(--foil);
  --surface: color-mix(in srgb, var(--base) 56%, transparent);
  --minor: color-mix(in srgb, var(--fg) 74%, var(--base));
  --rule: color-mix(in srgb, var(--fg) 17%, transparent);
  --highlight: color-mix(in srgb, var(--foil) 40%, var(--accent));
  max-width: none;
  display: flex;
  flex-direction: column;
  background:
    radial-gradient(ellipse 34% 33% at 101% 105%, var(--glow), transparent),
    radial-gradient(ellipse 46% 23% at 10% 107%, color-mix(in srgb, var(--glow) 58%, transparent), transparent),
    radial-gradient(ellipse 46% 56% at 101% 19%, color-mix(in srgb, var(--glow) 76%, transparent), transparent),
    radial-gradient(ellipse 58% 34% at 20% 6%, color-mix(in srgb, var(--glow) 38%, transparent), transparent),
    linear-gradient(125deg, var(--base), var(--soft));
}
.encore .recommendations[data-artist='1'] {
  --glow: color-mix(in srgb, var(--foil) 44%, var(--base));
  --surface: color-mix(in srgb, var(--base) 64%, transparent);
  --highlight: var(--accent);
}
.recommendations .stage-head {
  flex: none;
  min-height: var(--nav-height);
  background: linear-gradient(100deg, var(--surface), color-mix(in srgb, var(--base) 26%, transparent) 56%, var(--surface));
  backdrop-filter: blur(7px);
}
.recommendations .stage-head .home-link {
  margin-left: auto;
}
.recommendations .stage-head .artists-link {
  color: var(--fg);
  font-weight: 600;
  padding: 6px 12px;
  border-radius: 20px;
  background: var(--surface);
}
.recommendations .stage-head .artists-link:hover,
.recommendations :deep(.encore-settings .tools:hover) {
  background: var(--soft);
  color: var(--fg);
}
.recommendations :deep(.encore-settings .tools) {
  color: var(--fg);
}

/* 封面从导航背后延伸到榜单，正文和页脚沿用同一份主播色板。 */
.encore .venue.recommendations .picks-poster {
  flex: none;
  margin-top: calc(-1 * var(--nav-height));
  height: calc(var(--nav-height) + var(--intro-height) + var(--bleed));
  margin-bottom: calc(-1 * var(--bleed));
  background: none;
}
.encore .venue.recommendations .picks-poster::before {
  content: none;
}
.encore .venue.recommendations .picks-poster::after {
  background:
    radial-gradient(ellipse 18% 60% at 102% 34%, var(--glow), transparent),
    radial-gradient(ellipse 18% 45% at -7% 44%, color-mix(in srgb, var(--glow) 68%, transparent), transparent);
}
.picks-poster :deep(.art) {
  inset: 0 0 0 16%;
  mask-image: linear-gradient(90deg, transparent 4%, #0002 29%, #0006 51%, #000 74%, #000 97%, transparent);
}
.picks-poster :deep(.art img) {
  mask-image: linear-gradient(#000 35%, #000d 52%, #0004 76%, transparent);
  object-position: 50% 56%;
}
.picks-poster :deep(.beam) {
  opacity: 0.5;
  mask-image: linear-gradient(black 38%, transparent 86%);
}
.picks-poster :deep(.halo) {
  opacity: 0.23;
  top: 38%;
  mask-image: linear-gradient(black, transparent 78%);
}
.picks-poster :deep(.stars) {
  opacity: 0.55;
  mask-image: linear-gradient(90deg, transparent 20%, black 44%, transparent 77%, black);
}
.picks-poster :deep(.stars i) {
  background: var(--highlight);
}
.picks-poster :deep(.stars)::before,
.picks-poster :deep(.stars)::after {
  content: '';
  position: absolute;
  width: clamp(20px, 2.5cqw, 44px);
  aspect-ratio: 2;
  top: 32%;
  right: 3%;
  border-radius: 100% 0;
  transform: rotate(-20deg);
  background: white;
  box-shadow: 0 0 20px 5px var(--cool);
  filter: blur(2px);
}
.picks-poster :deep(.stars)::after {
  top: 54%;
  right: 57%;
  transform: rotate(-12deg) scale(0.55);
  opacity: 0.6;
}
.encore .recommendations .picks-poster .byline {
  top: calc(var(--nav-height) + var(--intro-height) / 2);
  bottom: auto;
  transform: translateY(-50%);
}
.picks-poster .eyebrow {
  color: var(--minor);
  letter-spacing: 0.14em;
}
.picks-poster .eyebrow::after {
  content: '';
  height: 1px;
  width: 5em;
  background: currentColor;
}
.encore .picks-poster .byline h1 {
  font: 900 clamp(38px, 4.2cqw, 74px)/1.18 'Microsoft YaHei', 'PingFang SC', sans-serif;
  transform: skewX(-8deg);
  letter-spacing: 0.07em;
  margin: 0.13em 0 0.2em;
}
.encore .picks-poster .byline h1::after {
  color: var(--foil);
  top: 22%;
  text-shadow: 0 0 18px color-mix(in srgb, var(--foil) 60%, transparent);
}
.picks-poster .bio, .live-count {
  display: flex;
  align-items: center;
  gap: 0.75em;
}
.picks-poster .bio {
  font-size: clamp(13px, 0.95cqw, 16px);
  color: var(--fg);
}
.live-count {
  gap: 0.45em;
}
.live-count::before {
  content: '';
  width: 0.55em;
  height: 0.55em;
  background: #55dfb2;
  border-radius: 50%;
  box-shadow: 0 0 8px #41da9d66;
}
.picks-desk {
  position: relative;
  flex: 1;
  padding: 0 var(--space);
}
.recommendations footer {
  font-family: inherit;
  font-size: clamp(12px, 0.82cqw, 14px);
  color: var(--fg);
  padding-block: 14px 18px;
}
.tier-board {
  margin-bottom: clamp(14px, 1.35cqw, 24px);
  border-top: 1px solid var(--rule);
  background: linear-gradient(105deg, var(--surface), color-mix(in srgb, var(--base) 32%, transparent));
}
.tier-board .tier-row {
  display: grid;
  grid-template-columns: clamp(92px, 9cqw, 158px) minmax(0, 1fr) clamp(76px, 7cqw, 122px);
  align-items: center;
  position: relative;
  min-height: clamp(52px, 3.4cqw, 60px);
  border-bottom: 1px solid var(--rule);
}
.tier-row::before {
  content: '';
  position: absolute;
  inset: 0 auto 0 0;
  width: 4px;
  border-radius: 4px;
  background: var(--tier);
  box-shadow: 0 0 12px color-mix(in srgb, var(--tier) 32%, transparent);
}
.tier-row .tier-label {
  padding-left: clamp(16px, 2cqw, 36px);
  font: italic 800 clamp(22px, 1.75cqw, 31px)/1 Arial, sans-serif;
  color: var(--tier);
}
.tier-row .tier-count {
  display: flex;
  align-items: center;
  justify-content: flex-end;
  gap: 6px;
  padding-right: clamp(16px, 1.8cqw, 32px);
  font-size: clamp(12px, 0.9cqw, 16px);
  color: var(--tier);
  white-space: nowrap;
}
.tier-count svg {
  width: 1.35em;
  height: 1.35em;
}
.tier-count span {
  color: var(--minor);
}
.artists {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px clamp(22px, 2.2cqw, 38px);
  padding: 6px 0;
}
.artists .pick-artist {
  max-width: min(100%, 240px);
  gap: clamp(10px, 1cqw, 18px);
  padding: 4px 0;
  font-size: clamp(14px, 1.03cqw, 18px);
  font-weight: 600;
}
.pick-artist:is(:hover, :focus-visible, [aria-current]) .portrait {
  outline: 1.5px solid var(--tier);
  outline-offset: 2px;
}

.portrait {
  position: relative;
  display: grid;
  place-items: center;
  flex: none;
  width: 40px;
  height: 40px;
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
  .recommendations .stage-head .artists-link {
    padding: 6px 8px;
  }
  .picks-poster :deep(.art) {
    inset: 0 0 0 5%;
    mask-image: linear-gradient(90deg, transparent 6%, #0002 38%, #000 70%, #000 96%, transparent);
  }
  .picks-poster :deep(.art img) {
    mask-image: linear-gradient(#000 35%, #000b 52%, transparent 90%);
    object-position: 64% 47%;
  }
  .encore .picks-poster .byline h1 {
    font-size: clamp(31px, 8.9cqw, 44px);
  }
  .picks-poster .eyebrow {
    font-size: 10px;
  }
  .picks-poster .bio {
    font-size: 12px;
    gap: 6px;
  }
  .tier-board .tier-row {
    grid-template-columns: clamp(52px, 14cqw, 76px) minmax(0, 1fr);
    grid-template-rows: 1fr 1fr;
  }
  .tier-row .tier-label {
    padding: 0;
    align-self: end;
    text-align: center;
    font-size: 18px;
  }
  .tier-row .tier-count {
    grid-area: 2 / 1;
    align-self: start;
    justify-content: center;
    padding: 0;
    margin-top: 3px;
    color: var(--minor);
  }
  .tier-count svg {
    display: none;
  }
  .tier-empty, .artists {
    grid-area: 1 / 2 / -1 / 3;
  }
  .tier-empty {
    padding-left: 10px;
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
    padding: 4px 3px;
    font-size: 12px;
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
