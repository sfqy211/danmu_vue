import { defineStore } from 'pinia';
import { ref, computed, shallowRef, watch } from 'vue';
import { getSessionSummary, getVups, type Danmaku, type SessionInfo, type VupInfo } from '../api/danmaku';

export const useDanmakuStore = defineStore('danmaku', () => {
  const SELECTED_VUP_STORAGE_KEY = 'selectedStreamerUid';
  const VUPS_SWR_STORAGE_KEY = 'encore_vups_swr_v1';
  const VUPS_SWR_TTL_MS = 10 * 60 * 1000;
  const SUMMARY_CACHE_LIMIT = 20;
  let vupLoadPromise: Promise<VupInfo[]> | null = null;
  const summaryCache = new Map<number, any>();

  const readCachedVups = (): VupInfo[] | null => {
    try {
      const raw = localStorage.getItem(VUPS_SWR_STORAGE_KEY);
      if (!raw) return null;
      const parsed = JSON.parse(raw) as { at?: number; list?: VupInfo[] };
      if (!parsed || !Array.isArray(parsed.list) || parsed.list.length === 0) return null;
      if (typeof parsed.at !== 'number' || Date.now() - parsed.at > VUPS_SWR_TTL_MS) return null;
      return parsed.list;
    } catch {
      return null;
    }
  };

  const writeCachedVups = (list: VupInfo[]) => {
    try {
      localStorage.setItem(VUPS_SWR_STORAGE_KEY, JSON.stringify({ at: Date.now(), list }));
    } catch {
      // 忽略隐私模式或配额受限
    }
  };

  const getCachedSummary = (sessionId: number) => {
    const hit = summaryCache.get(sessionId);
    if (!hit) return undefined;
    summaryCache.delete(sessionId);
    summaryCache.set(sessionId, hit);
    return hit;
  };

  const setCachedSummary = (sessionId: number, data: any) => {
    summaryCache.delete(sessionId);
    summaryCache.set(sessionId, data);
    while (summaryCache.size > SUMMARY_CACHE_LIMIT) {
      const oldest = summaryCache.keys().next().value;
      if (oldest === undefined) break;
      summaryCache.delete(oldest);
    }
  };

  // State
  const vups = ref<VupInfo[]>([]);
  const currentVupUid = ref('');
  const vupLoading = ref(false);
  const currentSession = ref<SessionInfo | null>(null);
  const sessionSummary = ref<any>(null);
  // Use shallowRef to avoid Vue deep reactivity proxy overhead on large arrays.
  // Items are never mutated in-place — the entire array is always replaced,
  // so deep reactivity provides zero benefit but costs ~5-10x memory per item.
  const danmakuList = shallowRef<Danmaku[]>([]);
  const loading = ref(false);
  const summaryError = ref(false);
  let selection = 0;
  const zoomLevel = ref(110);
  const timeDisplayMode = ref<'relative' | 'absolute' | 'hidden'>(
    'relative'
  );

  // Display toggles (persisted to localStorage)
  const DISPLAY_STORAGE_KEY = 'danmu_display';
  const loadDisplaySettings = () => {
    try {
      const saved = JSON.parse(localStorage.getItem(DISPLAY_STORAGE_KEY) || '{}');
      return { showAvatar: saved.showAvatar ?? true, showWealthLevel: saved.showWealthLevel ?? true, showFanMedal: saved.showFanMedal ?? true, showEmoticon: saved.showEmoticon ?? true };
    } catch { return { showAvatar: true, showWealthLevel: true, showFanMedal: true, showEmoticon: true }; }
  };
  const saved = loadDisplaySettings();
  const showAvatar = ref(saved.showAvatar);
  const showWealthLevel = ref(saved.showWealthLevel);
  const showFanMedal = ref(saved.showFanMedal);
  const showEmoticon = ref(saved.showEmoticon);

  watch([showAvatar, showWealthLevel, showFanMedal, showEmoticon], () => {
    localStorage.setItem(DISPLAY_STORAGE_KEY, JSON.stringify({
      showAvatar: showAvatar.value,
      showWealthLevel: showWealthLevel.value,
      showFanMedal: showFanMedal.value,
      showEmoticon: showEmoticon.value,
    }));
  });

  // Hidden users (block list): uid -> displayName
  const hiddenUsers = ref(new Map<string, string>());

  const toggleHideUser = (uid: string, displayName: string) => {
    if (!uid) return;
    if (hiddenUsers.value.has(uid)) {
      hiddenUsers.value.delete(uid);
    } else {
      hiddenUsers.value.set(uid, displayName);
    }
  };

  // Getters
  const currentVup = computed<VupInfo | null>(() => {
    if (currentVupUid.value) {
      const matched = vups.value.find(vup => vup.uid === currentVupUid.value);
      if (matched) {
        return matched;
      }
    }

    return vups.value[0] ?? null;
  });

  const getSavedVupUid = () => {
    const savedUid = localStorage.getItem(SELECTED_VUP_STORAGE_KEY);
    return savedUid ? savedUid.trim() : '';
  };

  const persistCurrentVup = (uid: string) => {
    currentVupUid.value = uid;
    localStorage.setItem(SELECTED_VUP_STORAGE_KEY, uid);
  };

  const syncCurrentVup = (preferredUid?: string) => {
    const resolvedPreferredUid = preferredUid?.trim();
    const currentUid = currentVupUid.value.trim();
    const savedUid = getSavedVupUid();
    const candidates = [resolvedPreferredUid, currentUid, savedUid].filter(Boolean) as string[];

    for (const candidate of candidates) {
      if (vups.value.some(vup => vup.uid === candidate)) {
        persistCurrentVup(candidate);
        return;
      }
    }

    const firstUid = vups.value[0]?.uid;
    if (firstUid) {
      persistCurrentVup(firstUid);
    } else {
      currentVupUid.value = '';
      localStorage.removeItem(SELECTED_VUP_STORAGE_KEY);
    }
  };

  const getVupByUid = (uid?: string | null) => {
    if (!uid) return undefined;
    return vups.value.find(vup => vup.uid === uid);
  };

  // Actions
  const loadVupsAction = async (preferredUid?: string, force: boolean = false) => {
    if (vupLoadPromise && !force) {
      await vupLoadPromise;
      syncCurrentVup(preferredUid);
      return vups.value;
    }

    // SWR：二次进入先同步恢复最近缓存的主播列表打破请求瀑布流，再后台静默拉取最新状态
    let hydratedFromCache = false;
    if (!force && vups.value.length === 0) {
      const cached = readCachedVups();
      if (cached) {
        vups.value = cached;
        syncCurrentVup(preferredUid);
        hydratedFromCache = true;
      }
    }

    if (!hydratedFromCache) {
      vupLoading.value = true;
    }

    vupLoadPromise = getVups()
      .then(list => {
        vups.value = list;
        writeCachedVups(list);
        syncCurrentVup(preferredUid);
        return list;
      })
      .catch(err => {
        if (hydratedFromCache) {
          return vups.value;
        }
        throw err;
      })
      .finally(() => {
        vupLoading.value = false;
        vupLoadPromise = null;
      });

    if (hydratedFromCache) {
      return vups.value;
    }

    return await vupLoadPromise;
  };

  const setCurrentVup = (uid: string) => {
    if (vups.value.some(vup => vup.uid === uid)) {
      persistCurrentVup(uid);
    }
  };

  const initVupSelection = async (preferredUid?: string) => {
    if (vups.value.length === 0) {
      await loadVupsAction(preferredUid);
      return;
    }

    syncCurrentVup(preferredUid);
  };

  const setZoomLevel = (val: number) => {
    zoomLevel.value = val;
  };
  const clearSession = () => {
    selection++;
    currentSession.value = null;
    sessionSummary.value = null;
    danmakuList.value = [];
    loading.value = false;
    summaryError.value = false;
  };

  // 场次切换时立即撤下旧数据，迟到的摘要不能覆盖新场次。
  const loadSession = async (session: SessionInfo | number, uid: string) => {
    clearSession();
    const request = selection;
    const sessionId = typeof session === 'number' ? session : session.id;
    const isEndedKnown = typeof session !== 'number' && Boolean(session.end_time && session.end_time > session.start_time);

    if (typeof session !== 'number') {
      currentSession.value = session;
      if (isEndedKnown) {
        const cached = getCachedSummary(sessionId);
        if (cached) {
          sessionSummary.value = cached;
          return;
        }
      }
    }

    loading.value = true;
    try {
      const response = await getSessionSummary(sessionId);
      if (request !== selection) return;
      if (typeof session === 'number') {
        if (response.uid ? response.uid !== uid : String(response.room_id) !== currentVup.value?.roomId) {
          summaryError.value = true;
          return;
        }
        currentSession.value = response;
      }
      const parsed = { ...response, ...response.summary };
      if (response.gift_summary_json) {
        try {
          parsed.giftSummary = JSON.parse(response.gift_summary_json);
        } catch (error) {
          console.warn('营收摘要解析失败', error);
        }
      }
      sessionSummary.value = parsed;
      // 仅对已结束的历史场次做内存 LRU 缓存，避免缓存正在录制中的变动摘要
      const ended = Boolean(response.end_time && response.end_time > response.start_time);
      if (ended) {
        setCachedSummary(sessionId, parsed);
      }
    } catch {
      if (request === selection) summaryError.value = true;
    } finally {
      if (request === selection) loading.value = false;
    }
  };

  return {
    currentSession, sessionSummary, danmakuList, loading, summaryError,
    zoomLevel, timeDisplayMode, showAvatar, showWealthLevel, showFanMedal, showEmoticon,
    hiddenUsers, toggleHideUser,
    vups, vupLoading, currentVupUid, currentVup, getVupByUid,
    loadVups: loadVupsAction, setCurrentVup, initVupSelection,
    setZoomLevel, loadSession, clearSession,
  };
});
