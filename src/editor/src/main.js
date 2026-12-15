import { Editor, Node, mergeAttributes, getMarkRange } from '@tiptap/core'
import StarterKit from '@tiptap/starter-kit'
import Underline from '@tiptap/extension-underline'
import TextStyle from '@tiptap/extension-text-style'
import { Color } from '@tiptap/extension-color'
import Highlight from '@tiptap/extension-highlight'
import Table from '@tiptap/extension-table'
import TableRow from '@tiptap/extension-table-row'
import TableCell from '@tiptap/extension-table-cell'
import TableHeader from '@tiptap/extension-table-header'
import ListItem from '@tiptap/extension-list-item'
import Link from '@tiptap/extension-link'
import TextAlign from '@tiptap/extension-text-align'
import Subscript from '@tiptap/extension-subscript'
import Superscript from '@tiptap/extension-superscript'
import CodeBlockLowlight from '@tiptap/extension-code-block-lowlight'
import { lowlight, LANGUAGES, DEFAULT_LANGUAGE } from './languages.js'
import { DOMParser as PMDOMParser, DOMSerializer, Fragment, Slice } from '@tiptap/pm/model'
import { TextSelection, EditorState, Plugin, PluginKey } from '@tiptap/pm/state'
import { Decoration, DecorationSet } from '@tiptap/pm/view'
import { detectLanguage, FORMAL_LANGUAGES, guessLanguage, translateHtml } from './translator/client.js'

// UI text from the app (Strings\<language>\Editor.resw), set before this script runs; a missing key shows itself.
const STRINGS = window.ttmStrings ?? {}
const t = (key, ...args) => (STRINGS[key] ?? key).replace(/\{(\d+)\}/g, (m, i) => String(args[i] ?? m))
// key_One for 1, key_Other otherwise, with the count as {0}.
const tp = (key, n, ...args) => t(key + (n === 1 ? '_One' : '_Other'), n, ...args)

// Allow any block (incl. headings) inside a list item so heading + list can coexist.
const RichListItem = ListItem.extend({ content: 'block+' })

// Map a character index within an element's text to a (textNode, offset) DOM position, so a
// Range can be built for measuring where a wrapped code line breaks. Returns null past the end.
function charToDomPos(root, target) {
    const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT)
    let node, seen = 0
    while ((node = walker.nextNode())) {
        const len = node.nodeValue.length
        if (seen + len >= target) return { node, offset: target - seen }
        seen += len
    }
    return null
}

// How many wrapped visual rows the character range [start, end) occupies inside `code`: distinct
// rect tops = distinct rows; a collapsed range (an empty line) counts as one.
function visualRows(code, start, end) {
    const a = charToDomPos(code, start)
    const b = charToDomPos(code, end)
    if (!a || !b) return 1
    const range = document.createRange()
    range.setStart(a.node, a.offset)
    range.setEnd(b.node, b.offset)
    const tops = new Set()
    for (const r of range.getClientRects()) tops.add(Math.round(r.top))
    return tops.size || 1
}

// One indent step for the code block's auto-indent (Enter after an opener, dedent on a closer).
const INDENT_UNIT = '    '

// The current line up to the cursor inside a code block, plus that line's leading indentation.
function codeLineContext($from) {
    const before = $from.parent.textContent.slice(0, $from.parentOffset)
    const line = before.slice(before.lastIndexOf('\n') + 1)
    const indent = (line.match(/^[ \t]*/) || [''])[0]
    return { line, indent }
}

// Net bracket balance of a line (openers +1, closers -1). A blunt structural signal — brackets
// inside strings/comments can fool it, which is acceptable for an auto-indenter.
function bracketDelta(s) {
    let d = 0
    for (const ch of s) {
        if (ch === '(' || ch === '[' || ch === '{') d++
        else if (ch === ')' || ch === ']' || ch === '}') d--
    }
    return d
}

