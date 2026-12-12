<template>
  <section
    class="dm-panel"
    :class="[`is-${variant}`, { 'is-padded': padded }]"
  >
    <header v-if="title || $slots.header || $slots.action" class="dm-panel-header">
      <div class="dm-panel-heading">
        <slot name="header">
          <h2 v-if="title" class="dm-panel-title">{{ title }}</h2>
          <span v-if="subtitle" class="dm-panel-subtitle">{{ subtitle }}</span>
        </slot>
      </div>
      <div v-if="$slots.action" class="dm-panel-action">
        <slot name="action" />
      </div>
    </header>

    <div class="dm-panel-body">
      <slot v-if="loading && $slots.skeleton" name="skeleton" />
      <slot v-else />
    </div>
  </section>
</template>

<script setup lang="ts">
withDefaults(
  defineProps<{
    title?: string;
    subtitle?: string;
    loading?: boolean;
    variant?: 'glass' | 'plain';
    padded?: boolean;
  }>(),
  {
    variant: 'glass',
    padded: true,
    loading: false
  }
);
</script>

<style scoped>
.dm-panel {
  border-radius: var(--dm-radius-lg);
  transition: border-color 180ms var(--dm-ease), background-color 180ms var(--dm-ease);
}

.dm-panel.is-padded {
  padding: var(--dm-space-5);
}

.dm-panel.is-glass {
  background: var(--dm-glass-bg);
  backdrop-filter: blur(var(--dm-glass-blur));
  -webkit-backdrop-filter: blur(var(--dm-glass-blur));
  border: 1px solid var(--dm-glass-border);
  box-shadow: var(--dm-shadow-panel), inset 0 1px 0 rgba(255, 255, 255, 0.06);
  color: var(--dm-on-media-1);
}

.dm-panel.is-plain {
  background: var(--bg-card);
  border: 1px solid var(--border);
  box-shadow: var(--shadow-sm);
  color: var(--text-primary);
}

.dm-panel-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--dm-space-3);
  margin-bottom: var(--dm-space-4);
}

.dm-panel-heading {
  display: flex;
  align-items: baseline;
  gap: var(--dm-space-2);
  min-width: 0;
}

.dm-panel-title {
  margin: 0;
  font-size: var(--dm-fs-lg);
  font-weight: 600;
  letter-spacing: -0.01em;
  line-height: 1.3;
  color: var(--dm-on-media-1);
}

.dm-panel.is-plain .dm-panel-title {
  color: var(--text-primary);
}

.dm-panel-subtitle {
  font-size: var(--dm-fs-xs);
  color: var(--dm-on-media-3);
  white-space: nowrap;
}

.dm-panel.is-plain .dm-panel-subtitle {
  color: var(--text-tertiary);
}

.dm-panel-action {
  flex-shrink: 0;
  display: flex;
  align-items: center;
}

.dm-panel-body {
  min-width: 0;
}

@media (max-width: 767px) {
  .dm-panel.is-padded {
    padding: var(--dm-space-4);
  }

  .dm-panel.is-glass {
    backdrop-filter: none;
    -webkit-backdrop-filter: none;
    background: rgba(20, 20, 26, 0.72);
  }
}
</style>
