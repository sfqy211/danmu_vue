<template>
  <div ref="scroll" class="encore" :style="style['--base'] ? { background: style['--base'] } : undefined" @scroll.passive="onScroll">
    <div class="venue stage-theme" :data-artist="light ? '1' : '0'" :data-layout="layout" :style="style">
      <header class="stage-head">
        <SiteLogo />
        <a
          v-if="vup && condensed"
          class="mini-profile"
          :href="vup.livestreamUrl"
          target="_blank"
          rel="noopener noreferrer"
        >
          <img :src="vup.avatarUrl" alt="" />{{ vup.name }} · 进入直播间 ↗
        </a>
        <ArtistSwitcher v-if="vup" :current="vup" :artists="store.vups" @select="switchArtist" />
        <router-link to="/recommend" class="more recommend-link">当季推荐 <span>✦</span></router-link>
        <router-link to="/vup-list" class="more artists-link">全部主播 <span>↗</span></router-link>
        <Header ref="tools" v-model:dark="dark" :theme-style="style" />
      </header>
      <template v-if="vup">
        <VupHero :key="vup.uid + '-' + (vup.themeConfig?.heroImageUrl || '')" :vup="vup" :sign="sign" />
        <div v-if="vup.hasMonitor" class="desk">
          <Sidebar
            :key="vup.uid"
            :sessions="sessions"
            :selected="active?.id"
            :live-id="liveSessionId"
            :stats="stats"
            @select="selectSession"
            @refresh="reload"
          />
          <main>
            <div v-if="loading || store.loading" class="empty">正在读取场次…</div>
            <div v-else-if="error || (!active && store.summaryError)" class="empty">
              未能加载该场次
              <button class="more" @click="retry">重新加载</button>
              <button v-if="latest" class="more" @click="selectSession(latest.id)">查看最新一场</button>
            </div>
            <SessionView
              v-else-if="active"
              :key="vup.uid + '-' + active.id"
              :vup="vup"
              :session="active"
              v-model:full="full"
              :duration="getSessionDurationMs(active, active.id === liveSessionId)"
              @stats="tools?.openStats()"
              @revenue="tools?.openRevenue()"
              @timeline="tools?.openTimeline()"
            />
            <div v-else class="empty">暂无直播记录</div>
          </main>
        </div>
        <div v-else class="empty">这位主播暂未开启弹幕录制，可前往直播间或 B 站主页。</div>
      </template>
      <div v-else-if="store.vupLoading" class="empty">正在加载主播…</div>
      <div v-else class="empty">
        暂时没有可展示的主播 <button class="more" @click="retryArtists">重新加载</button>
      </div>
      <footer>
        <span>VUP 弹幕站</span>
        <div class="footer-links">
          <router-link to="/recommend">当季推荐 ✦</router-link>
          <router-link to="/vup-list">全部主播 ↗</router-link>
        </div>
      </footer>
    </div>
  </div>
</template>
<script setup lang="ts">
import { computed, onUnmounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import Header from '../components/Header.vue'
import SiteLogo from '../components/SiteLogo.vue'
import Sidebar from '../components/Sidebar.vue'
import VupHero from '../components/home/VupHero.vue'
import ArtistSwitcher from '../components/encore/ArtistSwitcher.vue'
import SessionView from '../components/encore/SessionView.vue'
import { useDanmakuStore } from '../stores/danmakuStore'
import { useStageTheme } from '../composables/useStageTheme'
import { useVupSessions, getSessionDurationMs } from '../composables/useVupSessions'
import '../components/encore/encore.css'

const route = useRoute(),
  router = useRouter(),
  store = useDanmakuStore()
const vup = computed(() => store.currentVup)
const { light, layout, sign, style, dark } = useStageTheme(vup)
const { sessions, latest, liveSessionId, loading, error, stats, reload } = useVupSessions(vup)
const active = computed(() => store.currentSession)
const scroll = ref<HTMLElement>()
const tools = ref<InstanceType<typeof Header>>()
const condensed = ref(false)
const full = ref(false)
const onScroll = () => {
  condensed.value = (scroll.value?.scrollTop || 0) > 175
}

function switchArtist(uid: string) {
  if (uid !== vup.value?.uid) router.push({ name: 'streamer-danmaku', params: { uid } })
}
function selectSession(id: number) {
  router.push({ name: 'streamer-danmaku', params: { uid: vup.value?.uid }, query: { session: String(id) } })
}
const retryArtists = () => store.loadVups(undefined, true).catch(() => {})
const requested = computed(() => {
  const value = Number(route.query.session)
  return Number.isSafeInteger(value) && value > 0 ? value : undefined
})
function selectFromRoute() {
  const artist = vup.value
  if (!artist || !artist.hasMonitor || loading.value || error.value) {
    store.clearSession()
    return
  }
  const id = requested.value
  const selected = id ? (sessions.value.find((s) => s.id === id) ?? id) : latest.value
  if (selected && typeof selected !== 'number' && store.currentSession?.id === selected.id && !store.summaryError)
    return
  if (selected) store.loadSession(selected, artist.uid)
  else store.clearSession()
}
function retry() {
  if (error.value) reload()
  else selectFromRoute()
}
watch([sessions, loading, requested, () => vup.value?.uid], selectFromRoute, { immediate: true })
watch(
  () => vup.value?.uid,
  () => {
    full.value = false
    scroll.value?.scrollTo(0, 0)
  },
)
watch(
  () => route.name,
  (name) => {
    if (name === 'streamer-songs') full.value = false
  },
)
onUnmounted(() => store.clearSession())
</script>
