<script setup>
import { tr } from '../lib/i18n';
import { ref, onMounted, onBeforeUnmount, watch } from 'vue';
import * as monaco from 'monaco-editor';
import { theme as appTheme } from '../lib/theme';
import { editorFontSize, setEditorFontSize, DEFAULT_FONT } from '../lib/editorFont';
import { CppLsp } from '../lib/cpplsp';
import { ensureSnippetProvider } from '../lib/snippets';
import { withBase } from '../lib/base';
import {
  editorThemePref, editorFontFamily, setEditorTheme, setEditorFontFamily,
  THEME_OPTIONS, FONT_OPTIONS, resolveEditorTheme, defineCustomThemesOnce,
  importVscodeTheme, hasCustomTheme, customThemeLabel,
  cppFormatStyle, setCppFormatStyle, CPP_FORMAT_STYLE_OPTIONS,
} from '../lib/editorPrefs';

defineCustomThemesOnce();

function editorTheme() {
  const dark = appTheme.value === 'dark'
    || (appTheme.value === 'system' && window.matchMedia('(prefers-color-scheme: dark)').matches);
  return resolveEditorTheme(dark);
}

const props = defineProps({
  modelValue: { type: String, default: '' },
  language: { type: String, default: 'cpp' },
  // when set to 'c' | 'cpp', connect the clangd LSP bridge for this editor
  lsp: { type: [String, Boolean], default: false },
  readOnly: { type: Boolean, default: false },
  // base filename (no extension) offered when downloading this editor's content
  filename: { type: String, default: 'code' },
  // Exam-mode deterrent, not real security — a determined student can still retype
  // pasted content, disable JS, etc. See Board.vue's exam-mode toggle.
  blockPaste: { type: Boolean, default: false },
});
const emit = defineEmits(['update:modelValue']);

const el = ref(null);
let editor = null;
let selfEmit = false;   // true while we're emitting our own change — don't echo it back

// ---- exam-mode paste block (deterrent only — see the prop's doc comment) ----
// Monaco doesn't route paste through a plain DOM 'paste' listener when the browser
// supports the EditContext API (see hasEditContext below) — preventDefault() on that
// event does nothing there. onDidPaste fires after Monaco's own model edit either way,
// so detect-then-undo is the reliable way to block it regardless of input backend.
const pasteBlockedFlash = ref(false);
let pasteFlashTimer = null;
let pasteDisposable = null;
function onEditorPaste() {
  if (!props.blockPaste) return;
  editor.trigger('beecoding', 'undo', null);
  pasteBlockedFlash.value = true;
  clearTimeout(pasteFlashTimer);
  pasteFlashTimer = setTimeout(() => { pasteBlockedFlash.value = false; }, 1500);
}

// Touch devices: Monaco's virtual-keyboard/IME handling is fragile. The browser
// EditContext API fixes most of the "typed char lands wrong / deletes the wrong
// one" desync; auto-closing pairs and Enter-accepts-suggestion make it worse on a
// phone, so turn those off there.
const coarse = typeof window !== 'undefined' && window.matchMedia?.('(pointer: coarse)').matches;
const hasEditContext = typeof window !== 'undefined' && 'EditContext' in window;

// ---- per-browser editor prefs (font size, LSP on/off) -----------------------
const LSP_KEY = 'beecoding.editor.lsp';
// font size is shared with the stdin/output panels beside the editor — see lib/editorFont.js
const fontSize = editorFontSize;
// Nothing stored = the person never chose: the platform default decides once the probe below answers; a stored choice always wins.
const lspChoice = (() => { try { return localStorage.getItem(LSP_KEY); } catch { return null; } })();
const lspEnabled = ref(lspChoice === '1');

// Is the clangd bridge switched on server-side? Asked once, shared by every editor.
// Without this the editor opens a WebSocket that the server rejects -> console error.
const serverLsp = ref(false);
let serverLspProbe = null;
function probeServerLsp() {
  serverLspProbe ??= fetch(withBase('/api/lsp/enabled'), { credentials: 'include' })
    .then((r) => (r.ok ? r.json() : null))
    .then((j) => { if (lspChoice === null && j?.defaultOn === true) lspEnabled.value = true; return j?.enabled === true; })
    .catch(() => false);
  return serverLspProbe;
}

