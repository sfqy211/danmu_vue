<template>
  <svg
    class="radar-hex-chart"
    :class="`is-${theme}`"
    viewBox="0 0 320 248"
    role="img"
    :aria-label="ariaLabel"
  >
    <defs>
      <radialGradient :id="gradId" cx="50%" cy="50%" r="55%">
        <stop offset="0%" :stop-color="accent" stop-opacity="0.52" />
        <stop offset="100%" :stop-color="accent" stop-opacity="0.18" />
      </radialGradient>
      <filter :id="glowId" x="-25%" y="-25%" width="150%" height="150%">
        <feGaussianBlur stdDeviation="2.5" result="blur" />
        <feMerge>
          <feMergeNode in="blur" />
          <feMergeNode in="SourceGraphic" />
        </feMerge>
      </filter>
    </defs>

    <!-- 5 concentric hexagon rings -->
    <g class="radar-grid">
      <polygon
        v-for="ring in rings"
        :key="ring.level"
        :points="ring.points"
        :class="['grid-ring', { 'is-outer': ring.level === 5 }]"
      />
      <line
        v-for="axis in axes"
        :key="axis.key"
        :x1="CX"
        :y1="CY"
        :x2="axis.outerX"
        :y2="axis.outerY"
        class="grid-spoke"
      />
    </g>

    <!-- Data polygon -->
    <polygon
      :points="dataPoints"
      :fill="`url(#${gradId})`"
      :stroke="accent"
      stroke-width="2.2"
      stroke-linejoin="round"
      :filter="`url(#${glowId})`"
      class="data-polygon"
    />

    <!-- Data vertex dots -->
    <circle
      v-for="pt in dataVertices"
      :key="pt.key"
      :cx="pt.x"
      :cy="pt.y"
      r="3.4"
      :fill="accent"
      class="data-dot"
    />

    <!-- Axis labels & values -->
    <g class="radar-labels">
      <g v-for="axis in axes" :key="axis.key" :transform="`translate(${axis.labelX}, ${axis.labelY})`">
        <text
          :text-anchor="axis.anchor"
          :dy="axis.dyName"
          class="axis-name"
        >
          {{ axis.label }}
        </text>
        <text
          :text-anchor="axis.anchor"
          :dy="axis.dyVal"
          class="axis-val"
          :fill="accent"
        >
          {{ formatScore(axis.value) }}
        </text>
      </g>
    </g>
  </svg>
</template>

<script setup lang="ts">
import { computed, useId } from 'vue';
import {
  DEFAULT_RECOMMEND_DIMENSION_LABELS,
  type RecommendDimension
} from '../api/danmaku';

const props = withDefaults(
  defineProps<{
    dimensions?: RecommendDimension[];
    accent?: string;
    theme?: 'dark' | 'light';
  }>(),
  {
    accent: '#ff5a52',
    theme: 'dark'
  }
);

const uid = useId().replace(/[^a-zA-Z0-9_-]/g, '');
const gradId = `radar-fill-${uid}`;
const glowId = `radar-glow-${uid}`;

const CX = 160;
const CY = 124;
const MAX_R = 70;
const MAX_VAL = 5;

const angleForIndex = (i: number) => (-90 + i * 60) * (Math.PI / 180);

const pointAt = (i: number, radius: number) => {
  const rad = angleForIndex(i);
  return {
    x: +(CX + Math.cos(rad) * radius).toFixed(2),
    y: +(CY + Math.sin(rad) * radius).toFixed(2)
  };
};

const normalizedDimensions = computed<RecommendDimension[]>(() =>
  DEFAULT_RECOMMEND_DIMENSION_LABELS.map((defaultLabel, idx) => {
    const item = props.dimensions?.[idx];
    const label = typeof item?.label === 'string' && item.label.trim() ? item.label.trim() : defaultLabel;
    const rawVal = item?.value;
    const value =
      typeof rawVal === 'number' && Number.isFinite(rawVal)
        ? Math.min(MAX_VAL, Math.max(0, rawVal))
        : 0;
    return { label, value };
  })
);

