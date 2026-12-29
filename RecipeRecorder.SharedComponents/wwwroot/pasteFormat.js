// Reads recipe text from a pasted web page or document and keeps the "different fonts" as hints:
//   "# Title"      a line in clearly larger text (the first one is the title)
//   "## Heading"   later large lines, and short bold lines
//   "1. text"      numbered list items
// RecipeTextParser reads these hints. Plain text pastes are left alone.
window.recipePaste = (function () {
    const REMOVE = 'script,style,link,meta,iframe,object,embed,img,svg,canvas,video,audio,noscript,head,title';
    const BLOCKS = new Set(['P', 'DIV', 'LI', 'H1', 'H2', 'H3', 'H4', 'H5', 'H6', 'TR', 'BLOCKQUOTE', 'PRE', 'DT', 'DD',
        'UL', 'OL', 'TABLE', 'SECTION', 'ARTICLE', 'HEADER', 'FOOTER', 'FIGURE', 'FIGCAPTION']);

    function isBold(style) {
        const w = style.fontWeight;
        return w === 'bold' || w === 'bolder' || parseInt(w, 10) >= 600;
    }

    // Walks the pasted nodes and returns lines made of styled pieces of text.
    function collectLines(root) {
        const lines = [];
        let current = [];
        const flush = () => {
            if (current.some(p => p.text.trim())) lines.push(current);
            current = [];
        };

        const walk = (node, listIndex) => {
            if (node.nodeType === Node.TEXT_NODE) {
                const text = node.nodeValue.replace(/\s+/g, ' ');
                if (!text.trim() && !current.length) return;
                const el = node.parentElement;
                const cs = getComputedStyle(el);
                current.push({ text, size: parseFloat(cs.fontSize) || 16, bold: isBold(cs) });
                return;
            }
            if (node.nodeType !== Node.ELEMENT_NODE) return;

            if (node.tagName === 'BR') { flush(); return; }
            const block = BLOCKS.has(node.tagName);
            if (block) flush();

            if (node.tagName === 'LI') {
                const parent = node.parentElement;
                if (parent && parent.tagName === 'OL') {
                    const index = Array.prototype.indexOf.call(parent.children, node) + 1;
                    current.push({ text: index + '. ', size: 0, bold: false, marker: true });
                }
            }

            let i = 0;
            for (const child of node.childNodes) walk(child, i++);
            if (block) flush();
        };

        walk(root, 0);
        flush();
        return lines;
    }

    function convert(html) {
        const doc = new DOMParser().parseFromString(html, 'text/html');
        doc.querySelectorAll(REMOVE).forEach(e => e.remove());

        // The pasted markup is measured in a hidden element so inline font sizes and weights resolve.
        const box = document.createElement('div');
        box.style.cssText = 'position:fixed;left:-10000px;top:0;width:800px;visibility:hidden;font-size:16px';
        box.innerHTML = doc.body.innerHTML;
        document.body.appendChild(box);

        try {
            const lines = collectLines(box).map(pieces => {
                const real = pieces.filter(p => !p.marker);
                const text = pieces.map(p => p.text).join('').replace(/\s+/g, ' ').trim();
                const chars = real.reduce((n, p) => n + p.text.trim().length, 0) || 1;
                const boldChars = real.filter(p => p.bold).reduce((n, p) => n + p.text.trim().length, 0);
                const size = real.length ? Math.max(...real.map(p => p.size)) : 0;
                return { text, size, boldShare: boldChars / chars, numbered: pieces.some(p => p.marker) };
            }).filter(l => l.text);

            if (!lines.length) return null;

            // Typical size: the most common one, weighted by how much text uses it.
            const weight = new Map();
            lines.forEach(l => weight.set(Math.round(l.size), (weight.get(Math.round(l.size)) || 0) + l.text.length));
            const base = [...weight.entries()].sort((a, b) => b[1] - a[1])[0][0] || 16;

            let hints = 0;
            let largeSeen = false;
            const out = lines.map(l => {
                const short = l.text.length <= 100 && !/[.!?]$/.test(l.text);
                if (l.size >= base * 1.3 && short) {
                    hints++;
                    const prefix = largeSeen ? '## ' : '# ';
                    largeSeen = true;
                    return prefix + l.text;
                }
                if (!l.numbered && l.boldShare >= 0.8 && l.text.length <= 60 && short && l.text.split(' ').length <= 8) {
                    hints++;
                    return '## ' + l.text;
                }
                if (l.numbered) hints++;
                return l.text;
            });

            return hints > 0 ? out.join('\n') : null;
        } finally {
            box.remove();
        }
    }

    return {
        // A small copy of a photo (an object URL) to show next to the text read from it.
        thumbnail: async function (streamRef, contentType) {
            const buffer = await streamRef.arrayBuffer();
            const bitmap = await createImageBitmap(new Blob([buffer], { type: contentType || 'image/jpeg' }));
            const ratio = Math.min(1, 900 / Math.max(bitmap.width, bitmap.height));
            const canvas = document.createElement('canvas');
            canvas.width = Math.round(bitmap.width * ratio);
            canvas.height = Math.round(bitmap.height * ratio);
            canvas.getContext('2d').drawImage(bitmap, 0, 0, canvas.width, canvas.height);
            bitmap.close();
            const blob = await new Promise(resolve => canvas.toBlob(resolve, 'image/jpeg', 0.8));
            return URL.createObjectURL(blob);
        },

        // Frees a thumbnail made by thumbnail().
        release: function (url) {
            if (url) URL.revokeObjectURL(url);
        },

        // Call once for the recipe text box. Safe to call again.
        attach: function (id) {
            const el = document.getElementById(id);
            if (!el || el.dataset.recipePaste) return;
            el.dataset.recipePaste = '1';

            el.addEventListener('paste', function (e) {
                const html = e.clipboardData && e.clipboardData.getData('text/html');
                if (!html) return;
                let text = null;
                try { text = convert(html); } catch (err) { text = null; }
                if (!text) return;                      // no formatting worth keeping: normal paste

                e.preventDefault();
                el.setRangeText(text, el.selectionStart, el.selectionEnd, 'end');
                el.dispatchEvent(new Event('input', { bubbles: true }));   // lets Blazor see the change
            });
        }
    };
})();