// this editor can talk to clangd at all?
const lspCapable = () => props.lsp === true || props.lsp === 'c' || props.lsp === 'cpp';

function applyFont(px) {
  setEditorFontSize(px);   // the watch(fontSize) below pushes it into the editor
}
function toggleLsp() {
  lspEnabled.value = !lspEnabled.value;
  try { localStorage.setItem(LSP_KEY, lspEnabled.value ? '1' : '0'); } catch { /* ignore */ }
  if (lspEnabled.value) { lspState.value = 'on'; initLsp(); } else disposeLsp();
}

// ---- clangd LSP wiring --------------------------------------------------------
// clangd processes are scarce on the server (Lsp:MaxConcurrent), so a session is only held while it is useful:
//   on    – connected
//   busy  – the server had no free slot; try again later
//   elsewhere – the same account opened another editor, which took the session; no auto-reconnect
//   idle  – the server closed it after a quiet spell, or the tab was hidden for a while; reconnects when you type
// Being turned away is never an error — the editor just keeps the basic word/snippet completion.
const lspState = ref('on');   // meaningful once serverLsp is true and lspEnabled is on
const RETRY_MS = 60_000;      // while busy, try again this often if the tab is visible
const WAKE_COOLDOWN_MS = 30_000;   // ...and typing alone retries at most this often
const HIDDEN_RELEASE_MS = 60_000;  // give the slot back after the tab has been hidden this long
let lspClient = null;
let lspRetryTimer = null;
let hiddenTimer = null;
let lastAttempt = 0;
let connecting = false;

function scheduleRetry() {
  clearTimeout(lspRetryTimer);
  lspRetryTimer = setTimeout(() => wakeLsp(true), RETRY_MS);
}
/** Typing / focusing / the retry timer: reconnect if we gave up the session or were turned away. */
function wakeLsp(force = false) {
  if (!lspEnabled.value || !serverLsp.value || connecting || document.hidden || props.readOnly) return;
  if (lspState.value !== 'busy' && lspState.value !== 'idle') return;
  if (!force && Date.now() - lastAttempt < WAKE_COOLDOWN_MS && lspState.value === 'busy') return;
  disposeLsp(false);
  initLsp();
}
function onVisibility() {
  if (document.hidden) {
    clearTimeout(hiddenTimer);
    hiddenTimer = setTimeout(() => {
      if (document.hidden && lspClient) { disposeLsp(false); lspState.value = 'idle'; }
    }, HIDDEN_RELEASE_MS);
  } else {
    clearTimeout(hiddenTimer);
    wakeLsp(true);
  }
}
if (typeof document !== 'undefined') document.addEventListener('visibilitychange', onVisibility);

let lspDisposables = [];
let changeTimer = null;
let changePending = false;
// Send the edit to clangd now instead of waiting out the debounce — requests that depend on the cursor position
// (completion, hover, signature help) must see the same text the editor has.
function flushChange() {
  clearTimeout(changeTimer);
  if (!changePending || !lspClient || !editor) return;
  changePending = false;
  lspClient.didChange(editor.getValue());
}

const COMPLETION_KIND = {           // LSP CompletionItemKind -> monaco
  1: 18, 2: 1, 3: 1, 4: 0, 5: 3, 6: 4, 7: 6, 8: 7, 9: 8, 10: 9, 11: 12, 12: 13,
  13: 15, 14: 17, 15: 27, 16: 19, 17: 20, 18: 18, 19: 23, 20: 16, 21: 14, 22: 5,
  23: 22, 24: 10, 25: 24,
};
const MARKER_SEV = { 1: 8, 2: 4, 3: 2, 4: 1 };   // LSP DiagnosticSeverity -> monaco.MarkerSeverity