const rings = computed(() =>
  [1, 2, 3, 4, 5].map((level) => {
    const r = (MAX_R * level) / MAX_VAL;
    const points = DEFAULT_RECOMMEND_DIMENSION_LABELS.map((_, i) => {
      const p = pointAt(i, r);
      return `${p.x},${p.y}`;
    }).join(' ');
    return { level, points };
  })
);

const axes = computed(() =>
  normalizedDimensions.value.map((dim, i) => {
    const outer = pointAt(i, MAX_R);
    const value = dim.value;

    // Label positioning tuned for each of the 6 hexagon vertices
    let labelX = outer.x;
    let labelY = outer.y;
    let anchor: 'middle' | 'start' | 'end' = 'middle';
    let dyName = '-0.35em';
    let dyVal = '0.95em';

    if (i === 0) {
      // Top
      labelY = outer.y - 16;
      anchor = 'middle';
      dyName = '-0.35em';
      dyVal = '0.95em';
    } else if (i === 3) {
      // Bottom
      labelY = outer.y + 18;
      anchor = 'middle';
      dyName = '0.15em';
      dyVal = '1.4em';
    } else if (i === 1 || i === 2) {
      // Right
      labelX = outer.x + 12;
      labelY = outer.y + (i === 1 ? -4 : 4);
      anchor = 'start';
      dyName = '-0.15em';
      dyVal = '1.15em';
    } else {
      // Left
      labelX = outer.x - 12;
      labelY = outer.y + (i === 5 ? -4 : 4);
      anchor = 'end';
      dyName = '-0.15em';
      dyVal = '1.15em';
    }

    return {
      key: `dim-${i}`,
      label: dim.label,
      value,
      outerX: outer.x,
      outerY: outer.y,
      labelX: +labelX.toFixed(2),
      labelY: +labelY.toFixed(2),
      anchor,
      dyName,
      dyVal
    };
  })
);

const dataVertices = computed(() =>
  normalizedDimensions.value.map((dim, i) => {
    const r = (MAX_R * dim.value) / MAX_VAL;
    const p = pointAt(i, r);
    return { key: `dim-${i}`, x: p.x, y: p.y };
  })
);

const dataPoints = computed(() =>
  dataVertices.value.map((p) => `${p.x},${p.y}`).join(' ')
);

const formatScore = (val: number) => {
  if (Number.isInteger(val)) return String(val);
  return val.toFixed(1);
};

const ariaLabel = computed(() =>
  axes.value.map((a) => `${a.label} ${formatScore(a.value)}`).join('，')
);
</script>

<style scoped>
.radar-hex-chart {
  width: 100%;
  height: auto;
  display: block;
  overflow: visible;
  user-select: none;
}

.grid-ring {
  fill: none;
  stroke-width: 1;
}

.grid-spoke {
  stroke-width: 1;
}

.radar-hex-chart.is-dark .grid-ring {
  stroke: rgba(255, 255, 255, 0.11);
}

.radar-hex-chart.is-dark .grid-ring.is-outer {
  stroke: rgba(255, 255, 255, 0.22);
  fill: rgba(255, 255, 255, 0.025);
}

.radar-hex-chart.is-dark .grid-spoke {
  stroke: rgba(255, 255, 255, 0.09);
}

.radar-hex-chart.is-dark .axis-name {
  fill: rgba(255, 255, 255, 0.86);
}

.radar-hex-chart.is-dark .data-dot {
  stroke: #14161f;
  stroke-width: 1.4;
}

.radar-hex-chart.is-light .grid-ring {
  stroke: rgba(0, 0, 0, 0.12);
}

.radar-hex-chart.is-light .grid-ring.is-outer {
  stroke: rgba(0, 0, 0, 0.24);
  fill: rgba(0, 0, 0, 0.02);
}

.radar-hex-chart.is-light .grid-spoke {
  stroke: rgba(0, 0, 0, 0.1);
}

.radar-hex-chart.is-light .axis-name {
  fill: #303133;
}

.radar-hex-chart.is-light .data-dot {
  stroke: #ffffff;
  stroke-width: 1.4;
}

.axis-name {
  font-size: 11.5px;
  font-weight: 600;
}

.axis-val {
  font-size: 11px;
  font-weight: 700;
  font-variant-numeric: tabular-nums;
}

.data-polygon {
  transition: all 0.22s ease;
}
</style>
