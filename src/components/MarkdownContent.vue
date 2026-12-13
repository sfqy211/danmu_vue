<template>
  <div
    class="md-content"
    :class="`is-${theme}`"
    v-html="renderedHtml"
  ></div>
</template>

<script setup lang="ts">
import { computed } from 'vue';
import { renderSafeMarkdown } from '../utils/markdown';

const props = withDefaults(
  defineProps<{
    content?: string | null;
    theme?: 'dark' | 'light';
  }>(),
  {
    content: '',
    theme: 'dark'
  }
);

const renderedHtml = computed(() => renderSafeMarkdown(props.content));
</script>

<style scoped>
.md-content {
  font-size: 13px;
  line-height: 1.65;
  word-break: break-word;
}

.md-content.is-dark {
  color: rgba(255, 255, 255, 0.88);
  --md-strong: #ffffff;
  --md-muted: rgba(255, 255, 255, 0.62);
  --md-border: rgba(255, 255, 255, 0.14);
  --md-code-bg: rgba(255, 255, 255, 0.09);
  --md-quote-bg: rgba(255, 255, 255, 0.04);
  --md-link: #ff8fb1;
}

.md-content.is-light {
  color: #303133;
  --md-strong: #18181b;
  --md-muted: #606266;
  --md-border: #dcdfe6;
  --md-code-bg: rgba(0, 0, 0, 0.06);
  --md-quote-bg: rgba(0, 0, 0, 0.03);
  --md-link: #e05380;
}

.md-content :deep(> *:first-child) {
  margin-top: 0;
}

.md-content :deep(> *:last-child) {
  margin-bottom: 0;
}

.md-content :deep(p) {
  margin: 0 0 8px;
}

.md-content :deep(h1),
.md-content :deep(h2),
.md-content :deep(h3),
.md-content :deep(h4) {
  margin: 10px 0 6px;
  font-weight: 700;
  line-height: 1.35;
  color: var(--md-strong);
}

.md-content :deep(h1) {
  font-size: 16px;
}

.md-content :deep(h2) {
  font-size: 15px;
}

.md-content :deep(h3) {
  font-size: 14px;
}

.md-content :deep(h4) {
  font-size: 13px;
}

.md-content :deep(strong) {
  font-weight: 700;
  color: var(--md-strong);
}

.md-content :deep(em) {
  font-style: italic;
}

.md-content :deep(del) {
  opacity: 0.65;
}

.md-content :deep(ul),
.md-content :deep(ol) {
  margin: 4px 0 8px;
  padding-left: 18px;
}

.md-content :deep(li) {
  margin: 2px 0;
}

.md-content :deep(blockquote) {
  margin: 6px 0 8px;
  padding: 5px 10px;
  border-left: 3px solid var(--md-link);
  background: var(--md-quote-bg);
  border-radius: 0 6px 6px 0;
  color: var(--md-muted);
}

.md-content :deep(code) {
  padding: 1px 5px;
  border-radius: 4px;
  background: var(--md-code-bg);
  font-family: 'SFMono-Regular', Consolas, monospace;
  font-size: 0.9em;
}

.md-content :deep(pre) {
  margin: 6px 0 8px;
  padding: 8px 10px;
  border-radius: 8px;
  background: var(--md-code-bg);
  overflow-x: auto;
}

.md-content :deep(pre code) {
  padding: 0;
  background: transparent;
}

.md-content :deep(hr) {
  border: 0;
  border-top: 1px solid var(--md-border);
  margin: 10px 0;
}

.md-content :deep(a) {
  color: var(--md-link);
  text-decoration: underline;
  text-underline-offset: 2px;
}

.md-content :deep(a:hover) {
  opacity: 0.85;
}
</style>