const toLspPos = (p) => ({ line: p.lineNumber - 1, character: p.column - 1 });
const toMonacoRange = (r) => new monaco.Range(r.start.line + 1, r.start.character + 1, r.end.line + 1, r.end.character + 1);
const asText = (c) => (typeof c === 'string' ? c : Array.isArray(c) ? c.map(asText).join('\n\n') : (c?.value ?? ''));

// clangd computes its textEdit range against ITS copy of the file. If that copy is a keystroke behind the editor
// the range is off and accepting "angka" after typing "an" leaves "anangka". So the range is only trusted when it
// is on the cursor line and ends at the cursor; otherwise the word under the cursor is replaced.
function toMonacoCompletion(it, fallbackRange, position) {
  const edit = it.textEdit;
  let range = fallbackRange;
  const e = edit?.range || edit?.replace;
  if (e) {
    const r = new monaco.Range(e.start.line + 1, e.start.character + 1, e.end.line + 1, e.end.character + 1);
    if (r.startLineNumber === position.lineNumber && r.endLineNumber === position.lineNumber
        && r.endColumn === position.column && r.startColumn <= fallbackRange.startColumn) range = r;
  }
  return {
    label: (it.label || '').replace(/^\s+/, ''),   // clangd left-pads labels
    kind: COMPLETION_KIND[it.kind] ?? 0,
    detail: it.detail || (it.labelDetails?.detail ?? ''),
    documentation: it.documentation ? { value: asText(it.documentation) } : undefined,
    insertText: edit?.newText ?? it.insertText ?? it.label,
    insertTextRules: it.insertTextFormat === 2
      ? monaco.languages.CompletionItemInsertTextRule.InsertAsSnippet : 0,
    range,
    sortText: it.sortText,
    filterText: it.filterText,
    commitCharacters: it.commitCharacters,
  };
}

async function initLsp() {
  if (!lspEnabled.value || props.readOnly || !serverLsp.value) return;
  const lang = props.lsp === true ? props.language : props.lsp;
  if (lang !== 'c' && lang !== 'cpp') return;

  connecting = true; lastAttempt = Date.now();
  try {
    lspClient = new CppLsp(lang, cppFormatStyle.value);
    await lspClient.connect();
    await lspClient.open(editor.getValue());
  } catch {
    lspClient?.close();
    lspClient = null;               // no free slot / bridge down -> word-based only, try again later
    connecting = false;
    if (lspEnabled.value) { lspState.value = 'busy'; scheduleRetry(); }
    return;
  }
  connecting = false;
  lspState.value = 'on';
  clearTimeout(lspRetryTimer);
  const mineClient = lspClient;
  // The server ends a quiet session (Lsp:IdleTimeoutSeconds): tidy up and reconnect on the next keystroke.
  // "replaced" = the same account opened another editor: stay on basic completion (no auto-reconnect, or two tabs would keep evicting each other).
  lspClient.onClose((reason) => { if (lspClient === mineClient) { disposeLsp(false); lspState.value = reason === 'replaced' ? 'elsewhere' : 'idle'; } });

  lspDisposables.push(editor.onDidChangeModelContent(() => {
    changePending = true;
    clearTimeout(changeTimer);
    changeTimer = setTimeout(flushChange, 250);
  }));

  const mine = () => lspClient && editor && editor.getModel();

  lspDisposables.push(monaco.languages.registerCompletionItemProvider(props.language, {
    triggerCharacters: ['.', '>', ':', '<', '"', '/', ' '],
    async provideCompletionItems(model, position, ctx) {
      if (!mine() || model !== editor.getModel()) return { suggestions: [] };
      flushChange();
      const r = await lspClient.completion(toLspPos(position), ctx?.triggerCharacter);
      const items = r?.items ?? (Array.isArray(r) ? r : []);
      const w = model.getWordUntilPosition(position);
      const range = new monaco.Range(position.lineNumber, w.startColumn, position.lineNumber, w.endColumn);
      return { suggestions: items.map((it) => toMonacoCompletion(it, range, position)), incomplete: !!r?.isIncomplete };
    },
  }));

  lspDisposables.push(monaco.languages.registerHoverProvider(props.language, {
    async provideHover(model, position) {
      if (!mine() || model !== editor.getModel()) return null;
      flushChange();
      const h = await lspClient.hover(toLspPos(position));
      if (!h?.contents) return null;
      return { contents: [{ value: asText(h.contents) }] };
    },
  }));

  lspDisposables.push(monaco.languages.registerSignatureHelpProvider(props.language, {
    signatureHelpTriggerCharacters: ['(', ','],
    signatureHelpRetriggerCharacters: [','],
    async provideSignatureHelp(model, position) {
      if (!mine() || model !== editor.getModel()) return null;
      flushChange();
      const s = await lspClient.signatureHelp(toLspPos(position));
      if (!s?.signatures?.length) return null;
      return {
        value: {
          signatures: s.signatures.map((sig) => ({
            label: sig.label,
            documentation: sig.documentation ? { value: asText(sig.documentation) } : undefined,
            parameters: (sig.parameters || []).map((p) => ({ label: p.label })),
          })),
          activeSignature: s.activeSignature ?? 0,
          activeParameter: s.activeParameter ?? 0,
        },
        dispose() {},
      };
    },
  }));

  lspDisposables.push(monaco.languages.registerDocumentFormattingEditProvider(props.language, {
    async provideDocumentFormattingEdits(model, options) {
      if (!mine() || model !== editor.getModel()) return [];
      const edits = await lspClient.formatting(options.tabSize, options.insertSpaces);
      return (edits || []).map((e) => ({ range: toMonacoRange(e.range), text: e.newText }));
    },
  }));

  lspClient.onDiagnostics((diags) => {
    const model = editor?.getModel();
    if (!model) return;
    monaco.editor.setModelMarkers(model, 'clangd', (diags || []).map((d) => ({
      severity: MARKER_SEV[d.severity] ?? 4,
      message: d.message,
      source: d.source || 'clangd',
      startLineNumber: d.range.start.line + 1,
      startColumn: d.range.start.character + 1,
      endLineNumber: d.range.end.line + 1,
      endColumn: d.range.end.character + 1,
    })));
  });
}

