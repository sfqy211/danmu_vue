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
const DAYS_30_MS = 30 * 24 * 60 * 60 * 1000;
const MAX_OPEN_SESSION_MS = 72 * 60 * 60 * 1000;

interface CacheEntry {
  at: number;
  data: SessionInfo[];
}

const sessionsCache = new Map<string, CacheEntry>();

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

  const fetchForVup = async (target: VupInfo | null | undefined) => {
    const seq = ++reqSeq;
    error.value = null;

    if (!target || !target.hasMonitor || !target.roomId) {
      sessions.value = [];
      loading.value = false;
      return;
    }

    const roomId = target.roomId;
    const cached = sessionsCache.get(roomId);
    if (cached && Date.now() - cached.at < CACHE_TTL_MS) {
      sessions.value = cached.data;
      loading.value = false;
      return;
    }

    loading.value = true;
    sessions.value = [];
    try {
      // 仅索引元数据，保留旧场次深链与按日期检索。
      const list = await getSessions({ roomId });
      const sorted = [...list].sort((a, b) => (b.start_time || 0) - (a.start_time || 0));
      sessionsCache.set(roomId, { at: Date.now(), data: sorted });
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
      return fetchForVup(vup.value);
    },
    recent,
    latest,
    liveSessionId,
    loading,
    error,
    stats
  };
}