// Re-indent pasted multi-line text for a code block. Each line is indented by the running bracket
// depth (relative to `baseIndent`); a line that *starts* with a closer dedents one step; a line
// following a backtick line-continuation is indented one extra until the run of continuations ends.
// The first line is left as typed — it continues wherever the cursor sits. `depth`/`cont` seed the
// state from the line the cursor is on. Structure-only: it does not understand string contents.
function reindentPaste(text, baseIndent, depth, cont) {
    const lines = text.replace(/\r\n?/g, '\n').split('\n')
    // Base indentation as a level count so the paste can dedent BELOW where the cursor sits — e.g. a
    // "}" that closes a block opened before the paste returns to column 0, instead of being pinned to
    // the cursor's indent. `depth` is relative and may go negative; only the final indent is clamped.
    const baseLevel = Math.floor(baseIndent.replace(/\t/g, INDENT_UNIT).length / INDENT_UNIT.length)
    const out = []
    for (let i = 0; i < lines.length; i++) {
        const trimmed = lines[i].replace(/^[ \t]+/, '')
        if (i === 0) {
            out.push(trimmed)
        } else if (trimmed === '') {
            out.push('')
        } else {
            let lvl = /^[)}\]]/.test(trimmed) ? depth - 1 : depth
            if (cont) lvl += 1
            out.push(INDENT_UNIT.repeat(Math.max(0, baseLevel + lvl)) + trimmed)
        }
        if (trimmed !== '') {
            depth += bracketDelta(trimmed)   // may go negative: the paste can close out of the base
            cont = /`[ \t]*$/.test(trimmed)
        }
    }
    return out.join('\n')
}

// Code block with an optional line-number gutter. The `lineNumbers` attribute lets one node
// serve both the plain "Preformat" style (off) and the "Code block" (on). The gutter is a
// contenteditable=false sibling drawn by a nodeView; it is never part of the stored HTML.
const LineNumberCodeBlock = CodeBlockLowlight.extend({
    addAttributes() {
        return {
            ...this.parent?.(),
            lineNumbers: {
                default: false,
                parseHTML: el => el.getAttribute('data-line-numbers') === 'true',
                renderHTML: attrs => (attrs.lineNumbers ? { 'data-line-numbers': 'true' } : {}),
            },
        }
    },
    // Same as the base, but omit the class for the default language: a block left at the default
    // serializes with no `language-` class (so older class-less templates aren't rewritten, and a
    // class-less block round-trips back to the default). Explicit choices still get their class.
    renderHTML({ node, HTMLAttributes }) {
        const lang = node.attrs.language
        const cls = lang && lang !== this.options.defaultLanguage ? this.options.languageClassPrefix + lang : null
        return ['pre', mergeAttributes(this.options.HTMLAttributes, HTMLAttributes), ['code', { class: cls }, 0]]
    },
    addNodeView() {
        return ({ node, editor, getPos }) => {
            const pre = document.createElement('pre')
            const gutter = document.createElement('span')
            gutter.className = 'code-gutter'
            gutter.contentEditable = 'false'
            const code = document.createElement('code')
            pre.appendChild(gutter)
            pre.appendChild(code)

            // Per-block language picker in the top-right corner (code blocks only). Setting it stamps
            // the node's `language` attribute, which drives the lowlight highlighting decorations.
            const langSelect = document.createElement('select')
            langSelect.className = 'code-lang'
            langSelect.contentEditable = 'false'
            langSelect.title = t('CodeLanguage')
            for (const { value, label } of LANGUAGES) {
                const opt = document.createElement('option')
                opt.value = value
                opt.textContent = label
                langSelect.appendChild(opt)
            }
            langSelect.addEventListener('mousedown', (e) => e.stopPropagation())
            langSelect.addEventListener('change', () => {
                if (langSelect.disabled || typeof getPos !== 'function') return
                const pos = getPos()
                if (pos == null) return
                editor.view.dispatch(editor.state.tr.setNodeAttribute(pos, 'language', langSelect.value))
                editor.view.focus()
            })
            pre.appendChild(langSelect)

            let on = !!node.attrs.lineNumbers

            // Plain numbering (one per source line), set synchronously from the node's text so numbers
            // never flash empty — this shows before layout is measured or when a frame can't run yet.
            // (Reads the node, not the DOM, because contentDOM isn't populated yet at nodeview build.)
            const setNumbers = (n) => {
                const count = (n.textContent.match(/\n/g) || []).length + 1
                let out = ''
                for (let i = 1; i <= count; i++) out += (i > 1 ? '\n' : '') + i
                if (gutter.textContent !== out) gutter.textContent = out
            }

            // Refine the gutter so each number sits on the first of its line's (wrapped) rows: after
            // the number, emit one blank gutter line per extra row. Measures rendered layout, so it
            // runs after a frame and re-runs whenever the code reflows (edits, editor resize).
            const rebuild = () => {
                if (!on) return
                const lines = code.textContent.split('\n')
                let out = '', pos = 0
                for (let i = 0; i < lines.length; i++) {
                    out += (i > 0 ? '\n' : '') + (i + 1)
                    out += '\n'.repeat(visualRows(code, pos, pos + lines[i].length) - 1)
                    pos += lines[i].length + 1  // + the '\n' separator
                }
                if (gutter.textContent !== out) gutter.textContent = out
            }

            let frame = 0
            const schedule = () => {
                if (!frame) frame = requestAnimationFrame(() => { frame = 0; rebuild() })
            }

            const sync = (n) => {
                on = !!n.attrs.lineNumbers
                pre.classList.toggle('with-line-numbers', on)
                // The language picker belongs to real code blocks, not the plain Preformat variant.
                langSelect.hidden = !on
                pre.classList.toggle('has-lang', on)
                langSelect.disabled = !editor.isEditable   // no changing it while read-only (save off)
                const lang = n.attrs.language || DEFAULT_LANGUAGE
                if (langSelect.value !== lang) langSelect.value = lang
                if (on) { setNumbers(n); schedule() }
                else gutter.textContent = ''
            }

            const observer = new ResizeObserver(schedule)
            observer.observe(code)
            sync(node)

            return {
                dom: pre,
                contentDOM: code,
                // The gutter is ours and is repainted outside ProseMirror's update cycle (on a frame).
                // Without this, PM would treat each gutter edit as an unexpected DOM change and redraw
                // the node — which repaints the gutter again, looping. Only mutations inside the
                // editable code are PM's to reconcile.
                ignoreMutation: (mutation) => mutation.type !== 'selection' && !code.contains(mutation.target),
                update: (updated) => {
                    if (updated.type.name !== node.type.name) return false
                    sync(updated)
                    return true
                },
                destroy: () => {
                    observer.disconnect()
                    if (frame) cancelAnimationFrame(frame)
                },
            }
        }
    },
    // Jira parity: the built-in ArrowDown exits a code block when it's the last node; add the
    // same for Right arrow pressed at the very end of the block.
    addKeyboardShortcuts() {
        const parent = this.parent?.() || {}
        return {
            ...parent,
            // Auto-indent: Enter carries the current line's indentation, and adds one step when the
            // line ends with an opener ( [ { or a backtick. If the cursor sits between a bracket pair,
            // the closer drops to its own line. Nesting works to any depth. The base's triple-Enter
            // exit runs first so it still works.
            Enter: (props) => {
                if (parent.Enter && parent.Enter(props)) return true
                const { editor } = props
                const { $from, empty } = editor.state.selection
                if (!empty || $from.parent.type !== this.type) return false
                const { line, indent } = codeLineContext($from)
                const opener = line.replace(/[ \t]+$/, '').slice(-1)
                const opens = opener !== '' && '([{`'.includes(opener)
                const newIndent = indent + (opens ? INDENT_UNIT : '')
                const closer = { '(': ')', '[': ']', '{': '}' }[opener]
                const nextChar = $from.parent.textContent.slice($from.parentOffset, $from.parentOffset + 1)
                const expand = opens && closer && nextChar === closer
                return editor.commands.command(({ tr }) => {
                    const pos = $from.pos
                    if (expand) {
                        tr.insertText('\n' + newIndent + '\n' + indent, pos)
                        tr.setSelection(TextSelection.create(tr.doc, pos + 1 + newIndent.length))
                    } else {
                        const ins = '\n' + newIndent
                        tr.insertText(ins, pos)
                        tr.setSelection(TextSelection.create(tr.doc, pos + ins.length))
                    }
                    return true
                })
            },
            ArrowRight: ({ editor }) => {
                const { $from, empty } = editor.state.selection
                if (!empty || $from.parent.type !== this.type) return false
                if ($from.parentOffset !== $from.parent.content.size) return false   // not at block end
                const after = $from.after()
                if (after === undefined || editor.state.doc.nodeAt(after)) return false
                return editor.commands.exitCode()
            },
        }
    },
    // Keep hyphenated tokens (e.g. PowerShell `-Recurse`) whole when a line wraps. The browser
    // offers a break *after* a hyphen, so ` -Recurse` can wrap with the "-" stranded on the line
    // above. We wrap each such hyphen in a decoration whose CSS ::after adds a zero-width word
    // joiner, which cancels that break so wrapping falls on the preceding space instead. It's a
    // decoration, so the stored text and anything copied out stay exactly as typed. A genuinely
    // over-long token still gets an emergency mid-token break from overflow-wrap.
    addProseMirrorPlugins() {
        const type = this.type
        const key = new PluginKey('codeHyphenGlue')
        const build = (doc) => {
            const decos = []
            doc.descendants((node, pos) => {
                if (node.type !== type) return true
                const text = node.textContent
                const start = pos + 1
                for (let i = 0; i < text.length - 1; i++) {
                    // a hyphen glued to the following non-space character
                    if (text.charCodeAt(i) === 45 && !/\s/.test(text[i + 1])) {
                        decos.push(Decoration.inline(start + i, start + i + 1, { class: 'nb-glue' }))
                    }
                }
                return false
            })
            return DecorationSet.create(doc, decos)
        }
        return [
            ...(this.parent?.() || []),
            new Plugin({
                key,
                state: {
                    init: (_, { doc }) => build(doc),
                    apply: (tr, old) => (tr.docChanged ? build(tr.doc) : old),
                },
                props: {
                    decorations(state) { return key.getState(state) },
                    // Auto-dedent: typing a closer ) ] } on a line that is only indentation removes
                    // one indent step first, so the closer lines up under its opener.
                    handleTextInput(view, from, to, text) {
                        if (text !== ')' && text !== ']' && text !== '}') return false
                        const { $from } = view.state.selection
                        if ($from.parent.type !== type) return false
                        const { line } = codeLineContext($from)
                        if (!line.length || !/^[ \t]+$/.test(line)) return false
                        const dedent = line.endsWith('\t') ? 1 : Math.min(INDENT_UNIT.length, line.length)
                        if (dedent <= 0) return false
                        view.dispatch(view.state.tr.insertText(text, from - dedent, to))
                        return true
                    },
                    // Auto-indent a multi-line paste to the current context (Ctrl+V). Single-line
                    // pastes keep the default behavior. The base VS Code paste handler already bails
                    // out inside a code block, so this runs.
                    handlePaste(view, event) {
                        const { $from } = view.state.selection
                        if ($from.parent.type !== type) return false
                        const text = event.clipboardData && event.clipboardData.getData('text/plain')
                        if (!text || text.indexOf('\n') === -1) return false   // single line: default
                        const { line, indent: baseIndent } = codeLineContext($from)
                        const trimmed = line.replace(/[ \t]+$/, '')
                        const last = trimmed.slice(-1)
                        const seedDepth = last !== '' && '([{'.includes(last) ? 1 : 0
                        const seedCont = /`$/.test(trimmed)
                        const out = reindentPaste(text, baseIndent, seedDepth, seedCont)
                        view.dispatch(view.state.tr.insertText(out).scrollIntoView())
                        return true
                    },
                },
            }),
        ]
    },
})

// Jira-style callout panel (info / note / success / warning / error). Serialized as
// <div class="ttm-panel ak-editor-panel" data-panel-type="TYPE"> so Atlassian's editor
// reconstructs it on paste — its panel node parses div[data-panel-type]. The colored
// background and leading icon are CSS-only, never part of the stored/pasted HTML.
const PANEL_TYPES = ['info', 'note', 'success', 'warning', 'error']
const Panel = Node.create({
    name: 'panel',
    group: 'block',
    content: 'block+',
    defining: true,
    addAttributes() {
        return {
            panelType: {
                default: 'info',
                parseHTML: el => {
                    const t = el.getAttribute('data-panel-type')
                    return PANEL_TYPES.includes(t) ? t : 'info'
                },
                renderHTML: attrs => ({ 'data-panel-type': attrs.panelType }),
            },
        }
    },
    parseHTML() { return [{ tag: 'div[data-panel-type]' }] },
    renderHTML({ HTMLAttributes }) {
        return ['div', mergeAttributes(HTMLAttributes, { class: 'ttm-panel ak-editor-panel' }), 0]
    },
    addCommands() {
        return {
            // Wrap the current block(s) in a panel, or unwrap/retype an existing one.
            togglePanel: (panelType) => ({ commands, editor }) => {
                if (editor.isActive('panel', { panelType })) return commands.lift('panel')
                if (editor.isActive('panel')) return commands.updateAttributes('panel', { panelType })
                return commands.wrapIn('panel', { panelType })
            },
        }
    },
    // Keyboard parity with Jira panels (and our code block): let the caret escape the panel.
    addKeyboardShortcuts() {
        // At the end of the panel's last block: drop a paragraph after the panel and go there,
        // but only when nothing already follows (otherwise let the arrow move into it).
        const escapeAtEnd = () => {
            const { state } = this.editor
            const { $from, empty } = state.selection
            if (!empty) return false
            let d = $from.depth
            while (d > 0 && $from.node(d).type !== this.type) d--
            if (d === 0) return false
            const panel = $from.node(d)
            const atEnd = $from.index(d) === panel.childCount - 1 &&
                          $from.parentOffset === $from.parent.content.size
            if (!atEnd) return false
            const after = $from.after(d)
            if (state.doc.nodeAt(after)) return false
            return this.editor.chain()
                .insertContentAt(after, { type: 'paragraph' })
                .setTextSelection(after + 1)
                .focus()
                .run()
        }
        return {
            ArrowDown: escapeAtEnd,
            ArrowRight: escapeAtEnd,
            // A brand-new panel is a single empty paragraph; the default Enter would lift it out
            // and delete the panel. Add a line instead. With >1 line the default already matches
            // Jira (a 2nd Enter on a trailing empty line lifts it out of the panel).
            Enter: () => {
                const { $from, empty } = this.editor.state.selection
                if (!empty) return false
                const parent = $from.node(-1)
                if (parent && parent.type === this.type &&
                    parent.childCount === 1 && $from.parent.content.size === 0) {
                    return this.editor.commands.splitBlock()
                }
                return false
            },
        }
    },
})

// Remove hard-break (<br>) nodes at the start/end of a text block's inline content.
function trimInlineBreaks(inline) {
    const nodes = []
    inline.forEach(n => nodes.push(n))
    while (nodes.length && nodes[nodes.length - 1].type.name === 'hardBreak') nodes.pop()
    while (nodes.length && nodes[0].type.name === 'hardBreak') nodes.shift()
    return Fragment.fromArray(nodes)
}

// Recursively clean a fragment:
//  - drop hard-break nodes that are SIBLINGS OF BLOCK nodes (junk that ProseMirror's
//    clipboard parser adds around a pasted block; these become empty <p><br></p> blocks),
//  - trim leading/trailing hard breaks inside each text block.
// A pure-inline fragment (no block siblings) keeps its hard breaks — they're real line breaks.
function stripBoundaryBreaks(fragment) {
    let hasBlock = false
    fragment.forEach(n => { if (n.isBlock) hasBlock = true })

    const out = []
    fragment.forEach(node => {
        if (node.type.name === 'hardBreak') {
            if (!hasBlock) out.push(node) // legitimate inline line break
            // else: drop it (sibling-of-block junk break)
        } else if (node.isTextblock) {
            out.push(node.copy(trimInlineBreaks(node.content)))
        } else if (node.isBlock && node.content.childCount) {
            out.push(node.copy(stripBoundaryBreaks(node.content)))
        } else {
            out.push(node)
        }
    })
    return Fragment.fromArray(out)
}

// ---- Bridge to the WinUI host -------------------------------------------------
const host = window.chrome && window.chrome.webview ? window.chrome.webview : null
const post = (msg) => { try { host && host.postMessage(JSON.stringify(msg)) } catch (_) {} }

let suppressChange = false
// The template and tab shown ("<template id>/<tab id>"): a change reports it, so the host can drop one that arrives
// after a switch.
let tabKey = null
const debounce = (fn, ms) => {
    let t
    return (...a) => { clearTimeout(t); t = setTimeout(() => fn(...a), ms) }
}
const emitChange = debounce(() => {
    if (!suppressChange) post({ type: 'change', html: getCleanHtml(), key: tabKey })
}, 250)

// ---- Editor -------------------------------------------------------------------
const editor = new Editor({
    element: document.querySelector('#editor'),
    extensions: [
        StarterKit.configure({ heading: { levels: [1, 2, 3, 4, 5, 6] }, listItem: false, codeBlock: false }),
        RichListItem,
        LineNumberCodeBlock.configure({ lowlight, defaultLanguage: DEFAULT_LANGUAGE }),
        Underline,
        TextStyle,
        Color,
        Highlight.configure({ multicolor: true }),
        Table.configure({ resizable: true }),
        TableRow,
        TableHeader,
        TableCell,
        Link.configure({
            openOnClick: false,          // clicking a link in the editor edits it, never navigates
            autolink: true,
            linkOnPaste: true,
            HTMLAttributes: { rel: 'noopener noreferrer nofollow', target: '_blank' },
        }),
        TextAlign.configure({ types: ['heading', 'paragraph'] }),
        Subscript,
        Superscript,
        Panel,
    ],
    content: '',
    editorProps: {
        // Enable the browser spell checker so WebView2's context menu offers suggestions.
        attributes: { spellcheck: 'true', role: 'textbox', 'aria-multiline': 'true', 'aria-label': t('TemplateText') },
        handleDOMEvents: {
            // Right-click should place the caret under the pointer so the spell-check menu targets
            // the word you clicked. Chromium doesn't move the caret mid-word on right-click inside
            // ProseMirror, so suggestions only showed when clicking a word edge. Keep an existing
            // selection if the click is inside it (so Copy/Cut still act on the selection).
            contextmenu(view, event) {
                const at = view.posAtCoords({ left: event.clientX, top: event.clientY })
                if (!at) return false
                const { from, to } = view.state.selection
                if (from !== to && at.pos > from && at.pos < to) return false
                view.dispatch(view.state.tr.setSelection(TextSelection.near(view.state.doc.resolve(at.pos))))
                return false
            },
            // Show where a link goes and how to follow it (a plain click only moves the caret).
            // Set on the live DOM node only, so it never leaks into the serialized/pasted HTML.
            mouseover(view, event) {
                const a = event.target && event.target.closest ? event.target.closest('a[href]') : null
                if (a) {
                    const tip = 'Ctrl+click to open: ' + a.getAttribute('href')
                    if (a.title !== tip) a.title = tip
                }
                return false
            },
        },
        // Clean pasted HTML from EXTERNAL sources (stray <br> runs before a block close).
        transformPastedHTML(html) {
            return html
                // The leading \s* stays outside the group: inside it, "<br> <br> <br>…" backtracked exponentially.
                .replace(/\s*(?:<br\s*\/?>\s*)+(<\/(?:p|h[1-6]|li|div)>)/gi, '$1')
                .replace(/(?:<br\s*\/?>\s*){2,}/gi, '<br>')
        },
        // Clean pasted content at the NODE level — this also covers editor→editor paste, which
        // uses ProseMirror's internal slice (not the HTML), so transformPastedHTML can't reach it.
        transformPasted(slice) {
            return new Slice(stripBoundaryBreaks(slice.content), slice.openStart, slice.openEnd)
        },
        // Ctrl/Cmd-click a link opens it in the system browser; a plain click keeps editing it.
        // The host launches the URL (see Editor_WebMessageReceived), never the WebView itself.
        handleClick(view, pos, event) {
            if (event.ctrlKey || event.metaKey) {
                const a = event.target && event.target.closest ? event.target.closest('a[href]') : null
                if (a) {
                    event.preventDefault()
                    post({ type: 'openLink', href: a.getAttribute('href') })
                    return true
                }
            }
            return false
        },
    },
    onCreate() { refreshToolbar(); post({ type: 'ready' }) },
    onUpdate() { emitChange() },
    // Fires on every transaction — including stored-mark changes (e.g. toggling superscript with
    // no selection), which onUpdate/onSelectionUpdate miss — so the toolbar tracks pending marks.
    onTransaction() { refreshToolbar() },
})

// ---- Public API called from C# ------------------------------------------------
// Strip junk hard breaks: runs of <br> and a trailing <br> right before a block closes.
// Keeps intentional single mid-line breaks.
function normalizeBreaks(html) {
    return (html || '<p></p>')
        .replace(/(?:<br\s*\/?>\s*)+(<\/(?:p|h[1-6]|li|div|td|th)>)/gi, '$1')
        .replace(/(?:<br\s*\/?>\s*){2,}/gi, '<br>')
}

// Inline formatting tags whose boundary whitespace should live OUTSIDE the tag.
const INLINE_MARK_SEL = 'strong,b,em,i,u,s,del,code,mark,span,a,sub,sup'

function firstTextNode(el) {
    const w = document.createTreeWalker(el, NodeFilter.SHOW_TEXT)
    return w.nextNode()
}
function lastTextNode(el) {
    const w = document.createTreeWalker(el, NodeFilter.SHOW_TEXT)
    let last = null, n
    while ((n = w.nextNode())) last = n
    return last
}

// Move leading/trailing whitespace OUT of an inline mark (one pass over `root`).
// e.g. "<strong>bold </strong>" -> "<strong>bold</strong> ". Markdown/RTF/HTML all
// require the character next to a mark boundary to be non-whitespace to render.
function hoistBoundaryWhitespaceOnce(root) {
    let changed = false
    root.querySelectorAll(INLINE_MARK_SEL).forEach(el => {
        if (!el.parentNode) return

        const ft = firstTextNode(el)
        if (ft) {
            const m = /^[ \t\r\n]+/.exec(ft.data)
            if (m) {
                ft.data = ft.data.slice(m[0].length)
                el.parentNode.insertBefore(document.createTextNode(m[0]), el)
                changed = true
            }
        }

        const lt = lastTextNode(el)
        if (lt) {
            const m = /[ \t\r\n]+$/.exec(lt.data)
            if (m) {
                lt.data = lt.data.slice(0, lt.data.length - m[0].length)
                el.parentNode.insertBefore(document.createTextNode(m[0]), el.nextSibling)
                changed = true
            }
        }

        // A mark left holding only whitespace collapses away, unless it carries a real
        // void child (<br>/<img>).
        if (el.textContent === '' && !el.querySelector('br,img')) {
            el.remove()
            changed = true
        }
    })
    return changed
}

// Normalize the OUTPUT html only (operates on a detached template, never the live editor
// doc) so mark boundaries are clean without ever disturbing typing or the caret. Loops a
// few times so whitespace cascades out of nested marks.
function normalizeMarkBoundaries(html) {
    const tpl = document.createElement('template')
    tpl.innerHTML = html
    let i = 0
    while (i++ < 6 && hoistBoundaryWhitespaceOnce(tpl.content)) { /* until stable */ }
    return tpl.innerHTML
}

function getCleanHtml() { return normalizeMarkBoundaries(editor.getHTML()) }

// Each tab of the template shown keeps its own undo history while switching between them; another template starts
// them afresh. A tab whose text changed meanwhile (a sync) starts afresh too.
const tabStates = new Map()
const templateOf = (key) => key == null ? null : key.slice(0, key.indexOf('/'))

window.editorApi = {
    setContent(html, key = null) {
        if (tabKey != null && key != null && templateOf(tabKey) === templateOf(key)) tabStates.set(tabKey, { state: editor.state, html: getCleanHtml() })
        else tabStates.clear()
        tabKey = key
        suppressChange = true
        const saved = key != null ? tabStates.get(key) : null
        if (saved && saved.html === html) {
            editor.view.updateState(saved.state)
        } else {
            editor.commands.setContent(normalizeBreaks(html), false)
            // Recreating the state re-inits the history plugin (empty undo/redo), so "back" can't cross into the
            // previously loaded template or tab.
            editor.view.updateState(EditorState.create({
                doc: editor.state.doc,
                plugins: editor.state.plugins,
            }))
        }
        suppressChange = false
    },
    getContent() { return getCleanHtml() },
    focus() { editor.commands.focus() },
    setTheme(dark) { document.body.classList.toggle('dark', !!dark) },
    setEditable(on) {
        editor.setEditable(!!on)
        // Read-only (save-off sync): setEditable(false) already blocks typing/paste; the class hides
        // the toolbar so its buttons can't edit either, while the text stays selectable for copying.
        document.body.classList.toggle('readonly', !on)
        // The per-block language pickers are node-view <select>s outside the editable content, so
        // setEditable doesn't reach them — disable them here (and new blocks read isEditable in sync).
        document.querySelectorAll('.code-lang').forEach(s => { s.disabled = !on })
    },
    translateHtml,
}

// ---- Toolbar ------------------------------------------------------------------
const toolbar = document.querySelector('#toolbar')
toolbar.setAttribute('aria-label', t('ToolbarName'))
const run = (fn) => { fn(editor.chain().focus()).run() }

// Clean inline SVG icons (feather-style, stroke = currentColor so they follow the theme).
const svg = (inner, extra = '') =>
    `<svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" ${extra}>${inner}</svg>`
const ICONS = {
    undo: svg('<polyline points="1 4 1 10 7 10"/><path d="M3.51 15a9 9 0 1 0 2.13-9.36L1 10"/>'),
    redo: svg('<polyline points="23 4 23 10 17 10"/><path d="M20.49 15a9 9 0 1 1-2.12-9.36L23 10"/>'),
    bullet: svg('<line x1="9" y1="6" x2="20" y2="6"/><line x1="9" y1="12" x2="20" y2="12"/><line x1="9" y1="18" x2="20" y2="18"/><line x1="4" y1="6" x2="4.01" y2="6"/><line x1="4" y1="12" x2="4.01" y2="12"/><line x1="4" y1="18" x2="4.01" y2="18"/>'),
    ordered: '<svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><line x1="10" y1="6" x2="20" y2="6"/><line x1="10" y1="12" x2="20" y2="12"/><line x1="10" y1="18" x2="20" y2="18"/><text x="1.5" y="8" font-size="7" fill="currentColor" stroke="none" font-family="sans-serif">1</text><text x="1.5" y="14" font-size="7" fill="currentColor" stroke="none" font-family="sans-serif">2</text><text x="1.5" y="20" font-size="7" fill="currentColor" stroke="none" font-family="sans-serif">3</text></svg>',
    textColor: '<svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M6 17 11 6 16 17"/><line x1="7.5" y1="13" x2="14.5" y2="13"/><rect x="4" y="19.5" width="14" height="2.6" rx="1" fill="currentColor" stroke="none"/></svg>',
    highlight: svg('<path d="M12 20h9"/><path d="M16.5 3.5a2.12 2.12 0 0 1 3 3L7 19l-4 1 1-4Z"/>'),
    table: svg('<rect x="3" y="3" width="18" height="18" rx="1"/><line x1="3" y1="9" x2="21" y2="9"/><line x1="3" y1="15" x2="21" y2="15"/><line x1="9" y1="3" x2="9" y2="21"/><line x1="15" y1="3" x2="15" y2="21"/>'),
    link: svg('<path d="M10 13a5 5 0 0 0 7.54.54l3-3a5 5 0 0 0-7.07-7.07l-1.72 1.71"/><path d="M14 11a5 5 0 0 0-7.54-.54l-3 3a5 5 0 0 0 7.07 7.07l1.71-1.71"/>'),
    code: svg('<polyline points="16 18 22 12 16 6"/><polyline points="8 6 2 12 8 18"/>'),
    hr: svg('<line x1="3" y1="12" x2="21" y2="12"/>'),
    clear: svg('<path d="M4 7V5h14v2"/><line x1="10" y1="5" x2="7" y2="19"/><line x1="6" y1="19" x2="12" y2="19"/><line x1="15" y1="13" x2="21" y2="19"/><line x1="21" y1="13" x2="15" y2="19"/>'),
    alignLeft: svg('<line x1="3" y1="6" x2="21" y2="6"/><line x1="3" y1="12" x2="15" y2="12"/><line x1="3" y1="18" x2="18" y2="18"/>'),
    alignCenter: svg('<line x1="3" y1="6" x2="21" y2="6"/><line x1="6" y1="12" x2="18" y2="12"/><line x1="4" y1="18" x2="20" y2="18"/>'),
    alignRight: svg('<line x1="3" y1="6" x2="21" y2="6"/><line x1="9" y1="12" x2="21" y2="12"/><line x1="6" y1="18" x2="21" y2="18"/>'),
    alignJustify: svg('<line x1="3" y1="6" x2="21" y2="6"/><line x1="3" y1="12" x2="21" y2="12"/><line x1="3" y1="18" x2="21" y2="18"/>'),
    codeBlock: svg('<rect x="2" y="4" width="20" height="16" rx="2"/><polyline points="8 10 6 12 8 14"/><polyline points="16 10 18 12 16 14"/><line x1="13" y1="9" x2="11" y2="15"/>'),
    symbol: svg('<circle cx="12" cy="12" r="10"/><path d="M8 14s1.5 2 4 2 4-2 4-2"/><line x1="9" y1="9" x2="9.01" y2="9"/><line x1="15" y1="9" x2="15.01" y2="9"/>'),
    // Phosphor "translate" (regular weight, MIT); filled, on its own 256 grid.
    translate: `<svg viewBox="0 0 256 256" width="18" height="18" fill="currentColor"><path d="M247.15,212.42l-56-112a8,8,0,0,0-14.31,0l-21.71,43.43A88,88,0,0,1,108,126.93,103.65,103.65,0,0,0,135.69,64H160a8,8,0,0,0,0-16H104V32a8,8,0,0,0-16,0V48H32a8,8,0,0,0,0,16h87.63A87.76,87.76,0,0,1,96,116.35a87.74,87.74,0,0,1-19-31,8,8,0,1,0-15.08,5.34A103.63,103.63,0,0,0,84,127a87.55,87.55,0,0,1-52,17,8,8,0,0,0,0,16,103.46,103.46,0,0,0,64-22.08,104.18,104.18,0,0,0,51.44,21.31l-26.6,53.19a8,8,0,0,0,14.31,7.16L148.94,192h70.11l13.79,27.58A8,8,0,0,0,240,224a8,8,0,0,0,7.15-11.58ZM156.94,176,184,121.89,211.05,176Z"/></svg>`,
    // Feather "tool", mirrored: the handle runs to the bottom right.
    wrench: svg('<path transform="matrix(-1 0 0 1 24 0)" d="M14.7 6.3a1 1 0 0 0 0 1.4l1.6 1.6a1 1 0 0 0 1.4 0l3.77-3.77a6 6 0 0 1-7.94 7.94l-6.91 6.91a2.12 2.12 0 0 1-3-3l6.91-6.91a6 6 0 0 1 7.94-7.94l-3.76 3.76z"/>'),
    dateTime: svg('<rect x="3" y="4" width="18" height="18" rx="2"/><line x1="16" y1="2" x2="16" y2="6"/><line x1="8" y1="2" x2="8" y2="6"/><line x1="3" y1="10" x2="21" y2="10"/><polyline points="12 13 12 16 14 16"/>'),
    // Filled quote glyph (Material "format_quote"), vertically centered in the 24x24 box.
    quote: '<svg viewBox="0 0 24 24" width="18" height="18" fill="currentColor"><path d="M6 17h3l2-4V7H5v6h3zm8 0h3l2-4V7h-6v6h3z"/></svg>',
    // Callout panel: a box with a filled left rail (evokes the colored bar of a panel).
    panel: svg('<rect x="3" y="4" width="18" height="16" rx="2"/><rect x="3" y="4" width="4" height="16" rx="1" fill="currentColor" stroke="none"/><line x1="10" y1="9" x2="18" y2="9"/><line x1="10" y1="13" x2="18" y2="13"/>'),
}

function button(html, title, onClick, isActive) {
    const b = document.createElement('button')
    b.className = 'tb-btn'
    b.innerHTML = html
    b.title = title
    // Named by the tooltip: the content is an icon or a glyph (B, x2, ▾) that reads as nonsense.
    b.setAttribute('aria-label', title)
    b.onclick = (e) => { e.preventDefault(); onClick() }
    if (isActive) b._active = isActive
    return b
}

function sep() {
    const s = document.createElement('div')
    s.className = 'tb-sep'
    return s
}

const activeChecks = []
function refreshToolbar() {
    for (const { el, fn } of activeChecks) {
        const on = !!fn()
        el.classList.toggle('active', on)
        if (el.tagName === 'BUTTON') el.setAttribute('aria-pressed', String(on))
    }
}

// Popups: only one open at a time.
let openPopup = null
function closePopup() {
    if (!openPopup) return
    openPopup.classList.add('hidden')
    openPopup._button?.setAttribute('aria-expanded', 'false')
    openPopup = null
}
document.addEventListener('click', (e) => {
    if (openPopup && !openPopup.contains(e.target) && !e.target.closest('.tb-btn[data-pop]')) closePopup()
})
// Esc closes an open popup and gives the focus back to its button.
document.addEventListener('keydown', (e) => {
    if (e.key !== 'Escape' || !openPopup) return
    const btn = openPopup._button
    e.preventDefault()
    closePopup()
    btn?.focus()
})

// Ctrl+F, Ctrl+S and Ctrl+PgUp/PgDn (the language tabs) never reach the host's XAML accelerators while the WebView
// has focus, so forward them.
window.addEventListener('keydown', (e) => {
    if (!e.ctrlKey || e.altKey || e.shiftKey || e.metaKey) return
    const step = { PageUp: -1, PageDown: 1 }[e.key]
    const type = step ? 'switchTab' : { f: 'focusSearch', s: 'save' }[e.key.toLowerCase()]
    if (!type) return
    e.preventDefault()
    e.stopPropagation()
    post(step ? { type, step } : { type })
}, true)

// Show `pop` under `btn`, clamped to the viewport so a right-edge button (e.g. the symbol
// picker) doesn't push the popup off-screen. Under the button's own row: on a wrapped toolbar a fixed top would
// put the popup over its button.
function placePopup(pop, btn) {
    pop.classList.remove('hidden')
    pop.style.top = (btn.offsetTop + btn.offsetHeight + 4) + 'px'
    const rect = btn.getBoundingClientRect()
    const left = Math.max(6, Math.min(rect.left, window.innerWidth - pop.offsetWidth - 6))
    pop.style.left = left + 'px'
}

function popupButton(html, title, buildContent) {
    const b = button(html + '<span class="caret">▾</span>', title, () => {})
    b.dataset.pop = '1'
    b.setAttribute('aria-haspopup', 'true')
    b.setAttribute('aria-expanded', 'false')
    const pop = document.createElement('div')
    pop.className = 'popup hidden'
    buildContent(pop, () => closePopup())
    b.onclick = (e) => {
        e.preventDefault()
        const wasOpen = openPopup === pop
        closePopup()
        if (!wasOpen) {
            placePopup(pop, b)
            openPopup = pop
            pop._button = b
            b.setAttribute('aria-expanded', 'true')
        }
    }
    toolbar.appendChild(b)
    toolbar.appendChild(pop)
    return b
}

function addActive(el, fn) { activeChecks.push({ el, fn }); return el }

// Undo / redo
toolbar.appendChild(button(ICONS.undo, t('Undo'), () => run(c => c.undo())))
toolbar.appendChild(button(ICONS.redo, t('Redo'), () => run(c => c.redo())))
toolbar.appendChild(sep())

// Format (Normal + Heading 1..6 + Preformat) = 7 text styles + preformat. The button and the current style's
// entry show as active.
const isPreformat = () => editor.isActive('codeBlock', { lineNumbers: false })
addActive(popupButton('<span class="sx">H<sub>1</sub></span>', t('TextFormat'), (pop, close) => {
    const item = (label, onClick, isActive) => {
        const el = document.createElement('button')
        el.className = 'menu-item'
        el.textContent = label
        el.onclick = (e) => { e.preventDefault(); onClick(); close() }
        addActive(el, isActive)
        pop.appendChild(el)
    }
    const menuSep = () => { const d = document.createElement('div'); d.className = 'menu-sep'; pop.appendChild(d) }
    item(t('Normal'), () => run(c => c.setParagraph()), () => editor.isActive('paragraph'))
    menuSep()
    for (let lvl = 1; lvl <= 6; lvl++)
        item(t('Heading', lvl), () => run(c => c.toggleHeading({ level: lvl })), () => editor.isActive('heading', { level: lvl }))
    menuSep()
    item(t('Preformat'), () => run(c => c.toggleCodeBlock({ lineNumbers: false })), isPreformat)
}), () => editor.isActive('heading') || isPreformat())
toolbar.appendChild(sep())

// Inline styles
toolbar.appendChild(addActive(button('<b>B</b>', t('Bold'), () => run(c => c.toggleBold())), () => editor.isActive('bold')))
toolbar.appendChild(addActive(button('<i>I</i>', t('Italic'), () => run(c => c.toggleItalic())), () => editor.isActive('italic')))
toolbar.appendChild(addActive(button('<u>U</u>', t('Underline'), () => run(c => c.toggleUnderline())), () => editor.isActive('underline')))
toolbar.appendChild(addActive(button('<s>S</s>', t('Strikethrough'), () => run(c => c.toggleStrike())), () => editor.isActive('strike')))
toolbar.appendChild(addActive(button(ICONS.code, t('InlineCode'), () => run(c => c.toggleCode())), () => editor.isActive('code')))
toolbar.appendChild(addActive(button('<span class="sx">x<sup>2</sup></span>', t('Superscript'), () => run(c => c.toggleSuperscript())), () => editor.isActive('superscript')))
toolbar.appendChild(addActive(button('<span class="sx">x<sub>2</sub></span>', t('Subscript'), () => run(c => c.toggleSubscript())), () => editor.isActive('subscript')))
toolbar.appendChild(sep())

// Lists
toolbar.appendChild(addActive(button(ICONS.bullet, t('BulletList'), () => run(c => c.toggleBulletList())), () => editor.isActive('bulletList')))
toolbar.appendChild(addActive(button(ICONS.ordered, t('NumberedList'), () => run(c => c.toggleOrderedList())), () => editor.isActive('orderedList')))
toolbar.appendChild(sep())

// Colors
const TEXT_COLORS = [
    [t('ColorBlack'), '#000000'], [t('ColorDarkGray'), '#404040'], [t('ColorGray'), '#808080'], [t('ColorLightGray'), '#c8c8c8'], [t('ColorWhite'), '#ffffff'],
    [t('ColorDarkRed'), '#8b0000'], [t('ColorRed'), '#e81123'], [t('ColorOrange'), '#ff8c00'], [t('ColorAmber'), '#ffb900'], [t('ColorYellow'), '#fff100'],
    [t('ColorDarkGreen'), '#006400'], [t('ColorGreen'), '#107c10'], [t('ColorTeal'), '#00b294'], [t('ColorLime'), '#00cc6a'], [t('ColorCyan'), '#00b7c3'],
    [t('ColorDarkBlue'), '#00008b'], [t('ColorBlue'), '#0078d7'], [t('ColorLightBlue'), '#69b7eb'], [t('ColorPurple'), '#881798'], [t('ColorPink'), '#e3008c'],
]
const HIGHLIGHT_COLORS = [
    [t('HighlightYellow'), '#fff100'], [t('HighlightGreen'), '#00ff00'], [t('HighlightCyan'), '#00ffff'], [t('HighlightPink'), '#ff80ff'], [t('HighlightOrange'), '#ffb900'],
    [t('HighlightRed'), '#e81123'], [t('HighlightGray'), '#c0c0c0'], [t('HighlightBlack'), '#000000'], [t('HighlightBlue'), '#69b7eb'], [t('HighlightLime'), '#b6ff00'],
]

function colorPopup(colors, resetLabel, apply, reset) {
    return (pop, close) => {
        const grid = document.createElement('div')
        grid.className = 'swatches'
        for (const [name, hex] of colors) {
            const sw = document.createElement('button')
            sw.className = 'swatch'
            sw.style.background = hex
            sw.title = name
            sw.setAttribute('aria-label', name)
            sw.onclick = (e) => { e.preventDefault(); apply(hex); close() }
            grid.appendChild(sw)
        }
        pop.appendChild(grid)

        const resetBtn = document.createElement('button')
        resetBtn.className = 'popup-action'
        resetBtn.textContent = resetLabel
        resetBtn.onclick = (e) => { e.preventDefault(); reset(); close() }
        pop.appendChild(resetBtn)
    }
}

addActive(popupButton(ICONS.textColor, t('TextColor'), colorPopup(
    TEXT_COLORS, t('ColorAutomatic'),
    (hex) => run(c => c.setColor(hex)),
    () => run(c => c.unsetColor()),
)), () => !!editor.getAttributes('textStyle').color)
addActive(popupButton(ICONS.highlight, t('HighlightColor'), colorPopup(
    HIGHLIGHT_COLORS, t('HighlightNone'),
    (hex) => run(c => c.setHighlight({ color: hex })),
    () => run(c => c.unsetHighlight()),
)), () => editor.isActive('highlight'))
toolbar.appendChild(sep())

// Table: 8x8 hover grid + in-table actions
popupButton(ICONS.table, t('InsertTable'), (pop, close) => {
    const label = document.createElement('div')
    label.className = 'table-label'
    label.textContent = t('InsertTable')
    pop.appendChild(label)

    const N = 8
    const grid = document.createElement('div')
    grid.className = 'table-grid'
    const cells = []
    // The size picked so far; the arrow keys change it, the pointer sets it.
    let size = { r: 0, col: 0 }
    const show = (r, col) => {
        size = { r, col }
        for (let i = 0; i < cells.length; i++) {
            const cr = Math.floor(i / N), cc = i % N
            cells[i].classList.toggle('on', cr <= r && cc <= col)
        }
        label.textContent = t('TableSize', r + 1, col + 1)
    }
    const insert = (r, col) => {
        run(c => c.insertTable({ rows: r + 1, cols: col + 1, withHeaderRow: false }))
        close()
    }
    for (let r = 0; r < N; r++) {
        for (let col = 0; col < N; col++) {
            const cell = document.createElement('div')
            cell.className = 'table-cell'
            cell.onmouseenter = () => show(r, col)
            cell.onclick = (e) => { e.preventDefault(); insert(r, col) }
            cells.push(cell)
            grid.appendChild(cell)
        }
    }
    label.setAttribute('aria-live', 'polite')
    grid.tabIndex = 0
    grid.setAttribute('role', 'group')
    grid.setAttribute('aria-label', t('TableGrid'))
    grid.onfocus = () => show(size.r, size.col)
    grid.onkeydown = (e) => {
        const step = { ArrowRight: [0, 1], ArrowLeft: [0, -1], ArrowDown: [1, 0], ArrowUp: [-1, 0] }[e.key]
        if (step) {
            e.preventDefault()
            show(Math.min(N - 1, Math.max(0, size.r + step[0])), Math.min(N - 1, Math.max(0, size.col + step[1])))
        } else if (e.key === 'Enter' || e.key === ' ') {
            e.preventDefault()
            insert(size.r, size.col)
        }
    }
    pop.appendChild(grid)

    const actions = document.createElement('div')
    actions.className = 'table-actions'
    const act = (label, fn) => {
        const el = document.createElement('button')
        el.className = 'menu-item'
        el.textContent = label
        el.onclick = (e) => { e.preventDefault(); run(fn); close() }
        actions.appendChild(el)
    }
    act(t('AddRow'), c => c.addRowAfter())
    act(t('AddColumn'), c => c.addColumnAfter())
    act(t('DeleteRow'), c => c.deleteRow())
    act(t('DeleteColumn'), c => c.deleteColumn())
    act(t('DeleteTable'), c => c.deleteTable())
    pop.appendChild(actions)
})
toolbar.appendChild(sep())

// Link: popup with a Text field and a URL field. Prefills from the selection — a selected URL
// goes to the Link field, other selected text to the Text field — and reuses an existing link's
// href/text. On apply an empty Text field falls back to the URL. Pasting a URL onto a selection
// still turns it into a link (handled by the Link extension, unchanged).
;(function addLinkControl() {
    const b = button(ICONS.link + '<span class="caret">▾</span>', t('Link'), () => {})
    b.dataset.pop = '1'
    b.setAttribute('aria-haspopup', 'true')
    b.setAttribute('aria-expanded', 'false')
    const pop = document.createElement('div')
    pop.className = 'popup hidden link-popup'

    const textInput = document.createElement('input')
    textInput.type = 'text'
    textInput.className = 'link-input'
    textInput.placeholder = t('LinkText')

    const urlInput = document.createElement('input')
    urlInput.type = 'text'
    urlInput.className = 'link-input'
    urlInput.placeholder = 'https://example.com'

    const row = document.createElement('div')
    row.className = 'link-actions'
    const applyBtn = document.createElement('button')
    applyBtn.className = 'menu-item'
    applyBtn.textContent = t('LinkApply')
    const removeBtn = document.createElement('button')
    removeBtn.className = 'menu-item'
    removeBtn.textContent = t('LinkRemove')
    row.appendChild(applyBtn)
    row.appendChild(removeBtn)
    pop.appendChild(textInput)
    pop.appendChild(urlInput)
    pop.appendChild(row)

    // A URL is a known scheme (http/ftp/mailto/tel/…) or an obvious bare domain; never has spaces.
    const isUrl = (s) => {
        s = (s || '').trim()
        if (!s || /\s/.test(s)) return false
        return /^(https?|ftp|ftps|mailto|tel):/i.test(s) ||
               /^(www\.)?[a-z0-9-]+(\.[a-z0-9-]+)+([\/?#].*)?$/i.test(s)
    }
    const normalizeUrl = (s) => {
        s = s.trim()
        return /^[a-z][a-z0-9+.-]*:/i.test(s) ? s : 'https://' + s  // bare domain -> https
    }
    const selectionText = () => {
        const { from, to, empty } = editor.state.selection
        return empty ? '' : editor.state.doc.textBetween(from, to, ' ')
    }
    // Whole text of the link under the caret, so the Text field is filled when nothing is selected.
    const linkText = () => {
        const range = getMarkRange(editor.state.selection.$from, editor.schema.marks.link)
        return range ? editor.state.doc.textBetween(range.from, range.to, ' ') : ''
    }

    const apply = () => {
        const rawUrl = urlInput.value.trim()
        if (!rawUrl) {                                   // no URL -> clear any link on the selection
            run(c => c.extendMarkRange('link').unsetLink())
            closePopup()
            return
        }
        const href = normalizeUrl(rawUrl)
        const text = textInput.value.trim()
        const selEmpty = editor.state.selection.empty
        const chain = editor.chain().focus()

        if (!selEmpty && (text === '' || text === selectionText())) {
            // Keep the selected text as-is and just link it (preserves its inline formatting).
            chain.extendMarkRange('link').setLink({ href }).run()
        } else {
            // Insert/replace with explicit link text (empty Text falls back to the URL).
            if (selEmpty && editor.isActive('link')) chain.extendMarkRange('link')
            chain.insertContent({ type: 'text', text: text || rawUrl, marks: [{ type: 'link', attrs: { href } }] })
            if (selEmpty && !editor.isActive('link')) chain.insertContent(' ')
            chain.run()
        }
        closePopup()
    }
    applyBtn.onclick = (e) => { e.preventDefault(); apply() }
    removeBtn.onclick = (e) => { e.preventDefault(); run(c => c.extendMarkRange('link').unsetLink()); closePopup() }
    const onEnter = (e) => { if (e.key === 'Enter') { e.preventDefault(); apply() } }
    textInput.onkeydown = onEnter
    urlInput.onkeydown = onEnter

    b.onclick = (e) => {
        e.preventDefault()
        const wasOpen = openPopup === pop
        closePopup()
        if (!wasOpen) {
            const href = editor.getAttributes('link').href || ''
            const selText = selectionText()
            if (href) {                        // editing an existing link
                urlInput.value = href
                textInput.value = selText || linkText()   // caret inside the link -> its whole text
            } else if (isUrl(selText)) {       // selected a URL -> it's the link
                urlInput.value = selText
                textInput.value = ''
            } else {                           // selected plain text -> it's the display text
                textInput.value = selText
                urlInput.value = ''
            }
            placePopup(pop, b)
            openPopup = pop
            pop._button = b
            b.setAttribute('aria-expanded', 'true')
            setTimeout(() => (urlInput.value ? textInput : urlInput).focus(), 0)
        }
    }
    toolbar.appendChild(b)
    toolbar.appendChild(pop)
    addActive(b, () => editor.isActive('link'))
})()

// Blockquote + code block + horizontal rule
toolbar.appendChild(addActive(button(ICONS.quote, t('Quote'), () => run(c => c.toggleBlockquote())), () => editor.isActive('blockquote')))
toolbar.appendChild(addActive(button(ICONS.codeBlock, t('CodeBlock'), () => run(c => c.toggleCodeBlock({ lineNumbers: true }))), () => editor.isActive('codeBlock')))
toolbar.appendChild(button(ICONS.hr, t('Divider'), () => run(c => c.setHorizontalRule())))

// Callout panels (info / note / success / warning / error). Choosing the active type again
// removes the panel. Pastes into Jira as a matching panel via the HTML/Jira paste mode.
addActive(popupButton(ICONS.panel, t('Panel'), (pop, close) => {
    const item = (label, type) => {
        const el = document.createElement('button')
        el.className = 'menu-item panel-item panel-item-' + type
        el.innerHTML = '<span class="panel-dot"></span>' + label
        el.onclick = (e) => { e.preventDefault(); run(c => c.togglePanel(type)); close() }
        addActive(el, () => editor.isActive('panel', { panelType: type }))
        pop.appendChild(el)
    }
    item(t('PanelInfo'), 'info')
    item(t('PanelNote'), 'note')
    item(t('PanelSuccess'), 'success')
    item(t('PanelWarning'), 'warning')
    item(t('PanelError'), 'error')
}), () => editor.isActive('panel'))
toolbar.appendChild(sep())

// Text alignment. Left is the default (no attribute), so the button shows as active only for the others.
const isAligned = () => ['center', 'right', 'justify'].some(a => editor.isActive({ textAlign: a }))
addActive(popupButton(ICONS.alignLeft, t('TextAlignment'), (pop, close) => {
    const alignRow = document.createElement('div')
    alignRow.className = 'align-row'
    const opt = (icon, value, title) => {
        const el = document.createElement('button')
        el.className = 'tb-btn'
        el.innerHTML = icon
        el.title = title
        el.setAttribute('aria-label', title)
        el.onclick = (e) => { e.preventDefault(); run(c => c.setTextAlign(value)); close() }
        addActive(el, value === 'left' ? () => !isAligned() : () => editor.isActive({ textAlign: value }))
        alignRow.appendChild(el)
    }
    opt(ICONS.alignLeft, 'left', t('AlignLeft'))
    opt(ICONS.alignCenter, 'center', t('AlignCenter'))
    opt(ICONS.alignRight, 'right', t('AlignRight'))
    opt(ICONS.alignJustify, 'justify', t('Justify'))
    pop.appendChild(alignRow)
}), isAligned)

// Clear formatting (remove inline marks + reset block type to a normal paragraph)
toolbar.appendChild(button(ICONS.clear, t('ClearFormatting'), () => run(c => c.unsetAllMarks().clearNodes())))
toolbar.appendChild(sep())

// Insert symbol: grid of common glyphs inserted as plain Unicode text (pastes everywhere).
// Note: Windows' Segoe UI Emoji renders ✔️/✖️/☑️ in PURPLE — avoid them. ✅ (green) and
// ❌ (red) are the reliably red/green check & cross.
const SYMBOLS = [
    ['✅', t('SymbolCheck')], ['❌', t('SymbolCross')], ['⬜', t('SymbolEmptyBox')], ['⚠️', t('SymbolWarning')], ['❗', t('SymbolExclamation')], ['❓', t('SymbolQuestion')], ['ℹ️', t('SymbolInfo')], ['🟢', t('SymbolGreenCircle')],
    ['🔴', t('SymbolRedCircle')], ['🟡', t('SymbolYellowCircle')], ['⚡', t('SymbolHighVoltage')], ['🔥', t('SymbolFire')], ['⭐', t('SymbolStar')], ['💡', t('SymbolIdea')], ['👍', t('SymbolThumbsUp')], ['👎', t('SymbolThumbsDown')],
]

popupButton(ICONS.symbol, t('InsertSymbol'), (pop, close) => {
    const grid = document.createElement('div')
    grid.className = 'symbol-grid'
    for (const [ch, name] of SYMBOLS) {
        const el = document.createElement('button')
        el.className = 'symbol'
        el.textContent = ch
        el.title = name
        el.onclick = (e) => { e.preventDefault(); run(c => c.insertContent(ch)); close() }
        grid.appendChild(el)
    }
    pop.appendChild(grid)
})

// Insert a date/time placeholder that resolves to the ACTUAL current date/time on paste.
popupButton(ICONS.dateTime, t('InsertDateTime'), (pop, close) => {
    const item = (label, placeholder) => {
        const el = document.createElement('button')
        el.className = 'menu-item'
        el.textContent = label
        el.onclick = (e) => { e.preventDefault(); run(c => c.insertContent(placeholder)); close() }
        pop.appendChild(el)
    }
    item(t('DateItem'), '$[DATE(YYYY-MM-DD)]')
    item(t('TimeItem'), '$[TIME(HH:mm)]')
    item(t('DateTimeItem'), '$[DATE(YYYY-MM-DD)] $[TIME(HH:mm)]')
    item(t('YearItem'), '$[YEAR]')
})

// The wrench and Translate at the right end of the toolbar, wrapping onto the next row together.
const endGroup = document.createElement('div')
endGroup.className = 'tb-group tb-end'
toolbar.appendChild(endGroup)

// The language tab's menu (the host's, as on right-clicking the tab), opened under the button.
;(function addTabMenuButton() {
    const b = button(ICONS.wrench, t('LanguageMenu'), () => {})
    b.setAttribute('aria-haspopup', 'menu')
    b.onclick = (e) => {
        e.preventDefault()
        closePopup()
        const rect = b.getBoundingClientRect()
        post({ type: 'tabMenu', x: rect.left, y: rect.bottom + 2 })
    }
    const s = sep()
    endGroup.appendChild(b)
    endGroup.appendChild(s)
    // No template shown: no tab to act on.
    window.editorApi.setTabMenu = (on) => { b.style.display = s.style.display = on ? '' : 'none' }
})()

// Translate: From (Detect or an installed language) and To, then translate the template or the selection in place,
// as one undo step, or the tab into a new template or a new language tab. The languages come from the host each time
// the menu opens, so ones installed meanwhile in Settings show up; the choice is remembered there. Detect takes the
// tab's own language when it has one. The text can't be edited while a translation runs. It sits at the right end of
// the toolbar, apart from the formatting buttons.
;(function addTranslateControl() {
    const b = button(ICONS.translate + '<span class="caret">▾</span>', t('Translate'), () => {})
    b.dataset.pop = '1'
    b.setAttribute('aria-haspopup', 'true')
    b.setAttribute('aria-expanded', 'false')
    const pop = document.createElement('div')
    pop.className = 'popup hidden translate-popup'

    let state = { sources: [], targets: [], from: 'detect', to: null, formal: false, tab: null }
    let busy = false
    let message = ''

    const el = (tag, cls, text) => {
        const e = document.createElement(tag)
        if (cls) e.className = cls
        if (text != null) e.textContent = text
        return e
    }
    const selectionRange = () => {
        const { from, to, empty } = editor.state.selection
        return empty ? null : { from, to }
    }
    const nameOf = (code) => [...state.sources, ...state.targets].find(l => l.code === code)?.name ?? code
    // Detect's guess: the selection's language, or the template's when the selection is too short to tell. Undefined
    // while the worker works it out, null when it can't tell.
    let detected
    let detectRun = 0
    const tabLanguage = () => state.sources.some(s => s.code === state.tab?.language) ? state.tab.language : null
    async function runDetect() {
        if (state.from !== 'detect' || state.sources.length === 0) return
        const run = ++detectRun
        detected = tabLanguage() ?? undefined
        if (detected) {
            // The menu may already show "Detecting" from an earlier run that this one replaced.
            if (openPopup === pop && !busy) render()
            return
        }
        const doc = editor.state.doc
        const codes = state.sources.map(s => s.code)
        const r = selectionRange()
        let code = null
        try {
            code = (r && await detectLanguage(doc.textBetween(r.from, r.to, ' '), codes))
                || await detectLanguage(doc.textBetween(0, doc.content.size, ' '), codes)
        } catch { code = null }
        if (run !== detectRun) return
        detected = code
        if (openPopup === pop && !busy) render()
    }
    const resolvedFrom = () => state.from === 'detect' ? (detected ?? null) : state.from
    // Without a remembered To: English, unless the text is English, then the first other language.
    const resolvedTo = () => {
        if (state.to) return state.to
        const from = resolvedFrom()
        return (state.targets.find(t => t.code === 'en' && from !== 'en') ?? state.targets.find(t => t.code !== from) ?? state.targets[0])?.code ?? null
    }

    function select(label, options, value, onChange) {
        const wrap = el('label', 'translate-field')
        wrap.appendChild(el('span', 'translate-label', label))
        const s = el('select', 'link-input')
        for (const o of options) {
            const opt = el('option', null, o.name)
            opt.value = o.code
            s.appendChild(opt)
        }
        s.value = value ?? ''
        s.disabled = busy
        s.onchange = () => onChange(s.value)
        wrap.appendChild(s)
        pop.appendChild(wrap)
    }
    function item(label, onClick, enabled = true) {
        const i = el('button', 'menu-item', label)
        i.disabled = busy || !enabled
        i.onclick = (e) => { e.preventDefault(); onClick() }
        pop.appendChild(i)
    }
    const menuSep = () => pop.appendChild(el('div', 'menu-sep'))
    const manage = () => { closePopup(); post({ type: 'translationSettings' }) }
    // The menu is rebuilt on every change, so a click's target is gone by the time the document's click handler
    // asks whether it was inside the popup: keep clicks inside from reaching it.
    pop.addEventListener('click', (e) => e.stopPropagation())

    function render() {
        pop.replaceChildren()
        if (state.sources.length === 0 || state.targets.length === 0) {
            pop.appendChild(el('div', 'translate-note', t('NoLanguages')))
            item(t('DownloadLanguages'), manage)
            return
        }
        const detecting = state.from === 'detect' && detected === undefined
        const detectName = state.from !== 'detect' ? t('Detect')
            : detecting ? t('Detecting')
            : detected && detected === tabLanguage() ? t('FromTab', nameOf(detected))
            : detected ? t('Detected', nameOf(detected)) : t('DetectUnsure')
        select(t('From'), [{ code: 'detect', name: detectName }, ...state.sources], state.from, (v) => choose({ from: v }))
        const to = resolvedTo()
        select(t('To'), state.targets, to, (v) => choose({ to: v }))
        if (FORMAL_LANGUAGES.has(to)) {
            const wrap = el('label', 'translate-check')
            const box = el('input')
            box.type = 'checkbox'
            box.checked = state.formal
            box.disabled = busy
            box.onchange = () => choose({ formal: box.checked })
            wrap.appendChild(box)
            wrap.appendChild(el('span', null, t('Formal')))
            pop.appendChild(wrap)
            if (!state.formal) pop.appendChild(el('div', 'translate-note translate-hint', t('InformalHint')))
        }

        const from = resolvedFrom()
        const ready = !!from && !!to && from !== to
        menuSep()
        item(t('ReplaceTemplate'), () => translate(false), ready)
        item(t('CreateTemplate'), () => translate(false, 'template'), ready)
        const taken = ready && state.tab?.editable && state.tab.languages.includes(to)
        if (state.tab?.editable) item(t('AddAsLanguage'), () => translate(false, 'language'), ready && !taken)
        if (selectionRange()) item(t('ReplaceSelection'), () => translate(true), ready)
        menuSep()
        item(t('ManageLanguages'), manage)

        const note = busy ? t('Translating')
            : message ? message
            : detecting ? ''
            : !from ? t('LanguageUnknown')
            : from === to ? t('SameLanguage')
            : taken ? t('LanguageTaken', nameOf(to))
            : ''
        const status = el('div', 'translate-note', note)
        status.setAttribute('role', 'status')
        status.setAttribute('aria-live', 'polite')
        pop.appendChild(status)
    }

    function choose(change) {
        state = { ...state, to: resolvedTo(), ...change }
        message = ''
        post({ type: 'translationChoice', from: state.from, to: state.to, formal: state.formal })
        render()
        if (change.from === 'detect') runDetect()
    }

    // Text selected inside one paragraph goes as a paragraph of its own and comes back inline, keeping the spaces
    // around it; a selection across blocks goes as the blocks it covers.
    function selectionHtml(range) {
        const doc = editor.state.doc
        const $from = doc.resolve(range.from), $to = doc.resolve(range.to)
        const inline = $from.sameParent($to) && $from.parent.isTextblock
        const box = document.createElement('div')
        box.appendChild(DOMSerializer.fromSchema(editor.schema).serializeFragment(doc.slice(range.from, range.to).content))
        return { inline, html: inline ? `<p>${box.innerHTML}</p>` : box.innerHTML }
    }

    // asCopy: the whole tab, given to the app as a new 'template' or a new 'language' tab of this template (the tab
    // it came from named by its key); this one stays as it is.
    async function translate(selectionOnly, asCopy = null) {
        const from = resolvedFrom()
        const to = resolvedTo()
        if (!from || !to || from === to || busy) return
        const range = selectionOnly ? selectionRange() : null
        if (selectionOnly && !range) return
        const part = range ? selectionHtml(range) : { inline: false, html: getCleanHtml() }
        const text = range ? editor.state.doc.textBetween(range.from, range.to, ' ') : ''
        const sourceKey = tabKey

        const wasEditable = editor.isEditable
        busy = true
        message = ''
        editor.setEditable(false)
        render()
        try {
            const result = await translateHtml(part.html, from, to, FORMAL_LANGUAGES.has(to) ? (state.formal ? 'formal' : 'informal') : null)
            let html = result.html
            editor.setEditable(wasEditable)
            if (asCopy === 'language') {
                post({ type: 'translationAddLanguage', html, from, to, key: sourceKey })
            } else if (asCopy) {
                post({ type: 'translationCreate', html, from, to })
            } else if (range) {
                if (part.inline) {
                    html = html.replace(/^\s*<p>/, '').replace(/<\/p>\s*$/, '')
                    if (/^\s/.test(text) && !/^\s/.test(html)) html = ' ' + html
                    if (/\s$/.test(text) && !/\s$/.test(html)) html = html + ' '
                }
                // Parsed as an open slice and fitted in like a paste, so the first and last paragraph join the text
                // around the selection instead of splitting it. Parsed in an inert document: in a div of this page an
                // <img onerror> would run even while detached.
                const box = new DOMParser().parseFromString(html, 'text/html').body
                const slice = PMDOMParser.fromSchema(editor.schema).parseSlice(box)
                editor.view.dispatch(editor.state.tr.replaceRange(range.from, range.to, slice).scrollIntoView())
                editor.commands.focus()
            } else {
                editor.chain().focus().setContent(normalizeBreaks(html), true).run()
            }
            const n = result.missing
            message = n ? tp('PlaceholdersMoved', n) : ''
            if (!message) closePopup()
        } catch (err) {
            editor.setEditable(wasEditable)
            message = err.missingPair
                ? t('PairMissing', err.missingPair.split(/-(?=[a-z]{2}(?:-|$))/).map(nameOf).join(t('PairJoin')))
                : t('TranslationFailed', err.message)
        } finally {
            busy = false
            if (openPopup === pop) render()
        }
    }

    window.editorApi.setTranslation = (s) => {
        state = { sources: s.sources || [], targets: s.targets || [], from: s.from || 'detect', to: s.to || null, formal: !!s.formal, tab: s.tab || null }
        if (openPopup === pop && !busy) render()
        runDetect()
    }

    b.onclick = (e) => {
        e.preventDefault()
        const wasOpen = openPopup === pop
        closePopup()
        if (wasOpen) return
        message = ''
        render()
        placePopup(pop, b)
        openPopup = pop
        pop._button = b
        b.setAttribute('aria-expanded', 'true')
        runDetect()
        post({ type: 'translationRefresh' })
    }
    endGroup.appendChild(b)
    toolbar.appendChild(pop)
})()

// The host asks which of `candidates` a tab's text is written in (the language picker, a new template's first tab);
// the answer comes back as a message with the same id: the code and whether it is sure, or no code.
window.editorApi.detectLanguage = (id, text, candidates) => {
    guessLanguage(text, candidates).catch(() => null)
        .then(guess => post({ type: 'detected', id, code: guess?.code ?? null, sure: !!guess?.sure }))
}

// ---- Keyboard: the main window's Tab cycle runs through the toolbar and the text ----------
// The toolbar is one Tab stop (roving tabindex): Left/Right/Home/End move between its buttons, Tab goes to the end
// of the text, Shift+Tab back to the host (the title). In the text, Tab nests list items, moves between table cells
// and indents code; anywhere else Tab hands back to the host (the shortcuts) and Shift+Tab goes to the toolbar.
// Ctrl+Tab always leaves the text.
const rowButtons = () => [...toolbar.querySelectorAll(':scope > .tb-btn, :scope > .tb-group > .tb-btn')]
const isRowButton = (el) => el.classList.contains('tb-btn') && (el.parentElement === toolbar || el.parentElement === endGroup)
const usableButtons = () => document.body.classList.contains('readonly') ? [] : rowButtons().filter(b => !b.disabled && b.offsetParent !== null)
function setRoving(active) { for (const b of rowButtons()) b.tabIndex = b === active ? 0 : -1 }
setRoving(rowButtons()[0])

function focusTextEnd() { editor.commands.focus('end') }
function focusToolbarOrLeave() {
    const buttons = usableButtons()
    if (!buttons.length) { post({ type: 'tabOut', back: true }); return }
    ;(buttons.find(b => b.tabIndex === 0) || buttons[0]).focus()
}
window.editorApi.focusTextEnd = focusTextEnd
window.editorApi.focusToolbar = () => usableButtons().length ? focusToolbarOrLeave() : focusTextEnd()

toolbar.addEventListener('focusin', (e) => { if (isRowButton(e.target)) setRoving(e.target) })
toolbar.addEventListener('keydown', (e) => {
    const btn = e.target
    if (!isRowButton(btn) || e.altKey || e.metaKey) return
    const buttons = usableButtons()
    const at = buttons.indexOf(btn)
    const to = { ArrowRight: at + 1, ArrowLeft: at - 1, Home: 0, End: buttons.length - 1 }[e.key]
    if (to !== undefined && !e.ctrlKey && !e.shiftKey) {
        e.preventDefault()
        buttons[(to + buttons.length) % buttons.length].focus()
    } else if (e.key === 'Tab' && !e.ctrlKey) {
        if (!e.shiftKey && openPopup && openPopup._button === btn) return   // into the open menu
        e.preventDefault()
        closePopup()
        if (e.shiftKey) post({ type: 'tabOut', back: true })
        else focusTextEnd()
    }
})

// Shift+Tab in a code block: take one indent step off the start of the current line.
function outdentCodeLine() {
    const { $from } = editor.state.selection
    const text = $from.parent.textContent
    const lineStart = text.lastIndexOf('\n', $from.parentOffset - 1) + 1
    const spaces = /^ */.exec(text.slice(lineStart))[0].length
    const n = Math.min(spaces, INDENT_UNIT.length)
    if (n) editor.commands.command(({ tr }) => { tr.delete($from.start() + lineStart, $from.start() + lineStart + n); return true })
}

// Capture phase on the editable element, so it also runs for a read-only template and before ProseMirror's own
// keymaps; lists and tables are left to those.
editor.view.dom.addEventListener('keydown', (e) => {
    if (e.key !== 'Tab' || e.altKey || e.metaKey) return
    const editing = editor.isEditable && !e.ctrlKey
    if (editing && editor.isActive('table')) return
    // A list item that can't move (the first one can't nest, a top-level one can't outdent further) keeps the focus:
    // left alone, the browser's own Tab would take it out of the editor.
    if (editing && editor.isActive('listItem')) {
        if (!(e.shiftKey ? editor.can().liftListItem('listItem') : editor.can().sinkListItem('listItem'))) e.preventDefault()
        return
    }
    e.preventDefault()
    e.stopPropagation()
    if (editing && editor.isActive('codeBlock')) {
        if (e.shiftKey) outdentCodeLine()
        else editor.commands.insertContent(INDENT_UNIT)
    } else if (e.shiftKey) focusToolbarOrLeave()
    else post({ type: 'tabOut', back: false })
}, true)

// Report the very first ready state (in case onCreate fired before this file finished)
post({ type: 'ready' })
