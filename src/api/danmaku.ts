import axios from 'axios';
import {
  buildAvatarUrl,
  buildCoverUrl,
  buildHomepageUrl,
  buildLivestreamUrl
} from '../constants/vups';

const normalizeApiBase = (baseUrl: string) => {
  const trimmed = baseUrl.replace(/\/+$/, '');
  if (trimmed.endsWith('/api')) {
    return trimmed;
  }
  return `${trimmed}/api`;
};

export const api = axios.create({
  baseURL: import.meta.env.VITE_API_BASE_URL
    ? normalizeApiBase(import.meta.env.VITE_API_BASE_URL)
    : '/api'
});

const resolveAdminApiBase = () => {
  const envBase = import.meta.env.VITE_ADMIN_API_BASE_URL;
  if (envBase) {
    try {
      if (typeof window !== 'undefined') {
        const resolved = new URL(envBase, window.location.origin);
        return normalizeApiBase(resolved.toString());
      }
    } catch {
      // ignore and fall back
    }

    return normalizeApiBase(envBase);
  }

  // Fallback to relative path for all cases, which is safest for reverse proxies
  return '/api';
};

export const adminApi = axios.create({
  baseURL: resolveAdminApiBase()
});

const toNumber = (value: unknown) => {
  if (typeof value === 'number' && Number.isFinite(value)) return value;
  if (typeof value === 'string' && value.trim() !== '' && Number.isFinite(Number(value))) return Number(value);
  return undefined;
};

const normalizeSession = (session: any): SessionInfo => {
  const roomId = toNumber(session.room_id ?? session.roomId ?? session.RoomId);
  const rawStartTime = toNumber(session.start_time ?? session.startTime ?? session.StartTime);
  const rawEndTime = toNumber(session.end_time ?? session.endTime ?? session.EndTime);
  const startTime = rawStartTime && rawStartTime < 1_000_000_000_000 ? rawStartTime * 1000 : rawStartTime;
  const endTime = rawEndTime && rawEndTime < 1_000_000_000_000 ? rawEndTime * 1000 : rawEndTime;
  return {
    id: toNumber(session.id ?? session.Id) ?? 0,
    uid: (session.uid ?? session.Uid ?? '').toString(),
    room_id: roomId ?? 0,
    start_time: startTime ?? 0,
    end_time: endTime,
    title: session.title ?? session.Title,
    user_name: session.user_name ?? session.userName ?? session.UserName ?? ''
  };
};

const normalizeStreamer = (streamer: any): StreamerInfo => {
  return {
    user_name: streamer.user_name ?? streamer.userName ?? streamer.UserName ?? '',
    uid: streamer.uid ?? streamer.Uid ?? '',
    room_id: streamer.room_id ?? streamer.roomId ?? streamer.RoomId
  };
};

const normalizeSongRequest = (request: any): SongRequest => {
  return {
    id: toNumber(request.id ?? request.Id) ?? 0,
    user_name: request.user_name ?? request.userName ?? request.UserName ?? '',
    uid: request.uid ?? request.Uid ?? '',
    song_name: request.song_name ?? request.songName ?? request.SongName ?? '',
    singer: request.singer ?? request.Singer ?? '',
    created_at: toNumber(request.created_at ?? request.createdAt ?? request.CreatedAt) ?? 0,
    session_id: toNumber(request.session_id ?? request.sessionId ?? request.SessionId),
    session_title: request.session_title ?? request.sessionTitle ?? request.SessionTitle,
    session_start_time: toNumber(request.session_start_time ?? request.sessionStartTime ?? request.SessionStartTime)
  };
};

export interface FileInfo {
  name: string;
  size: number;
  date: string;
  streamer: string;
}

export interface Danmaku {
  id: string; // 唯一 ID
  rowId?: number;
  type?: string;
  rawCommand?: string;
  user: string;
  uid: string;
  content: string;
  contentJpn?: string;
  name?: string;
  count?: number;
  timestamp: number;
  timeStr: string;
  isSC: boolean;
  price?: number;
  isPriceTotal?: boolean;
  guardLevel?: number;
  medalLevel?: number;
  medalName?: string;
  medalAnchor?: string;
  medalRoomId?: number;
  medalGuardLevel?: number;
  medalIsLight?: boolean;
  medalAnchorUid?: number;
  ulLevel?: number;
  wealthLevel?: number;
  coinType?: string;
  duration?: number;
  face?: string;
  emots?: Record<string, EmoticonInfo>;
  dmType?: number;
}

