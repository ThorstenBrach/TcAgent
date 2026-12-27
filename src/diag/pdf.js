/* The PDF viewer of the page: PDF.js (pdfjs/, Apache-2.0) draws, this file scrolls and zooms. Two fingers change the size of the
   document and not of the HMI around it, and a phone shows a PDF at all. SPDX-License-Identifier: MIT */
"use strict";
const PdfView = (() => {
  const GAP = 10, MAX = 6, PIXELS = 16e6;            // more pixels in one canvas an iPhone does not draw
  let lib = null;
  const load = () => lib ??= import("/pdfjs.mjs").then(m => { m.GlobalWorkerOptions.workerSrc = "/pdfjs.worker.mjs"; return m; }).catch(e => { lib = null; throw e; });

  /** Shows the PDF in box. on(page, pages, size) hears each change. Returns {pages, size, zoom(z, x, y), page(n), close}. */
  async function open(box, url, first, on) {
    const pdf = await load(), task = pdf.getDocument({ url, isEvalSupported: false }), doc = await task.promise;
    let size = 1, closed = false, busy = false, later = 0, now = 0;
    const one = (await doc.getPage(1)).getViewport({ scale: 1 }), base = Array.from({ length: doc.numPages }, () => ({ w: one.width, h: one.height, known: false }));
    const sheet = document.createElement("div"); sheet.className = "pdfsheet";
    const leaves = base.map((b, i) => { const d = document.createElement("div"); d.className = "pdfleaf"; d.dataset.page = i + 1; d.setAttribute("role", "img"); d.setAttribute("aria-label", String(i + 1)); sheet.append(d); return d; });
    box.replaceChildren(sheet); box.classList.add("pdfpages");
    const scale = () => Math.max(.05, (box.clientWidth - 2 * GAP) / Math.max(...base.map(b => b.w)) * size);
    function lay() { const s = scale(); leaves.forEach((d, i) => { d.style.width = base[i].w * s + "px"; d.style.height = base[i].h * s + "px"; }); }
    const near = new Set(), seen = new IntersectionObserver(l => { for (const e of l) { const n = +e.target.dataset.page; if (e.isIntersecting) near.add(n); else { near.delete(n); e.target.replaceChildren(); delete e.target.dataset.at; } } draw(); }, { root: box, rootMargin: "400px" });
    const tell = () => { const r = box.getBoundingClientRect(), y = r.top + r.height / 3; let n = leaves.findIndex(d => d.getBoundingClientRect().bottom + GAP > y) + 1; now = n || doc.numPages; on(now, doc.numPages, size); };

    /** The pages in sight, one after the other; a page that is drawn for another size stays until the new one is ready. */
    async function draw() {
      if (busy) return; busy = true;
      try {
        for (;;) {
          const s = scale(), n = [...near].sort((a, b) => Math.abs(a - now) - Math.abs(b - now)).find(k => leaves[k - 1].dataset.at !== s.toFixed(4)); if (closed || !n) break;
          const page = await doc.getPage(n), v = page.getViewport({ scale: 1 }), b = base[n - 1], leaf = leaves[n - 1];
          if (!b.known) { b.known = true; if (Math.abs(b.w - v.width) > .5 || Math.abs(b.h - v.height) > .5) { const wide = scale(); b.w = v.width; b.h = v.height; if (Math.abs(scale() - wide) > 1e-6) lay(); else { leaf.style.width = b.w * s + "px"; leaf.style.height = b.h * s + "px"; } continue; } }
          let dots = s * Math.max(1, window.devicePixelRatio || 1); dots = Math.min(dots, Math.sqrt(PIXELS / (v.width * v.height)));
          const view = page.getViewport({ scale: dots }), c = document.createElement("canvas"); c.width = Math.floor(view.width); c.height = Math.floor(view.height);
          leaf.dataset.at = s.toFixed(4);
          try { await page.render({ canvasContext: c.getContext("2d", { alpha: false }), viewport: view }).promise; } catch (e) { if (closed) return; const p = document.createElement("p"); p.className = "note bad"; p.textContent = e.message; leaf.replaceChildren(p); continue; }
          if (closed) return; if (near.has(n)) leaf.replaceChildren(c); else delete leaf.dataset.at;
        }
      } finally { busy = false; }
    }
    /** x, y: the point of the window that stays where it is. */
    function zoom(z, x, y) {
      const r = box.getBoundingClientRect(); x = x ?? r.left + r.width / 2; y = y ?? r.top + r.height / 3;
      const leaf = leaves.find(d => d.getBoundingClientRect().bottom + GAP > y) || leaves[leaves.length - 1], a = leaf.getBoundingClientRect(), fx = (x - a.left) / a.width, fy = (y - a.top) / a.height;
      size = Math.min(MAX, Math.max(.5, z)); lay(); const b = leaf.getBoundingClientRect();
      box.scrollLeft += b.left + fx * b.width - x; box.scrollTop += b.top + fy * b.height - y; clearTimeout(later); later = setTimeout(draw, 180); tell();
    }
    const page = n => { n = Math.min(doc.numPages, Math.max(1, Math.round(n) || 1)); box.scrollTop += leaves[n - 1].getBoundingClientRect().top - box.getBoundingClientRect().top - GAP; tell(); };
    const moved = () => tell(), turned = new ResizeObserver(() => { if (!closed && box.clientWidth) { const n = now; lay(); if (n) page(n); draw(); } });
    lay(); if (first > 1) page(first); leaves.forEach(d => seen.observe(d)); box.addEventListener("scroll", moved, { passive: true }); turned.observe(box); tell();
    return { pages: doc.numPages, get size() { return size; }, zoom, page, close() { closed = true; clearTimeout(later); seen.disconnect(); turned.disconnect(); box.removeEventListener("scroll", moved); task.destroy(); } };
  }
  return { open };
})();
