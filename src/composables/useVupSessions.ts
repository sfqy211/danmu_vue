import { computed, ref, watch, type Ref } from 'vue';
import { getSessions, type SessionInfo, type VupInfo } from '../api/danmaku';

export interface VupSessionStats {
  count30d: number;
  hours30d: number;
  avgDurationMs: number;
  weekly: number[];
  weeklyLabels: string[];
}

const CACHE_TTL_MS = 60_000;
const SWR_STORAGE_KEY = 'encore_sessions_swr_v1';
const SWR_TTL_MS = 30 * 60 * 1000;
const SWR_MAX_ROOMS = 12;
const DAYS_30_MS = 30 * 24 * 60 * 60 * 1000;
const MAX_OPEN_SESSION_MS = 72 * 60 * 60 * 1000;

interface CacheEntry {
  at: number;
  data: SessionInfo[];
}

const sessionsCache = new Map<string, CacheEntry>();
const inFlightSessions = new Map<string, Promise<SessionInfo[]>>();

function readSwrSessions(roomId: string): SessionInfo[] | null {
  try {
    const raw = localStorage.getItem(SWR_STORAGE_KEY);
    if (!raw) return null;
    const map = JSON.parse(raw) as Record<string, CacheEntry>;
    const entry = map[roomId];
    if (!entry || !Array.isArray(entry.data) || Date.now() - entry.at > SWR_TTL_MS) return null;
    return entry.data;
  } catch {
    return null;
  }
}

function writeSwrSessions(roomId: string, data: SessionInfo[]) {
  try {
    const raw = localStorage.getItem(SWR_STORAGE_KEY);
    const map: Record<string, CacheEntry> = raw ? JSON.parse(raw) : {};
    delete map[roomId];
    map[roomId] = { at: Date.now(), data };
    const keys = Object.keys(map);
    while (keys.length > SWR_MAX_ROOMS) {
      const oldest = keys.shift();
      if (oldest) delete map[oldest];
    }
    localStorage.setItem(SWR_STORAGE_KEY, JSON.stringify(map));
  } catch {
    // 忽略配额或隐私模式异常
  }
}

function fetchRoomSessionsShared(roomId: string): Promise<SessionInfo[]> {
  const existing = inFlightSessions.get(roomId);
  if (existing) return existing;
  const req = getSessions({ roomId })
    .then(list => {
      const sorted = [...list].sort((a, b) => (b.start_time || 0) - (a.start_time || 0));
      sessionsCache.set(roomId, { at: Date.now(), data: sorted });
      writeSwrSessions(roomId, sorted);
      return sorted;
    })
    .finally(() => {
      inFlightSessions.delete(roomId);
    });
  inFlightSessions.set(roomId, req);
  return req;
}

/** 鼠标悬停或聚焦主播入口时提前预取该主播场次索引。 */
export function prefetchVupSessions(vup: VupInfo | null | undefined) {
  if (!vup || !vup.hasMonitor || !vup.roomId) return;
  const cached = sessionsCache.get(vup.roomId);
  if (cached && Date.now() - cached.at < CACHE_TTL_MS) return;
  void fetchRoomSessionsShared(vup.roomId).catch(() => {});
}

const hasValidEnd = (session: SessionInfo): boolean =>
  Boolean(session.end_time && session.end_time > session.start_time);

/**
 * 判定某场是否为"正在直播"的场次。
 * 仅依赖 end_time 缺失并不可靠（录制异常中断时也可能缺失），
 * 因此必须由调用方结合主播实时 isLiving 状态给出 liveSessionId。
 */
export const isSessionLive = (session: SessionInfo, liveSessionId?: number | null): boolean => {
  return liveSessionId != null && session.id === liveSessionId && !hasValidEnd(session);
};

/**
 * 场次时长。已结束场次按 end - start；
 * 未结束场次只有在确认为直播中时才按当前时间计算，否则视为时长未知（返回 0）。
 */
export const getSessionDurationMs = (session: SessionInfo, isLive = false): number => {
  if (!session.start_time || session.start_time <= 0) return 0;
  if (hasValidEnd(session)) {
    return session.end_time! - session.start_time;
  }
  if (!isLive) return 0;
  const elapsed = Date.now() - session.start_time;
  if (elapsed > 0 && elapsed < MAX_OPEN_SESSION_MS) {
    return elapsed;
  }
  return 0;
};

const getMondayStart = (date: Date): number => {
  const d = new Date(date.getFullYear(), date.getMonth(), date.getDate());
  const day = d.getDay();
  const diffToMonday = day === 0 ? -6 : 1 - day;
  d.setDate(d.getDate() + diffToMonday);
  d.setHours(0, 0, 0, 0);
  return d.getTime();
};

