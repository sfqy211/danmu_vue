import { ref, watch, type Ref } from 'vue';
import { getSessionSummary } from '../api/danmaku';

export interface SessionSummaryBrief {
  totalCount: number | null;
  totalPrice: number | null;
}

const CACHE_TTL_MS = 120_000;

interface CacheEntry {
  at: number;
  data: SessionSummaryBrief;
}

const summaryCache = new Map<number, CacheEntry>();

const toFiniteNumber = (val: unknown): number | null => {
  if (typeof val === 'number' && Number.isFinite(val)) return val;
  if (typeof val === 'string' && val.trim() !== '') {
    const n = Number(val);
    if (Number.isFinite(n)) return n;
  }
  return null;
};

export function useSessionSummary(sessionId: Ref<number | null | undefined>) {
  const summary = ref<SessionSummaryBrief | null>(null);
  const loading = ref(false);

  let reqSeq = 0;

  const fetchSummary = async (id: number | null | undefined) => {
    const seq = ++reqSeq;
    if (!id || id <= 0) {
      summary.value = null;
      loading.value = false;
      return;
    }

    const cached = summaryCache.get(id);
    if (cached && Date.now() - cached.at < CACHE_TTL_MS) {
      summary.value = cached.data;
      loading.value = false;
      return;
    }

    loading.value = true;
    try {
      const res = await getSessionSummary(id);
      const rawTotalCount = res.summary?.totalCount ?? res.summary?.TotalCount;
      const totalCount = toFiniteNumber(rawTotalCount);

      let totalPrice: number | null = null;
      if (res.gift_summary_json) {
        try {
          const parsedGift = JSON.parse(res.gift_summary_json);
          totalPrice = toFiniteNumber(parsedGift?.totalPrice ?? parsedGift?.TotalPrice);
        } catch {
          totalPrice = null;
        }
      } else {
        const gs = (res as any).giftSummary;
        if (gs) {
          totalPrice = toFiniteNumber(gs.totalPrice ?? gs.TotalPrice);
        }
      }

      const brief: SessionSummaryBrief = { totalCount, totalPrice };
      summaryCache.set(id, { at: Date.now(), data: brief });
      if (seq === reqSeq) {
        summary.value = brief;
      }
    } catch {
      // Silently hide stats on failure per design spec
      if (seq === reqSeq) {
        summary.value = null;
      }
    } finally {
      if (seq === reqSeq) {
        loading.value = false;
      }
    }
  };

  watch(
    sessionId,
    (id) => {
      fetchSummary(id);
    },
    { immediate: true }
  );

  return {
    summary,
    loading
  };
}
