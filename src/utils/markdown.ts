const escapeHtml = (input: string): string =>
  input
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');

const sanitizeUrl = (rawUrl: string): string | null => {
  const trimmed = rawUrl.trim();
  if (!trimmed) return null;
  // Disallow control characters and unsafe protocols
  if (/[\u0000-\u001F\u007F]/.test(trimmed)) return null;
  if (/^(https?:\/\/|\/)/i.test(trimmed)) {
    return trimmed;
  }
  return null;
};

const renderInline = (raw: string): string => {
  // 1. Extract inline code spans first so formatting inside `...` is untouched
  const codeSpans: string[] = [];
  let text = escapeHtml(raw).replace(/`([^`\n]+)`/g, (_, code: string) => {
    const idx = codeSpans.push(`<code>${code}</code>`) - 1;
    return `\u0000CODE${idx}\u0000`;
  });

  // 2. Links: [label](url)
  text = text.replace(/\[([^\]\n]+)\]\(([^)\s]+)\)/g, (match, label: string, url: string) => {
    const safeUrl = sanitizeUrl(url.replace(/&amp;/g, '&'));
    if (!safeUrl) return match;
    const escapedHref = safeUrl.replace(/"/g, '&quot;');
    return `<a href="${escapedHref}" target="_blank" rel="noopener noreferrer">${label}</a>`;
  });

  // 3. Bold + Italic, Bold, Italic, Strikethrough
  text = text.replace(/\*\*\*([^\s*](?:[^*]*[^\s*])?)\*\*\*/g, '<strong><em>$1</em></strong>');
  text = text.replace(/\*\*([^\s*](?:[^*]*[^\s*])?)\*\*/g, '<strong>$1</strong>');
  text = text.replace(/__([^\s_](?:[^_]*[^\s_])?)__/g, '<strong>$1</strong>');
  text = text.replace(/~~([^\s~](?:[^~]*[^\s~])?)~~/g, '<del>$1</del>');
  text = text.replace(/(^|[^*])\*([^\s*](?:[^*\n]*[^\s*])?)\*(?!\*)/g, '$1<em>$2</em>');
  text = text.replace(/(^|[^\w])_([^\s_](?:[^_\n]*[^\s_])?)_(?!\w)/g, '$1<em>$2</em>');

  // 4. Restore inline code spans
  text = text.replace(/\u0000CODE(\d+)\u0000/g, (_, idx: string) => codeSpans[Number(idx)] ?? '');

  return text;
};

/**
 * Lightweight, XSS-safe Markdown renderer tailored for VTuber recommendation bios.
 * Escapes all raw HTML first, then parses headings, lists, blockquotes, code blocks,
 * horizontal rules, emphasis, strikethrough, inline code, links, and line breaks.
 */
export const renderSafeMarkdown = (source?: string | null): string => {
  if (!source) return '';
  const normalized = source.replace(/\r\n?/g, '\n').trim();
  if (!normalized) return '';

  const lines = normalized.split('\n');
  const blocks: string[] = [];
  let i = 0;

  while (i < lines.length) {
    const line = lines[i];

    // Skip blank lines
    if (/^\s*$/.test(line)) {
      i++;
      continue;
    }

    // Fenced code block ```
    const fenceMatch = line.match(/^```/);
    if (fenceMatch) {
      const codeLines: string[] = [];
      i++;
      while (i < lines.length && !/^```/.test(lines[i])) {
        codeLines.push(lines[i]);
        i++;
      }
      if (i < lines.length) i++; // consume closing ```
      blocks.push(`<pre><code>${escapeHtml(codeLines.join('\n'))}</code></pre>`);
      continue;
    }

    // Horizontal rule
    if (/^\s*([-*_])\s*\1\s*\1[\s\-*_]*$/.test(line)) {
      blocks.push('<hr />');
      i++;
      continue;
    }

    // Headings (# to ####)
    const headingMatch = line.match(/^(#{1,4})\s+(.+)$/);
    if (headingMatch) {
      const level = Math.min(4, headingMatch[1].length);
      blocks.push(`<h${level}>${renderInline(headingMatch[2].trim())}</h${level}>`);
      i++;
      continue;
    }

    // Blockquote (> ...)
    if (/^\s*>\s?/.test(line)) {
      const quoteLines: string[] = [];
      while (i < lines.length && /^\s*>\s?/.test(lines[i])) {
        quoteLines.push(lines[i].replace(/^\s*>\s?/, ''));
        i++;
      }
      const inner = quoteLines.map((l) => renderInline(l)).join('<br />');
      blocks.push(`<blockquote>${inner}</blockquote>`);
      continue;
    }

    // Unordered list (-, *, +)
    if (/^\s*[-*+]\s+/.test(line)) {
      const items: string[] = [];
      while (i < lines.length && /^\s*[-*+]\s+/.test(lines[i])) {
        items.push(`<li>${renderInline(lines[i].replace(/^\s*[-*+]\s+/, ''))}</li>`);
        i++;
      }
      blocks.push(`<ul>${items.join('')}</ul>`);
      continue;
    }

    // Ordered list (1. ...)
    if (/^\s*\d+\.\s+/.test(line)) {
      const items: string[] = [];
      while (i < lines.length && /^\s*\d+\.\s+/.test(lines[i])) {
        items.push(`<li>${renderInline(lines[i].replace(/^\s*\d+\.\s+/, ''))}</li>`);
        i++;
      }
      blocks.push(`<ol>${items.join('')}</ol>`);
      continue;
    }

    // Paragraph (preserve soft line breaks inside the same paragraph)
    const paraLines: string[] = [];
    while (
      i < lines.length &&
      !/^\s*$/.test(lines[i]) &&
      !/^```/.test(lines[i]) &&
      !/^(#{1,4})\s+/.test(lines[i]) &&
      !/^\s*>\s?/.test(lines[i]) &&
      !/^\s*[-*+]\s+/.test(lines[i]) &&
      !/^\s*\d+\.\s+/.test(lines[i]) &&
      !/^\s*([-*_])\s*\1\s*\1[\s\-*_]*$/.test(lines[i])
    ) {
      paraLines.push(renderInline(lines[i]));
      i++;
    }
    if (paraLines.length > 0) {
      blocks.push(`<p>${paraLines.join('<br />')}</p>`);
    }
  }

  return blocks.join('');
};