const formatWeekLabel = (ts: number): string => {
  const d = new Date(ts);
  const m = String(d.getMonth() + 1).padStart(2, '0');
  const day = String(d.getDate()).padStart(2, '0');
  return `${m}/${day}`;
};

export function useVupSessions(vup: Ref<VupInfo | null | undefined>) {
  const sessions = ref<SessionInfo[]>([]);
  const loading = ref(false);
  const error = ref<unknown>(null);

  let reqSeq = 0;

  const fetchForVup = async (target: VupInfo | null | undefined, force = false) => {
    const seq = ++reqSeq;
    error.value = null;

    if (!target || !target.hasMonitor || !target.roomId) {
      sessions.value = [];
      loading.value = false;
      return;
    }

    const roomId = target.roomId;
    if (!force) {
      const cached = sessionsCache.get(roomId);
      if (cached && Date.now() - cached.at < CACHE_TTL_MS) {
        sessions.value = cached.data;
        loading.value = false;
        return;
      }

      // SWR：先同步呈现最近持久化的场次索引以并发触发弹幕与摘要加载，后台静默更新
      const swr = readSwrSessions(roomId);
      if (swr && swr.length > 0) {
        sessions.value = swr;
        loading.value = false;
        void fetchRoomSessionsShared(roomId)
          .then(fresh => {
            if (seq === reqSeq) sessions.value = fresh;
          })
          .catch(() => {});
        return;
      }
    }

    loading.value = true;
    sessions.value = [];
    try {
      // 仅索引元数据，保留旧场次深链与按日期检索。
      const sorted = await fetchRoomSessionsShared(roomId);
      if (seq === reqSeq) {
        sessions.value = sorted;
      }
    } catch (e) {
      if (seq === reqSeq) {
        error.value = e;
        sessions.value = [];
      }
    } finally {
      if (seq === reqSeq) {
        loading.value = false;
      }
    }
  };

  watch(
    () => [vup.value?.uid, vup.value?.roomId, vup.value?.hasMonitor] as const,
    () => {
      fetchForVup(vup.value);
    },
    { immediate: true }
  );

  const recent = computed(() => sessions.value.slice(0, 8));
  const latest = computed<SessionInfo | null>(() => sessions.value[0] ?? null);

  // 只有主播当前确实在播、且最新一场尚未结束时，才把最新一场视为直播中
  const liveSessionId = computed<number | null>(() => {
    const head = latest.value;
    if (!vup.value?.isLiving || !head || hasValidEnd(head)) return null;
    return head.id;
  });

  const stats = computed<VupSessionStats>(() => {
    const now = Date.now();
    const cutoff30d = now - DAYS_30_MS;
    const list30d = sessions.value.filter(s => (s.start_time || 0) >= cutoff30d);

    let totalDurationMs = 0;
    let durationCount = 0;
    for (const s of list30d) {
      const dur = getSessionDurationMs(s, s.id === liveSessionId.value);
      if (dur > 0) {
        totalDurationMs += dur;
        durationCount += 1;
      }
    }

    const hours30d = Math.round((totalDurationMs / 3_600_000) * 10) / 10;
    const avgDurationMs = durationCount > 0 ? Math.round(totalDurationMs / durationCount) : 0;

    // 12 weekly buckets aligned to Monday (index 0 = 11 weeks ago, index 11 = current week)
    const weekMs = 7 * 24 * 60 * 60 * 1000;
    const currentWeekStart = getMondayStart(new Date(now));
    const firstWeekStart = currentWeekStart - 11 * weekMs;

    const weekly = new Array<number>(12).fill(0);
    const weeklyLabels = Array.from({ length: 12 }, (_, i) =>
      formatWeekLabel(firstWeekStart + i * weekMs)
    );

    for (const s of sessions.value) {
      if (!s.start_time || s.start_time < firstWeekStart) continue;
      const idx = Math.floor((s.start_time - firstWeekStart) / weekMs);
      if (idx >= 0 && idx < 12) {
        weekly[idx] += 1;
      }
    }

    return {
      count30d: list30d.length,
      hours30d,
      avgDurationMs,
      weekly,
      weeklyLabels
    };
  });

  return {
    sessions,
    reload: () => {
      if (vup.value) sessionsCache.delete(vup.value.roomId);
      return fetchForVup(vup.value, true);
    },
    recent,
    latest,
    liveSessionId,
    loading,
    error,
    stats
  };
}