function disposeLsp(final = true) {
  clearTimeout(changeTimer);
  if (final) { clearTimeout(lspRetryTimer); clearTimeout(hiddenTimer); }
  changePending = false;
  lspDisposables.forEach((d) => { try { d.dispose(); } catch { /* ignore */ } });
  lspDisposables = [];
  try { if (editor?.getModel()) monaco.editor.setModelMarkers(editor.getModel(), 'clangd', []); } catch { /* ignore */ }
  lspClient?.close();
  lspClient = null;
}

// ---- editor lifecycle -------------------------------------------------------
onMounted(() => {
  ensureSnippetProvider();
  editor = monaco.editor.create(el.value, {
    value: props.modelValue,
    language: props.language,
    theme: editorTheme(),
    fontSize: fontSize.value,
    fontFamily: editorFontFamily.value || undefined,
    minimap: { enabled: false },
    scrollBeyondLastLine: false,
    automaticLayout: true,
    tabSize: 4,
    readOnly: props.readOnly,
    experimentalEditContext: hasEditContext,
    // on touch devices the font-size/LSP overlay is always visible (no hover to
    // reveal it), so give line 1 room to clear it instead of sitting underneath.
    padding: coarse ? { top: 40 } : undefined,   // room for the 32 px touch buttons of the toolbar above
    ...(coarse ? {
      wordWrap: 'on',
      autoClosingBrackets: 'never',
      autoClosingQuotes: 'never',
      autoClosingOvertype: 'never',
      autoSurround: 'never',
      acceptSuggestionOnEnter: 'off',
      tabCompletion: 'off',
      contextmenu: false,
    } : {}),
  });
  editor.onDidChangeModelContent(() => {
    selfEmit = true;
    emit('update:modelValue', editor.getValue());
    selfEmit = false;
  });
  pasteDisposable = editor.onDidPaste(onEditorPaste);

  // right-click menu / shortcuts: font size + LSP toggle
  editor.addAction({
    id: 'beecoding.fontInc', label: 'Editor: Increase font size',
    keybindings: [monaco.KeyMod.CtrlCmd | monaco.KeyCode.Equal],
    contextMenuGroupId: 'zz_beecoding', contextMenuOrder: 1,
    run: () => applyFont(fontSize.value + 1),
  });
  editor.addAction({
    id: 'beecoding.fontDec', label: 'Editor: Decrease font size',
    keybindings: [monaco.KeyMod.CtrlCmd | monaco.KeyCode.Minus],
    contextMenuGroupId: 'zz_beecoding', contextMenuOrder: 2,
    run: () => applyFont(fontSize.value - 1),
  });
  editor.addAction({
    id: 'beecoding.fontReset', label: 'Editor: Reset font size',
    keybindings: [monaco.KeyMod.CtrlCmd | monaco.KeyCode.Digit0],
    contextMenuGroupId: 'zz_beecoding', contextMenuOrder: 3,
    run: () => applyFont(DEFAULT_FONT),
  });
  // Theme + font family: command palette only (F1) — deliberately not toolbar buttons,
  // there are enough of those already. Each choice is its own palette entry since the
  // standalone monaco-editor package has no quick-pick API to show a sub-menu from a
  // single action.
  THEME_OPTIONS.forEach((t) => editor.addAction({
    id: `beecoding.theme.${t.id}`, label: `Editor: Theme — ${t.label}`,
    run: () => setEditorTheme(t.id),
  }));
  FONT_OPTIONS.forEach((f) => editor.addAction({
    id: `beecoding.font.${f.label}`, label: `Editor: Font — ${f.label}`,
    run: () => setEditorFontFamily(f.id),
  }));
  editor.addAction({
    id: 'beecoding.theme.import', label: 'Editor: Theme — Import from URL or JSON…',
    run: async () => {
      const input = window.prompt(
        tr('Paste a VS Code theme\'s raw JSON URL, or paste the theme JSON itself.') + '\n' +
        tr('Fidelity is best-effort — editor colors carry over well, syntax highlighting is approximate.'));
      if (!input) return;
      try { await importVscodeTheme(input); }
      catch (e) { window.alert(tr('Couldn\'t import that theme: {error}', { error: e.message })); }
    },
  });
  if (hasCustomTheme()) {
    editor.addAction({
      id: 'beecoding.theme.custom', label: `Editor: Theme — ${customThemeLabel()}`,
      run: () => setEditorTheme('bc-custom'),
    });
  }
  if (lspCapable() && !props.readOnly) {
    editor.onDidChangeModelContent(() => wakeLsp());
    editor.onDidFocusEditorText(() => wakeLsp());
    probeServerLsp().then((ok) => {
      serverLsp.value = ok;
      if (!ok) return;
      editor?.addAction({
        id: 'beecoding.toggleLsp', label: 'Editor: Toggle C/C++ IntelliSense (LSP)',
        contextMenuGroupId: 'zz_beecoding', contextMenuOrder: 4,
        run: () => toggleLsp(),
      });
      // clang-format's style pickers a fresh clangd session — the .clang-format file is
      // written once when the session's workspace is created (see ClangdSession.cs).
      CPP_FORMAT_STYLE_OPTIONS.forEach((s) => editor?.addAction({
        id: `beecoding.cppFormatStyle.${s.id}`, label: `Editor: C/C++ Format Style — ${s.label}`,
        run: () => { setCppFormatStyle(s.id); disposeLsp(); if (!props.readOnly) initLsp(); },
      }));
      if (!props.readOnly) initLsp();
    });
  }
});

