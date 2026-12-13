<template>
  <section class="songs-panel">
    <div class="sec-head">
      <h3>
        本场点歌 <small v-if="loaded">{{ tracks.length }} 首</small>
      </h3>
      <button class="more" @click="open">点歌历史 ↗</button>
    </div>
    <div v-if="failed" class="notice">点歌记录加载失败 <button class="more" @click="loadTracks">重试</button></div>
    <div v-else-if="!tracks.length" class="notice">{{ loaded ? '本场暂无点歌' : '正在读取点歌…' }}</div>
    <div class="tracks">
      <button
        v-for="(s, i) in tracks.slice(0, 6)"
        :key="s.id"
        class="row"
        @click="locate(s)"
        :title="'查看点歌时刻的弹幕 · ' + time(s.created_at)"
      >
        <span class="num">{{ pad(i + 1) }}</span>
        <span class="piece"
          >{{ s.song_name
          }}<small>{{ [s.singer, s.user_name + ' 点歌'].filter(Boolean).join(' · ') }}</small></span
        >
        <time>{{ clock(s.created_at - session.start_time, true) }} ↗</time>
      </button>
    </div>
    <button v-if="tracks.length > 6" class="more" @click="open">查看全部 {{ tracks.length }} 首 ↗</button>
    <el-dialog
      title="点歌历史"
      width="min(780px, 96vw)"
      :model-value="expanded"
      append-to-body
      destroy-on-close
      @close="close"
    >
      <div class="song-controls">
        <el-radio-group v-model="scope"
          ><el-radio-button value="current">本场</el-radio-button
          ><el-radio-button value="all">全部</el-radio-button></el-radio-group
        >
        <el-input v-model="keyword" placeholder="搜索歌名、歌手、点歌人" clearable @change="search" />
      </div>
      <div v-if="historyError">查询失败 <el-button @click="loadHistory">重试</el-button></div>
      <div v-else class="song-history" v-loading="busy">
        <button v-for="s in records" :key="s.id" @click="locate(s)">
          <span
            ><b>{{ s.song_name }}</b
            >　{{ s.singer }}<br />{{ s.user_name }} 点歌</span
          >
          <span
            >{{ day(s.created_at, true) }} {{ time(s.created_at) }}<br />{{
              s.session_title || session.title
            }}</span
          >
        </button>
        <p v-if="!busy && !records.length">未找到点歌记录</p>
      </div>
      <template #footer>
        <el-pagination
          small
          layout="total, prev, pager, next"
          :pager-count="5"
          :page-size="20"
          :total="total"
          v-model:current-page="page"
        />
      </template>
    </el-dialog>
  </section>
</template>
<script setup lang="ts">
import { computed, ref, watch, onUnmounted, shallowRef } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { getSongRequests, type VupInfo, type SessionInfo, type SongRequest } from '../api/danmaku'
import { day, time, clock, pad } from './encore/format'
const props = defineProps<{ session: SessionInfo; vup: VupInfo }>()
const emit = defineEmits<{ seek: [time: number]; songs: [list: SongRequest[]] }>()
const route = useRoute(),
  router = useRouter()
const tracks = shallowRef<SongRequest[]>([]),
  failed = ref(false),
  loaded = ref(false)
let disposed = false
onUnmounted(() => {
  disposed = true
})
async function loadTracks() {
  failed.value = false
  try {
    const list: SongRequest[] = []
    for (let p = 1; !disposed; p++) {
      const data = await getSongRequests({ id: props.session.id, page: p, pageSize: 200 })
      if (disposed) return
      list.push(...data.list)
      if (list.length >= data.total || !data.list.length) break
    }
    tracks.value = list
    loaded.value = true
    emit('songs', list)
  } catch {
    failed.value = true
  }
}
loadTracks()

const scope = ref('current'),
  page = ref(1),
  keyword = ref(''),
  applied = ref('')
const expanded = computed(() => route.name === 'streamer-songs')
const records = shallowRef<SongRequest[]>([]),
  total = ref(0),
  historyError = ref(false),
  busy = ref(false)
let seq = 0
const target = (name: string) => ({
  name,
  params: { uid: props.vup.uid },
  query: { session: String(props.session.id) },
})
const open = () => router.push(target('streamer-songs'))
const close = () => {
  if (expanded.value) router.replace(target('streamer-danmaku'))
}
function search() {
  page.value = 1
  applied.value = keyword.value.trim()
}
async function loadHistory() {
  if (!expanded.value) return
  const current = ++seq
  busy.value = true
  historyError.value = false
  try {
    const data = await getSongRequests({
      ...(scope.value === 'all' ? { roomId: props.vup.roomId } : { id: props.session.id }),
      page: page.value,
      pageSize: 20,
      search: applied.value,
    })
    if (seq !== current) return
    records.value = data.list
    total.value = data.total
  } catch {
    if (seq === current) historyError.value = true
  } finally {
    if (seq === current) busy.value = false
  }
}
watch(scope, () => {
  page.value = 1
})
watch([scope, page, applied, expanded], loadHistory, { immediate: true })
async function locate(s: SongRequest) {
  if (s.session_id && s.session_id !== props.session.id) {
    await router.replace({
      name: 'streamer-danmaku',
      params: { uid: props.vup.uid },
      query: { session: String(s.session_id), at: String(s.created_at) },
    })
    return
  }
  if (expanded.value) await router.replace(target('streamer-danmaku'))
  emit('seek', s.created_at)
}
</script>
<style scoped>
.song-controls {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 12px;
  margin-bottom: 12px;
}
.song-controls .el-input {
  flex: 1 1 200px;
}
.song-history {
  max-height: 55vh;
  overflow: auto;
  min-height: 90px;
}
.song-history button {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  background: none;
  color: inherit;
  font: inherit;
  text-align: left;
  width: 100%;
  border: 0;
  border-bottom: 1px solid var(--border);
  padding: 12px 0;
  cursor: pointer;
  overflow-wrap: anywhere;
}
.song-history button:hover {
  color: var(--el-color-primary);
}
.song-history button span:last-child {
  text-align: right;
  font-size: 12px;
}
</style>