export interface EmoticonInfo {
  url?: string;
  emoticonId?: number;
  emoticonUnique?: string;
  height?: number;
  width?: number;
}

export interface SessionInfo {
  id: number;
  uid?: string;
  room_id: number;
  start_time: number;
  end_time?: number;
  title?: string;
  user_name: string;
}

export const getFiles = async () => {
  const res = await api.get<FileInfo[]>('/files');
  return res.data;
};

export interface StreamerInfo {
  user_name: string;
  uid?: string;
  room_id?: string;
}

export interface VupThemeConfig {
  mode?: 'dark' | 'light';
  layout?: 'left' | 'right';
  sign?: string;
  primaryColor?: string;
  secondaryColor?: string;
  bgColor?: string;
  heroImageUrl?: string;
}

export const parseThemeConfig = (raw: unknown): VupThemeConfig | undefined => {
  if (!raw) return undefined;
  let obj: any = raw;
  if (typeof raw === 'string') {
    const trimmed = raw.trim();
    if (!trimmed) return undefined;
    try {
      obj = JSON.parse(trimmed);
    } catch {
      return undefined;
    }
  }
  if (!obj || typeof obj !== 'object' || Array.isArray(obj)) return undefined;

  const cleanStr = (v: unknown) => (typeof v === 'string' ? v.trim() : '');
  const cleanHex = (v: unknown) => {
    const s = cleanStr(v);
    return /^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6})$/.test(s) ? s : '';
  };
  const mode = obj.mode === 'light' || obj.mode === 'dark' ? obj.mode : undefined;
  const layout = obj.layout === 'left' || obj.layout === 'right' ? obj.layout : undefined;
  const sign = cleanStr(obj.sign) || undefined;
  const primaryColor = cleanHex(obj.primaryColor) || undefined;
  const secondaryColor = cleanHex(obj.secondaryColor) || undefined;
  const bgColor = cleanHex(obj.bgColor) || undefined;
  const rawHero = cleanStr(obj.heroImageUrl);
  const cleanedHero = /^https?:\/\/[^/]*hdslb\.com\//i.test(rawHero)
    ? rawHero.replace(/@[^/?#]+(?=[?#]|$)/, '')
    : rawHero;
  const heroImageUrl = /^(https?:\/\/|\/)/i.test(cleanedHero) ? cleanedHero : undefined;

  if (!mode && !layout && !sign && !primaryColor && !secondaryColor && !bgColor && !heroImageUrl) {
    return undefined;
  }
  return { mode, layout, sign, primaryColor, secondaryColor, bgColor, heroImageUrl };
};

export type RecommendTier = 'SSR' | 'SR' | 'R';

export interface RecommendDimension {
  label: string;
  value: number;
}

export interface VupRecommendConfig {
  tier?: RecommendTier;
  dimensions: RecommendDimension[];
  description?: string;
}

export const DEFAULT_RECOMMEND_DIMENSION_LABELS: readonly string[] = [
  '歌力',
  '音色',
  '杂谈',
  '唱歌占比',
  '态度',
  '虚拟感'
];

const LEGACY_STAT_KEYS = ['vocals', 'timbre', 'chatting', 'singRatio', 'attitude', 'potential'] as const;

export const createDefaultRecommendDimensions = (): RecommendDimension[] =>
  DEFAULT_RECOMMEND_DIMENSION_LABELS.map((label) => ({ label, value: 0 }));

export const parseRecommendConfig = (raw: unknown): VupRecommendConfig | undefined => {
  if (!raw) return undefined;
  let obj: any = raw;
  if (typeof raw === 'string') {
    const trimmed = raw.trim();
    if (!trimmed) return undefined;
    try {
      obj = JSON.parse(trimmed);
    } catch {
      return undefined;
    }
  }
  if (!obj || typeof obj !== 'object' || Array.isArray(obj)) return undefined;

  const rawTier = typeof obj.tier === 'string' ? obj.tier.trim().toUpperCase() : '';
  const tier: RecommendTier | undefined =
    rawTier === 'SSR' || rawTier === 'SR' || rawTier === 'R' ? rawTier : undefined;

  const clampStat = (v: unknown) => {
    const n = toNumber(v);
    if (n === undefined) return 0;
    return Math.round(Math.min(5, Math.max(0, n)) * 100) / 100;
  };

  let dimensions: RecommendDimension[];
  if (Array.isArray(obj.dimensions) && obj.dimensions.length > 0) {
    dimensions = DEFAULT_RECOMMEND_DIMENSION_LABELS.map((defaultLabel, idx) => {
      const item = obj.dimensions[idx];
      const rawLabel = typeof item?.label === 'string' ? item.label.trim().slice(0, 10) : '';
      return {
        label: rawLabel || defaultLabel,
        value: clampStat(item?.value)
      };
    });
  } else {
    const rawStats = obj.stats && typeof obj.stats === 'object' ? obj.stats : {};
    dimensions = LEGACY_STAT_KEYS.map((key, idx) => ({
      label: DEFAULT_RECOMMEND_DIMENSION_LABELS[idx],
      value: clampStat(key === 'singRatio' ? (rawStats.singRatio ?? rawStats.sing_ratio) : rawStats[key])
    }));
  }

  const hasMeaningfulDim = dimensions.some(
    (d, idx) => d.value > 0 || d.label !== DEFAULT_RECOMMEND_DIMENSION_LABELS[idx]
  );
  const description =
    typeof obj.description === 'string'
      ? obj.description.replace(/\r\n/g, '\n').trim() || undefined
      : undefined;

  if (!tier && !hasMeaningfulDim && !description) {
    return undefined;
  }

  return { tier, dimensions, description };
};

export interface VupInfo {
  id: number;
  uid: string;
  name: string;
  roomId: string;
  autoRecord: number;
  hasMonitor: boolean;
  playlistUrl: string;
  themeConfig?: VupThemeConfig;
  recommendConfig?: VupRecommendConfig;
  followers?: number;
  guardNum?: number;
  videoCount?: number;
  lastLiveTime?: number | null;
  homepageUrl: string;
  livestreamUrl: string;
  imageUrl: string;
  coverUrl: string;
  avatarUrl: string;
  isLiving: boolean;
}

const normalizeVup = (vup: any): VupInfo => {
  const roomIdValue = vup.room_id ?? vup.roomId ?? vup.RoomId;
  const roomId = roomIdValue == null ? '' : String(roomIdValue);
  const uid = (vup.uid ?? vup.Uid ?? '').toString();
  const lastLiveTimeRaw = toNumber(vup.last_live_time ?? vup.lastLiveTime ?? vup.LastLiveTime);
  const autoRecord = toNumber(vup.auto_record ?? vup.autoRecord ?? vup.AutoRecord) ?? 0;
  const hasMonitor = Boolean(vup.hasMonitor ?? vup.HasMonitor ?? autoRecord === 1);
  const playlistUrl = (vup.playlist_url ?? vup.playlistUrl ?? vup.PlaylistUrl ?? '').toString().trim();
  const themeConfig = parseThemeConfig(vup.theme_config ?? vup.themeConfig ?? vup.ThemeConfig);
  const recommendConfig = parseRecommendConfig(vup.recommend_config ?? vup.recommendConfig ?? vup.RecommendConfig);

  return {
    id: toNumber(vup.id ?? vup.Id) ?? 0,
    uid,
    name: (vup.name ?? vup.Name ?? '').toString(),
    roomId,
    autoRecord,
    hasMonitor,
    playlistUrl,
    themeConfig,
    recommendConfig,
    followers: toNumber(vup.followers ?? vup.Followers),
    guardNum: toNumber(vup.guard_num ?? vup.guardNum ?? vup.GuardNum),
    videoCount: toNumber(vup.video_count ?? vup.videoCount ?? vup.VideoCount),
    lastLiveTime: lastLiveTimeRaw && lastLiveTimeRaw > 0 ? lastLiveTimeRaw : null,
    homepageUrl: buildHomepageUrl(uid),
    livestreamUrl: buildLivestreamUrl(roomId),
    imageUrl: buildAvatarUrl(uid, roomId),
    coverUrl: buildCoverUrl(uid, roomId),
    avatarUrl: buildAvatarUrl(uid, roomId),
    isLiving: !!(vup.is_living ?? vup.isLiving ?? vup.IsLiving)
  };
};

export const getStreamers = async () => {
  const res = await api.get<any[]>('/streamers');
  return res.data.map(normalizeStreamer);
};

export const getVups = async (): Promise<VupInfo[]> => {
  const res = await api.get<any[]>('/vups');
  return res.data
    .map(normalizeVup)
    .sort((a, b) => a.name.localeCompare(b.name, 'zh-CN') || a.id - b.id);
};

export const getVup = async (uid: string): Promise<VupInfo> => {
  const res = await api.get<any>(`/vup/${uid}`);
  return normalizeVup(res.data);
};

export const getSessions = async (
  params: { userName?: string; roomId?: string; startTime?: number; endTime?: number }
) => {
  const res = await api.get<any[]>('/sessions', { params });
  return res.data.map(normalizeSession);
};

export const getSessionsTotal = async (
  params: { userName?: string }
) => {
  const res = await api.get<{ total: number }>('/sessions/total', { params });
  return res.data;
};

export interface MessageQuery {
  search?: string;
  author?: string;
  authorUid?: string;
  eventType?: 'comment' | 'super_chat' | 'gift' | 'guard';
  from?: number;
  to?: number;
  at?: number;
  rowId?: number;
  last?: boolean;
  includeTimeline?: boolean;
  excludeAvatar?: boolean;
  excludeWealthLevel?: boolean;
  excludeFanMedal?: boolean;
  excludeEmoticon?: boolean;
}

export const getSessionDanmaku = async (sessionId: number, page = 1, pageSize = 100, options?: MessageQuery, signal?: AbortSignal) => {
  const params = { id: sessionId, page, pageSize, ...options };
  const res = await api.get<any>('/danmaku', { params, signal });

  const formatTime = (seconds: number) => {
    if (!Number.isFinite(seconds)) return '00:00';
    const totalSeconds = Math.max(0, Math.floor(seconds));
    const h = Math.floor(totalSeconds / 3600);
    const m = Math.floor((totalSeconds % 3600) / 60);
    const s = totalSeconds % 60;
    return h > 0 
      ? `${h}:${m.toString().padStart(2, '0')}:${s.toString().padStart(2, '0')}`
      : `${m.toString().padStart(2, '0')}:${s.toString().padStart(2, '0')}`;
  };

  const sourceMessages = Array.isArray(res.data.messages)
    ? res.data.messages
    : Array.isArray(res.data.list)
      ? res.data.list
      : [];

  const danmaku: Danmaku[] = sourceMessages.map((msg: any, index: number) => ({
    // Generate unique ID on frontend: timestamp-uid-page-index
    id: String(msg.rowId ?? msg.row_id ?? msg.RowId ?? `${msg.timestamp}-${msg.uid}-${page}-${index}`),
    rowId: toNumber(msg.rowId ?? msg.row_id ?? msg.RowId),
    type: msg.type ?? msg.Type,
    rawCommand: msg.rawCommand ?? msg.RawCommand,
    user: msg.sender ?? msg.Sender ?? '',
    uid: String(msg.uid ?? msg.Uid ?? ''),
    content: msg.text ?? msg.Text ?? '',
    contentJpn: msg.textJpn ?? msg.text_jpn ?? msg.TextJpn ?? undefined,
    name: msg.name ?? msg.Name,
    count: toNumber(msg.count ?? msg.Count),
    timestamp: toNumber(msg.timestamp ?? msg.Timestamp) ?? 0,
    timeStr: formatTime(toNumber(msg.time ?? msg.Time) ?? 0),
    isSC: msg.isSC ?? msg.IsSC ?? msg.is_sc,
    price: toNumber(msg.price ?? msg.Price),
    isPriceTotal: Boolean(msg.isPriceTotal ?? msg.IsPriceTotal),
    guardLevel: toNumber(msg.guardLevel ?? msg.GuardLevel),
    medalLevel: toNumber(msg.medalLevel ?? msg.MedalLevel),
    medalName: msg.medalName ?? msg.MedalName,
    medalAnchor: msg.medalAnchor ?? msg.MedalAnchor,
    medalRoomId: toNumber(msg.medalRoomId ?? msg.MedalRoomId),
    medalGuardLevel: toNumber(msg.medalGuardLevel ?? msg.MedalGuardLevel),
    medalIsLight: msg.medalIsLight ?? msg.MedalIsLight,
    medalAnchorUid: toNumber(msg.medalAnchorUid ?? msg.MedalAnchorUid),
    ulLevel: toNumber(msg.ulLevel ?? msg.UlLevel),
    wealthLevel: toNumber(msg.wealthLevel ?? msg.WealthLevel),
    coinType: msg.coinType ?? msg.CoinType,
    duration: toNumber(msg.duration ?? msg.Duration),
    face: msg.face ?? msg.Face,
    emots: normalizeEmots(msg.emots ?? msg.Emots),
    dmType: toNumber(msg.dmType ?? msg.DmType)
  }));

  const total = typeof res.data.total === 'number' ? res.data.total : danmaku.length;
  const resolvedPage = typeof res.data.page === 'number' ? res.data.page : page;
  const resolvedPageSize = typeof res.data.pageSize === 'number' ? res.data.pageSize : pageSize;
  const totalPages = typeof res.data.totalPages === 'number'
    ? res.data.totalPages
    : resolvedPageSize > 0
      ? Math.max(1, Math.ceil(total / resolvedPageSize))
      : 1;

  return {
    danmaku,
    seekIndex: toNumber(res.data.seekIndex ?? res.data.seek_index ?? res.data.SeekIndex),
    timeline: (res.data.timeline ?? res.data.Timeline) as [number, number][] | undefined,
    total,
    page: resolvedPage,
    pageSize: resolvedPageSize,
    totalPages
  };
};

export interface SessionSummary extends SessionInfo {
  summary_json: string;
  gift_summary_json?: string;
  summary?: any;
}

const normalizeSummary = (summary: any) => {
  if (!summary || typeof summary !== 'object') return summary;
  const totalCount = summary.totalCount ?? summary.TotalCount;
  const rawUserStats = summary.userStats ?? summary.UserStats;
  const timeline = summary.timeline ?? summary.Timeline;
  const topKeywords = summary.topKeywords ?? summary.TopKeywords;
  const userStats = rawUserStats
    ? Object.entries(rawUserStats).reduce<Record<string, any>>((acc, [name, stats]) => {
        const data = stats as any;
        acc[name] = {
          count: data.count ?? data.Count ?? 0,
          scCount: data.scCount ?? data.ScCount ?? 0,
          uid: data.uid ?? data.Uid ?? ''
        };
        return acc;
      }, {})
    : undefined;
  return {
    ...summary,
    ...(totalCount !== undefined ? { totalCount } : {}),
    ...(userStats ? { userStats } : {}),
    ...(timeline ? { timeline } : {}),
    ...(topKeywords ? { topKeywords } : {})
  };
};

export const getSessionSummary = async (sessionId: number): Promise<SessionSummary> => {
  const res = await api.get<any>(`/summary`, { params: { id: sessionId } });
  const summaryJson = res.data.summary_json ?? res.data.summaryJson ?? res.data.SummaryJson ?? '';
  const giftSummaryJson = res.data.gift_summary_json ?? res.data.giftSummaryJson ?? res.data.GiftSummaryJson ?? '';
  const result: SessionSummary = {
    ...res.data,
    ...normalizeSession(res.data),
    summary_json: summaryJson,
    gift_summary_json: giftSummaryJson
  };
  
  if (summaryJson) {
    try {
      result.summary = normalizeSummary(JSON.parse(summaryJson));
    } catch (e) {
      console.error('Failed to parse summary_json:', e);
    }
  }
  return result;
};



export interface SongRequest {
  id: number;
  session_id?: number;
  user_name: string;
  uid: string;
  song_name: string;
  singer: string;
  created_at: number;
  session_title?: string;
  session_start_time?: number;
}

export interface SongRequestsResponse {
  list: SongRequest[];
  total: number;
  page: number;
  pageSize: number;
}

export const getSongRequests = async (params: { id?: number; roomId?: string; page?: number; pageSize?: number; search?: string }): Promise<SongRequestsResponse> => {
  const res = await api.get<SongRequestsResponse | SongRequest[]>('/song-requests', { params });
  
  // 兼容处理：如果后端返回的是数组（旧接口），则手动封装为分页结构
  if (Array.isArray(res.data)) {
    const list = res.data.map(normalizeSongRequest);
    return {
      list,
      total: list.length,
      page: 1,
      pageSize: list.length
    };
  }
  
  return {
    ...res.data,
    list: res.data.list.map(normalizeSongRequest)
  };
};

export interface RecorderProcess {
  uid: string;
  room_id: number;
  name: string;
  status: string;
  id: number;
  uptime: string;
  start_time?: number | null;
  live_status: number;
  live_start_time?: number | null;
  account_uid?: number | null;
}

export interface RecorderStatusResponse {
  status: 'success' | 'error';
  processes?: RecorderProcess[];
  error?: string;
}

export const getRecorderStatus = async (): Promise<RecorderStatusResponse> => {
  const res = await api.get<RecorderStatusResponse>('/recorders/status');
  return res.data;
};

// ─── BiliAccount Admin APIs ───────────────────────────────────────

export interface BiliAccount {
  uid: number;
  name?: string;
  expires_at?: number;
  /** 是否为「全局默认账号」（同一时刻只有一个） */
  is_active: boolean;
  /** 是否启用（可多个同时启用；停用后不参与房间录制） */
  is_enabled: boolean;
  created_at: number;
}

export interface QrCodeLoginResponse {
  url: string;
  id: string;
}

export interface QrCodePollResponse {
  status: 'scan' | 'completed' | 'error';
  fail_reason?: string;
  uid?: number;
}

const normalizeBiliAccount = (account: any): BiliAccount => {
  return {
    uid: account.uid ?? account.Uid ?? 0,
    name: account.name ?? account.Name,
    expires_at: toNumber(account.expires_at ?? account.expiresAt ?? account.ExpiresAt),
    is_active: account.is_active ?? account.isActive ?? account.IsActive ?? false,
    is_enabled: account.is_enabled ?? account.isEnabled ?? account.IsEnabled ?? true,
    created_at: toNumber(account.created_at ?? account.createdAt ?? account.CreatedAt) ?? 0
  };
};

const normalizeQrPoll = (poll: any): QrCodePollResponse => {
  return {
    status: poll.status ?? poll.Status ?? 'scan',
    fail_reason: poll.fail_reason ?? poll.failReason ?? poll.FailReason,
    uid: toNumber(poll.uid ?? poll.Uid)
  };
};

export const getAuthConfig = () => {
  const token = localStorage.getItem('admin_token') || '';
  return { headers: { Authorization: `Bearer ${token}` } };
};

export const getBiliAccounts = async (): Promise<BiliAccount[]> => {
  const res = await adminApi.get<any[]>('/admin/bili-accounts', getAuthConfig());
  return res.data.map(normalizeBiliAccount);
};

// ─── 采集节点管理（分布式采集上报） ─────────────────────────────

export interface IngestNode {
  id: number;
  nodeId: string;
  name?: string | null;
  isEnabled: boolean;
  lastSeenAt?: number | null;
  totalEvents: number;
  createdAt?: string | null;
}

export interface IngestUpload {
  nodeId: string;
  sessionId: number;
  uid: string;
  liveStartTime: number;
  totalEvents: number;
  from: number;
  to: number;
  lastSeenSecondsAgo: number;
}

export const getIngestNodes = async (): Promise<IngestNode[]> => {
  const res = await adminApi.get<any[]>('/admin/ingest-nodes', getAuthConfig());
  return res.data.map((n) => ({
    id: n.id,
    nodeId: n.nodeId ?? n.node_id,
    name: n.name,
    isEnabled: n.isEnabled ?? n.is_enabled,
    lastSeenAt: n.lastSeenAt ?? n.last_seen_at,
    totalEvents: n.totalEvents ?? n.total_events ?? 0,
    createdAt: n.createdAt ?? n.created_at,
  }));
};

export const createIngestNode = async (nodeId: string, name?: string) => {
  const res = await adminApi.post('/admin/ingest-nodes', { nodeId, name }, getAuthConfig());
  return res.data as { id: number; nodeId: string; name?: string; token: string; note: string };
};

export const toggleIngestNode = async (id: number, isEnabled: boolean) => {
  const res = await adminApi.post(`/admin/ingest-nodes/${id}/toggle`, { isEnabled }, getAuthConfig());
  return res.data;
};

export const deleteIngestNode = async (id: number) => {
  const res = await adminApi.delete(`/admin/ingest-nodes/${id}`, getAuthConfig());
  return res.data;
};

/**
 * 采集节点实时上报状态。
 *
 * 后端返回结构在引入 danmakus 采集端后从「裸数组」升级为
 * `{ sessions, runtimeNodes }`：
 * - sessions：走 HTTP /api/ingest 上报的节点
 * - runtimeNodes：走 danmakus-core WS 长连接的节点
 * 这里把两种形态归一成一个扁平数组，调用方无需关心版本差异。
 */
export const getIngestUploads = async (): Promise<IngestUpload[]> => {
  const res = await adminApi.get<any>('/admin/ingest-uploads', getAuthConfig());
  const payload = res.data;
  if (Array.isArray(payload)) return payload as IngestUpload[];

  const sessions: IngestUpload[] = Array.isArray(payload?.sessions) ? payload.sessions : [];
  const runtimeNodes: any[] = Array.isArray(payload?.runtimeNodes) ? payload.runtimeNodes : [];

  // WS 节点以 activeUploads 展开成逐房间条目，与 HTTP 节点的口径保持一致
  const fromRuntime: IngestUpload[] = [];
  for (const node of runtimeNodes) {
    const active = Array.isArray(node?.activeUploads) ? node.activeUploads : [];
    if (active.length === 0) {
      fromRuntime.push({
        nodeId: node.nodeId,
        sessionId: 0,
        uid: '',
        liveStartTime: 0,
        totalEvents: node.totalEvents ?? 0,
        from: 0,
        to: 0,
        lastSeenSecondsAgo: node.lastSeenSecondsAgo ?? 0,
      } as IngestUpload);
      continue;
    }
    for (const upload of active) {
      fromRuntime.push({
        nodeId: node.nodeId,
        sessionId: upload.sessionId,
        uid: String(upload.streamerUid ?? ''),
        liveStartTime: upload.liveStartTime ?? 0,
        totalEvents: node.totalEvents ?? 0,
        from: 0,
        to: 0,
        lastSeenSecondsAgo: node.lastSeenSecondsAgo ?? 0,
      } as IngestUpload);
    }
  }

  return [...sessions, ...fromRuntime];
};

export const importBiliCookie = async (uid: number, cookie: string) => {
  const res = await adminApi.post('/admin/bili-accounts/import-cookie', { uid, cookie }, getAuthConfig());
  return res.data;
};

export const startBiliQrLogin = async (): Promise<QrCodeLoginResponse> => {
  const res = await adminApi.post<QrCodeLoginResponse>('/admin/bili-accounts/qrcode', {}, getAuthConfig());
  return res.data;
};

export const pollBiliQrLogin = async (id: string): Promise<QrCodePollResponse> => {
  const res = await adminApi.get<any>('/admin/bili-accounts/qrcode/poll', { params: { id }, ...getAuthConfig() });
  return normalizeQrPoll(res.data);
};

export const cancelBiliQrLogin = async (id: string) => {
  const res = await adminApi.post('/admin/bili-accounts/qrcode/cancel', { id }, getAuthConfig());
  return res.data;
};

export const toggleBiliAccountEnabled = async (uid: number, isEnabled: boolean) => {
  const res = await adminApi.post(`/admin/bili-accounts/${uid}/toggle-enabled`, { isEnabled }, getAuthConfig());
  return res.data;
};

export const activateBiliAccount = async (uid: number) => {
  const res = await adminApi.post(`/admin/bili-accounts/${uid}/activate`, {}, getAuthConfig());
  return res.data;
};

export const refreshBiliAccountInfo = async (uid: number) => {
  const res = await adminApi.post(`/admin/bili-accounts/${uid}/refresh-info`, {}, getAuthConfig());
  return res.data;
};

export const refreshBiliAccountAuth = async (uid: number) => {
  const res = await adminApi.post(`/admin/bili-accounts/${uid}/refresh-auth`, {}, getAuthConfig());
  return res.data;
};

export const deleteBiliAccount = async (uid: number) => {
  const res = await adminApi.delete(`/admin/bili-accounts/${uid}`, getAuthConfig());
  return res.data;
};

export interface AccountAssignment {
  room_uid: string;
  room_id: number;
  room_name?: string;
  account_uid: number;
  is_recording: boolean;
}

const normalizeAssignment = (row: any): AccountAssignment => ({
  room_uid: row.room_uid ?? '',
  room_id: row.room_id ?? 0,
  room_name: row.room_name,
  account_uid: row.account_uid ?? 0,
  is_recording: row.is_recording ?? false
});

export const getBiliAccountAssignments = async (): Promise<AccountAssignment[]> => {
  const res = await adminApi.get<any[]>('/admin/bili-accounts/assignments', getAuthConfig());
  return res.data.map(normalizeAssignment);
};

export const reassignBiliRoom = async (roomUid: string, targetUid: number) => {
  const res = await adminApi.post(`/admin/bili-accounts/${targetUid}/reassign/${roomUid}`, {}, getAuthConfig());
  return res.data;
};

export interface HealthCheckIssue {
  uid: string;
  roomId: number;
  reason: string;
  ageSeconds?: number | null;
}

export interface HealthCheckReport {
  checkedAt: string;
  recorderCount: number;
  healthyCount: number;
  staleHeartbeats: HealthCheckIssue[];
  driftIssues: HealthCheckIssue[];
}

const normalizeHealthIssue = (row: any): HealthCheckIssue => ({
  uid: row.uid ?? row.Uid ?? '',
  roomId: Number(row.roomId ?? row.RoomId ?? row.room_id ?? 0),
  reason: row.reason ?? row.Reason ?? '',
  ageSeconds: row.ageSeconds ?? row.AgeSeconds ?? row.age_seconds ?? null
});

export const getHealthCheckReport = async (): Promise<HealthCheckReport> => {
  const res = await adminApi.get<any>('/admin/health-check', getAuthConfig());
  const data = res.data ?? {};
  return {
    checkedAt: data.checkedAt ?? data.CheckedAt ?? '',
    recorderCount: Number(data.recorderCount ?? data.RecorderCount ?? 0),
    healthyCount: Number(data.healthyCount ?? data.HealthyCount ?? 0),
    staleHeartbeats: Array.isArray(data.staleHeartbeats ?? data.StaleHeartbeats)
      ? (data.staleHeartbeats ?? data.StaleHeartbeats).map(normalizeHealthIssue)
      : [],
    driftIssues: Array.isArray(data.driftIssues ?? data.DriftIssues)
      ? (data.driftIssues ?? data.DriftIssues).map(normalizeHealthIssue)
      : []
  };
};

// ─── Changelog ────────────────────────────────────────────────────

export interface ChangelogEntry {
  id: number;
  version: string;
  date: string;
  content: string;
  created_at: string;
}

const normalizeChangelogEntry = (row: any): ChangelogEntry => ({
  id: row.id ?? row.Id ?? 0,
  version: row.version ?? row.Version ?? '',
  date: row.date ?? row.Date ?? '',
  content: row.content ?? row.Content ?? '',
  created_at: row.created_at ?? row.createdAt ?? row.CreatedAt ?? ''
});

const normalizeEmots = (emots: any): Record<string, EmoticonInfo> | undefined => {
  if (!emots || typeof emots !== 'object') return undefined;
  const result: Record<string, EmoticonInfo> = {};
  for (const [key, value] of Object.entries(emots)) {
    if (value && typeof value === 'object') {
      const emot = value as any;
      result[key] = {
        url: emot.url ?? emot.Url,
        emoticonId: emot.emoticon_id ?? emot.emoticonId ?? emot.EmoticonId,
        emoticonUnique: emot.emoticon_unique ?? emot.emoticonUnique ?? emot.EmoticonUnique,
        height: emot.height ?? emot.Height,
        width: emot.width ?? emot.Width
      };
    }
  }
  return Object.keys(result).length > 0 ? result : undefined;
};

export const getChangelog = async (): Promise<ChangelogEntry[]> => {
  const res = await api.get<any[]>('/changelog');
  return res.data.map(normalizeChangelogEntry);
};

export const getAdminChangelog = async (): Promise<ChangelogEntry[]> => {
  const res = await adminApi.get<any[]>('/admin/changelog', getAuthConfig());
  return res.data.map(normalizeChangelogEntry);
};

export const addChangelog = async (version: string, date: string, content: string): Promise<ChangelogEntry> => {
  const res = await adminApi.post<any>('/admin/changelog', { version, date, content }, getAuthConfig());
  return normalizeChangelogEntry(res.data);
};

export const updateChangelog = async (id: number, version: string, date: string, content: string): Promise<ChangelogEntry> => {
  const res = await adminApi.put<any>(`/admin/changelog/${id}`, { version, date, content }, getAuthConfig());
  return normalizeChangelogEntry(res.data);
};

export const deleteChangelog = async (id: number): Promise<void> => {
  await adminApi.delete(`/admin/changelog/${id}`, getAuthConfig());
};

// ─── Log Files ─────────────────────────────────────────────────────

export interface LogFileEntry {
  name: string;
  size: number;
  lastModified: string;
}

export const getLogFiles = async (): Promise<LogFileEntry[]> => {
  const res = await adminApi.get<any[]>('/admin/logs/files', getAuthConfig());
  return (res.data ?? []).map((row: any) => ({
    name: row.name ?? row.Name ?? '',
    size: row.size ?? row.Size ?? 0,
    lastModified: row.lastModified ?? row.LastModified ?? '',
  }));
};

export const getLogContent = async (file?: string, tail = 500): Promise<{
  fileName: string;
  size: number;
  lines: string[];
  content: string;
}> => {
  const params: any = { tail };
  if (file) params.file = file;
  const res = await adminApi.get('/admin/logs/content', { params, ...getAuthConfig() });
  const d = res.data;
  return {
    fileName: d.fileName ?? d.FileName ?? '',
    size: d.size ?? d.Size ?? 0,
    lines: d.lines ?? d.Lines ?? [],
    content: d.content ?? d.Content ?? '',
  };
};

export const downloadLogFile = async (file: string): Promise<Blob> => {
  const res = await adminApi.get('/admin/logs/download', {
    params: { file },
    responseType: 'blob',
    ...getAuthConfig(),
  });
  return res.data;
};
