<template>
  <div class="line-item" :class="{ paid: kind !== 'comment', 'no-time': store.timeDisplayMode === 'hidden' }">
    <time v-if="store.timeDisplayMode !== 'hidden'" :title="time(item.timestamp)">{{
      store.timeDisplayMode === 'absolute' ? time(item.timestamp) : item.timeStr
    }}</time>
    <button
      class="user"
      :title="item.user + ' · ' + item.uid + ' · 查看本场发言'"
      @click="emit('filter', item.user, item.uid)"
    >
      <img
        v-if="store.showAvatar && avatar && !failed"
        class="face"
        loading="lazy"
        :src="avatar"
        alt=""
        referrerpolicy="no-referrer"
        @error="failed = true"
      />
      <i v-else-if="store.showAvatar">{{ item.user.charAt(0) }}</i>
      <span class="sender">{{ item.user || '匿名' }}</span>
    </button>
    <div class="body-text">
      <img
        v-if="store.showWealthLevel && getWealthLevelUrl(item.wealthLevel)"
        class="badge-icon"
        :src="getWealthLevelUrl(item.wealthLevel)"
        :alt="'财' + item.wealthLevel"
      />
      <FansMedal v-if="store.showFanMedal" :item="item" />
      <img
        v-if="getGuardIconUrl(item.guardLevel)"
        class="badge-icon"
        :src="getGuardIconUrl(item.guardLevel)"
        :alt="guard"
      />
      <em v-if="kind === 'super_chat'" class="sc" :style="{ backgroundColor: scColor }">SC ¥{{ item.price }}</em>
      <em v-else-if="kind === 'guard'">{{ guard || '上舰' }} {{ item.price ? '¥' + item.price : '' }}</em>
      <em v-else-if="kind !== 'comment'">{{ item.name || '礼物' }} × {{ item.count || 1 }} {{ price }}</em>
      <span
        v-if="store.showEmoticon && item.emots"
        v-html="renderTextWithEmoticons(item.content, item.emots)"
      ></span>
      <template v-else>{{ item.content }}</template>
      <small v-if="item.contentJpn && item.contentJpn !== item.content" class="translation">{{
        item.contentJpn
      }}</small>
    </div>
    <div class="actions">
      <button v-if="searching" @click="emit('context', item)">上下文</button>
      <el-dropdown v-if="item.uid" trigger="click" @command="action">
        <button class="user-more" :aria-label="item.user + ' 的更多操作'">•••</button>
        <template #dropdown
          ><el-dropdown-menu>
            <el-dropdown-item command="hide">不看此用户弹幕</el-dropdown-item>
            <el-dropdown-item command="profile">B 站个人主页</el-dropdown-item>
            <el-dropdown-item command="laplace">查成分 (Laplace)</el-dropdown-item>
          </el-dropdown-menu></template
        >
      </el-dropdown>
    </div>
  </div>
</template>
<script setup lang="ts">
import { computed, ref } from 'vue'
import type { Danmaku } from '../../api/danmaku'
import { getWealthLevelUrl } from '../../constants/wealthLevel'
import { getGuardIconUrl } from '../../constants/guardIcon'
import { useDanmakuStore } from '../../stores/danmakuStore'
import { renderTextWithEmoticons } from '../../utils/emoticon'
import FansMedal from '../FansMedal.vue'
import { time } from './format'
const props = defineProps<{ item: Danmaku; searching: boolean }>()
const emit = defineEmits<{ filter: [name: string, uid: string]; context: [item: Danmaku] }>()
const store = useDanmakuStore()
const failed = ref(false)
const kind = computed(() => props.item.type || (props.item.isSC ? 'super_chat' : 'comment'))
const guard = computed(() => ['', '总督', '提督', '舰长'][props.item.guardLevel || 0])
const avatar = computed(() => props.item.face?.replace(/^(?:http:)?\/\//, 'https://'))
const price = computed(() => {
  const d = props.item
  const total = (d.price || 0) * (d.isPriceTotal ? 1 : d.count || 1)
  return total ? '¥' + Number(total.toFixed(2)) : ''
})
const scColor = computed(() => {
  const index = [50, 100, 500, 1000, 2000].filter((t) => (props.item.price || 0) >= t).length
  return ['#2a60b2', '#287493', '#967100', '#bd5800', '#ce363d', '#ab1a32'][index]
})
function action(command: string) {
  const { uid, user } = props.item
  if (command === 'hide') store.toggleHideUser(uid, user)
  else
    window.open(
      (command === 'profile' ? 'https://space.bilibili.com/' : 'https://laplace.live/user/') +
        encodeURIComponent(uid),
      '_blank',
      'noopener,noreferrer',
    )
}
</script>