watch(() => props.readOnly, (ro) => editor?.updateOptions({ readOnly: ro }));

watch(() => props.modelValue, (v) => {
  if (!editor || selfEmit) return;
  if (v === editor.getValue()) return;
  // A read-only editor (live viewer) must always follow modelValue. executeEdits is a
  // no-op while readOnly is on, so replace the whole buffer with setValue instead.
  if (props.readOnly) { editor.setValue(v || ''); return; }
  // Editable: don't yank text out from under someone who is typing (scrambled input on
  // mobile); apply as a scoped edit so the undo stack survives.
  if (editor.hasTextFocus()) return;
  const model = editor.getModel();
  editor.executeEdits('external', [{ range: model.getFullModelRange(), text: v || '' }]);
  editor.pushUndoStop();
});
watch(() => props.language, (l) => {
  if (editor) monaco.editor.setModelLanguage(editor.getModel(), l);
  disposeLsp();
  initLsp();
});
watch(appTheme, () => monaco.editor.setTheme(editorTheme()));
watch(editorThemePref, () => monaco.editor.setTheme(editorTheme()));
watch(editorFontFamily, (f) => editor?.updateOptions({ fontFamily: f || undefined }));
watch(fontSize, (px) => editor?.updateOptions({ fontSize: px }));

onBeforeUnmount(() => {
  if (typeof document !== 'undefined') document.removeEventListener('visibilitychange', onVisibility);
  clearTimeout(pasteFlashTimer);
  pasteDisposable?.dispose();
  disposeLsp();
  editor?.dispose();
});

const showLspBtn = lspCapable() && !props.readOnly;
const btnCls =
  'px-1.5 py-0.5 rounded bg-white/85 dark:bg-slate-800/85 border border-slate-300 dark:border-slate-600 ' +
  'text-slate-600 dark:text-slate-300 hover:bg-white dark:hover:bg-slate-700 shadow-sm leading-none';

function download() {
  const ext = props.language === 'c' ? 'c' : props.language === 'cpp' ? 'cpp' : 'txt';
  const blob = new Blob([editor?.getValue() ?? props.modelValue], { type: 'text/plain' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  // <name>_yyyyMMddHHmmss.<ext> in the browser's local time: every download gets a distinct, sortable name
  const d = new Date();
  const pad = (n) => String(n).padStart(2, '0');
  const stamp = `${d.getFullYear()}${pad(d.getMonth() + 1)}${pad(d.getDate())}${pad(d.getHours())}${pad(d.getMinutes())}${pad(d.getSeconds())}`;
  a.download = `${props.filename}_${stamp}.${ext}`;
  a.click();
  URL.revokeObjectURL(url);
}
</script>

<template>
  <div class="relative h-full w-full">
    <div ref="el" class="h-full w-full"></div>
    <div v-if="pasteBlockedFlash"
         class="absolute top-1 left-4 z-10 text-[11px] font-mono px-2 py-1 rounded bg-rose-600 text-white shadow-sm">
      {{ tr('Paste is switched off for this problem') }}
    </div>
    <div class="absolute top-1 right-4 z-10 flex items-center gap-1 text-[11px] font-mono transition-opacity
                rounded-md px-1 py-0.5 bg-white/85 dark:bg-slate-900/85 opacity-70 hover:opacity-100 focus-within:opacity-100"
         :class="{ '!opacity-90': coarse }">
      <button type="button" :class="btnCls" :title="tr('Decrease font size (Ctrl -)')" @click="applyFont(fontSize - 1)">A&minus;</button>
      <span class="text-slate-500 dark:text-slate-400 tabular-nums w-4 text-center">{{ fontSize }}</span>
      <button type="button" :class="btnCls" :title="tr('Increase font size (Ctrl +)')" @click="applyFont(fontSize + 1)">A+</button>
      <button v-if="showLspBtn && serverLsp" type="button" :class="btnCls"
              :title="!lspEnabled ? tr('C/C++ IntelliSense off — click to enable')
                : lspState === 'busy' ? tr('IntelliSense is full right now — using basic completion, retrying automatically. Click to disable.')
                : lspState === 'elsewhere' ? tr('IntelliSense moved to another editor of yours — using basic completion here. Click to disable.')
                : lspState === 'idle' ? tr('IntelliSense paused while you were away — it reconnects when you type. Click to disable.')
                : tr('C/C++ IntelliSense on — click to disable')"
              @click="toggleLsp()">
        LSP&nbsp;{{ !lspEnabled ? tr('off') : lspState === 'on' || lspState === 'connecting' ? 'on' : lspState }}
      </button>
      <button type="button" :class="btnCls" :title="tr('Download as a file')" @click="download()">&#8681;</button>
    </div>
  </div>
</template>
