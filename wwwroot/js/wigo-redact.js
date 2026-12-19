// Trình soạn che thông tin chứng từ (1w31).
// Vẽ ô che lên ảnh / trang PDF ngay trong trình duyệt, xuất ảnh JPEG mới rồi gửi lên máy chủ.
// Ảnh gốc không bị sửa; chỉ ảnh đã che (hoặc ảnh xuất lại sạch) được dùng cho cổng minh bạch.

const root = document.getElementById('redactRoot');
if (root) start(root);

function start(root) {
    const src = root.dataset.src || '';
    const isPdf = root.dataset.pdf === '1';
    const saveUrl = root.dataset.save || '';
    const suggestUrl = root.dataset.suggest || '';
    const aiModel = root.dataset.aiModel || 'AI';
    const tokenInput = document.querySelector('input[name="__RequestVerificationToken"]');
    const token = tokenInput ? tokenInput.value : '';

    const loading = document.getElementById('redactLoading');
    const errorEl = document.getElementById('redactError');
    const confirmBtn = document.getElementById('redactConfirm');
    const cleanBtn = document.getElementById('redactClean');
    const clearBtn = document.getElementById('redactClear');
    const suggestBtn = document.getElementById('redactSuggest');
    const suggestStatus = document.getElementById('redactSuggestStatus');
    const savingEl = document.getElementById('redactSaving');
    const buttons = [confirmBtn, cleanBtn, clearBtn, suggestBtn].filter(Boolean);

    const pages = [];
    let selected = null; // { page, box }
    let dirty = false;
    let busy = false;

    function showError(message) {
        if (!errorEl) return;
        if (!message) { errorEl.textContent = ''; errorEl.classList.add('hidden'); return; }
        errorEl.textContent = message;
        errorEl.classList.remove('hidden');
    }

    function toast(title, detail, kind) {
        if (window.wigoToast) window.wigoToast(title, detail, kind || 'warning');
        else showError(detail ? title + ' ' + detail : title);
    }

    function setBusy(value) {
        busy = value;
        buttons.forEach(btn => { btn.disabled = value || (btn === suggestBtn && btn.dataset.done === '1'); });
        if (savingEl) savingEl.classList.toggle('hidden', !value);
    }

    function clamp(v) {
        return Math.max(0, Math.min(1, v));
    }

    // ---------------------------------------------------------------- đọc ảnh gốc / PDF thành canvas

    async function imageToCanvas() {
        const res = await fetch(src, { credentials: 'same-origin' });
        if (!res.ok) throw new Error('HTTP ' + res.status);
        const blob = await res.blob();
        let source = null;
        if (typeof createImageBitmap === 'function') {
            try { source = await createImageBitmap(blob, { imageOrientation: 'from-image' }); }
            catch (e1) {
                try { source = await createImageBitmap(blob); } catch (e2) { source = null; }
            }
        }
        let objectUrl = null;
        if (!source) {
            objectUrl = URL.createObjectURL(blob);
            const img = new Image();
            img.src = objectUrl;
            await img.decode();
            source = img;
        }
        const sw = source.width || source.naturalWidth || 0;
        const sh = source.height || source.naturalHeight || 0;
        if (!sw || !sh) throw new Error('Ảnh rỗng.');
        const scale = Math.min(1, 2400 / Math.max(sw, sh));
        const canvas = document.createElement('canvas');
        canvas.width = Math.max(1, Math.round(sw * scale));
        canvas.height = Math.max(1, Math.round(sh * scale));
        const ctx = canvas.getContext('2d');
        ctx.fillStyle = '#fff';
        ctx.fillRect(0, 0, canvas.width, canvas.height);
        ctx.drawImage(source, 0, 0, canvas.width, canvas.height);
        if (source.close) source.close();
        if (objectUrl) URL.revokeObjectURL(objectUrl);
        return canvas;
    }

    async function pdfToCanvases() {
        const pdfjs = await import('/lib/pdfjs/pdf.min.mjs');
        pdfjs.GlobalWorkerOptions.workerSrc = '/lib/pdfjs/pdf.worker.min.mjs';
        const res = await fetch(src, { credentials: 'same-origin' });
        if (!res.ok) throw new Error('HTTP ' + res.status);
        const doc = await pdfjs.getDocument({ data: await res.arrayBuffer(), isEvalSupported: false }).promise;
        if (doc.numPages > 30) {
            const err = new Error('PDF quá 30 trang, chưa hỗ trợ.');
            err.friendly = true;
            throw err;
        }
        const canvases = [];
        for (let n = 1; n <= doc.numPages; n++) {
            const page = await doc.getPage(n);
            const viewport = page.getViewport({ scale: Math.min(2, 2000 / page.getViewport({ scale: 1 }).width) });
            const canvas = document.createElement('canvas');
            canvas.width = Math.ceil(viewport.width);
            canvas.height = Math.ceil(viewport.height);
            const ctx = canvas.getContext('2d');
            ctx.fillStyle = '#fff';
            ctx.fillRect(0, 0, canvas.width, canvas.height);
            await page.render({ canvas, canvasContext: ctx, viewport }).promise;
            canvases.push(canvas);
        }
        return canvases;
    }

    // ---------------------------------------------------------------- ô che trên từng trang

    function selectBox(page, box) {
        if (selected && selected.box && selected.box.el) selected.box.el.style.outline = '2px solid transparent';
        selected = { page, box };
        if (box.el) box.el.style.outline = '2px solid #f59e0b';
    }

    function positionBox(el, box) {
        el.style.left = (box.x * 100) + '%';
        el.style.top = (box.y * 100) + '%';
        el.style.width = (box.w * 100) + '%';
        el.style.height = (box.h * 100) + '%';
    }

    function removeBox(page, box, silent) {
        const index = page.boxes.indexOf(box);
        if (index >= 0) page.boxes.splice(index, 1);
        if (box.el) box.el.remove();
        if (selected && selected.box === box) selected = null;
        if (!silent && index >= 0) dirty = true;
    }

    function createBox(page, box) {
        const el = document.createElement('div');
        el.style.position = 'absolute';
        el.style.boxSizing = 'border-box';
        el.style.background = 'rgba(0,0,0,.85)';
        el.style.outline = '2px solid transparent';
        el.style.cursor = 'pointer';
        el.style.touchAction = 'none';
        if (box.ai === true) {
            el.style.border = '2px dashed #f59e0b';
            el.title = box.label || 'Gợi ý của AI';
        }

        const del = document.createElement('button');
        del.type = 'button';
        del.dataset.boxDelete = '1';
        del.textContent = '×';
        del.setAttribute('aria-label', 'Xóa ô che');
        del.style.cssText = 'position:absolute;top:0;right:0;width:18px;height:18px;line-height:16px;text-align:center;font-size:14px;font-weight:700;color:#fff;background:#b91c1c;border:0;border-radius:0 0 0 6px;cursor:pointer;padding:0;';
        del.addEventListener('pointerdown', ev => ev.stopPropagation());
        del.addEventListener('click', ev => { ev.stopPropagation(); removeBox(page, box); });
        el.appendChild(del);

        el.addEventListener('pointerdown', ev => {
            if (ev.target && ev.target.closest && ev.target.closest('[data-box-delete]')) return;
            ev.stopPropagation();
            ev.preventDefault();
            selectBox(page, box);
        });

        box.el = el;
        positionBox(el, box);
        return el;
    }

    function addPage(base, index, total) {
        const page = { base, boxes: [], overlay: null };
        const block = document.createElement('section');
        block.className = 'space-y-2';

        if (total > 1) {
            const label = document.createElement('p');
            label.className = 'text-xs font-semibold text-muted-foreground';
            label.textContent = 'Trang ' + (index + 1) + '/' + total;
            block.appendChild(label);
        }

        const wrap = document.createElement('div');
        wrap.className = 'relative overflow-hidden rounded-lg border bg-white';
        wrap.style.touchAction = 'none';
        base.style.display = 'block';
        base.style.width = '100%';
        base.style.height = 'auto';

        const overlay = document.createElement('div');
        overlay.className = 'absolute inset-0';
        overlay.style.touchAction = 'none';
        overlay.style.cursor = 'crosshair';
        overlay.style.userSelect = 'none';
        page.overlay = overlay;

        let drawing = null;

        overlay.addEventListener('pointerdown', ev => {
            if (ev.button !== 0 && ev.pointerType === 'mouse') return;
            if (ev.target !== overlay) return;
            const rect = overlay.getBoundingClientRect();
            const x = clamp((ev.clientX - rect.left) / rect.width);
            const y = clamp((ev.clientY - rect.top) / rect.height);
            const box = { x, y, w: 0, h: 0, el: null };
            page.boxes.push(box);
            const el = createBox(page, box);
            overlay.appendChild(el);
            selectBox(page, box);
            try { overlay.setPointerCapture(ev.pointerId); } catch (e) { }
            drawing = { pointerId: ev.pointerId, rect, startX: x, startY: y, box, el };
            ev.preventDefault();
        });

        overlay.addEventListener('pointermove', ev => {
            if (!drawing || ev.pointerId !== drawing.pointerId) return;
            const rect = drawing.rect;
            const cx = clamp((ev.clientX - rect.left) / rect.width);
            const cy = clamp((ev.clientY - rect.top) / rect.height);
            drawing.box.x = Math.min(drawing.startX, cx);
            drawing.box.y = Math.min(drawing.startY, cy);
            drawing.box.w = Math.abs(cx - drawing.startX);
            drawing.box.h = Math.abs(cy - drawing.startY);
            positionBox(drawing.el, drawing.box);
        });

        function finish(ev) {
            if (!drawing || ev.pointerId !== drawing.pointerId) return;
            const d = drawing;
            drawing = null;
            try { overlay.releasePointerCapture(ev.pointerId); } catch (e) { }
            const rect = overlay.getBoundingClientRect();
            const wPx = d.box.w * rect.width;
            const hPx = d.box.h * rect.height;
            if (wPx < 6 || hPx < 6) {
                removeBox(page, d.box, true);
                return;
            }
            dirty = true;
        }
        overlay.addEventListener('pointerup', finish);
        overlay.addEventListener('pointercancel', finish);

        wrap.appendChild(base);
        wrap.appendChild(overlay);
        block.appendChild(wrap);
        root.appendChild(block);
        pages.push(page);
    }

    document.addEventListener('keydown', ev => {
        if (!selected) return;
        if (ev.key !== 'Delete' && ev.key !== 'Backspace') return;
        const tag = document.activeElement && document.activeElement.tagName;
        if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT') return;
        ev.preventDefault();
        removeBox(selected.page, selected.box);
    });

    if (clearBtn) {
        clearBtn.addEventListener('click', () => {
            if (!pages.some(page => page.boxes.length > 0)) return;
            if (!confirm('Xóa tất cả ô che trên mọi trang?')) return;
            pages.forEach(page => {
                page.boxes.forEach(box => { if (box.el) box.el.remove(); });
                page.boxes.length = 0;
            });
            selected = null;
            dirty = true;
        });
    }

    // ---------------------------------------------------------------- gợi ý vùng che bằng AI

    // Ảnh trang gửi cho AI: cạnh dài tối đa 1600px, nền trắng, chưa có ô che.
    function pageBlobForAi(base) {
        const sw = base.width || 0;
        const sh = base.height || 0;
        const scale = Math.min(1, 1600 / Math.max(sw, sh, 1));
        const canvas = document.createElement('canvas');
        canvas.width = Math.max(1, Math.round(sw * scale));
        canvas.height = Math.max(1, Math.round(sh * scale));
        const ctx = canvas.getContext('2d');
        ctx.fillStyle = '#fff';
        ctx.fillRect(0, 0, canvas.width, canvas.height);
        ctx.drawImage(base, 0, 0, canvas.width, canvas.height);
        return new Promise(r => canvas.toBlob(r, 'image/jpeg', 0.85));
    }

    async function suggest() {
        if (busy || !pages.length || !suggestUrl) return;
        if (!confirm('Gửi ' + pages.length + ' trang của chứng từ này cho ' + aiModel + ' để tìm vùng cần che? Ảnh sẽ được gửi ra dịch vụ AI bên ngoài.')) return;

        setBusy(true);
        if (savingEl) savingEl.classList.add('hidden');
        showError('');

        let added = 0;
        let done = 0;
        let totalCost = 0;
        let costUnknown = false;
        let stopMessage = '';
        let stopIndex = -1;
        let currentIndex = 0;

        try {
            for (let i = 0; i < pages.length; i++) {
                currentIndex = i;
                if (suggestStatus) {
                    suggestStatus.textContent = 'AI đang xem trang ' + (i + 1) + '/' + pages.length + '...';
                    suggestStatus.classList.remove('hidden');
                }

                const blob = await pageBlobForAi(pages[i].base);
                const form = new FormData();
                form.append('page', blob, 'page-' + (i + 1) + '.jpg');
                form.append('pageIndex', String(i));
                form.append('pageCount', String(pages.length));
                form.append('__RequestVerificationToken', token);

                const res = await fetch(suggestUrl, {
                    method: 'POST',
                    body: form,
                    headers: { 'X-Requested-With': 'fetch' },
                    credentials: 'same-origin'
                });

                if (res.status === 429) {
                    stopMessage = 'Gọi AI quá nhiều trong một phút, vui lòng thử lại sau.';
                    stopIndex = i;
                    break;
                }

                let data = {};
                try { data = await res.json(); } catch (e) { data = {}; }
                if (!res.ok || !data.ok) {
                    stopMessage = data.error || 'Không gọi được AI.';
                    stopIndex = i;
                    break;
                }

                const regions = Array.isArray(data.regions) ? data.regions : [];
                for (const r of regions) {
                    if (!r) continue;
                    const rx = Number(r.x);
                    const ry = Number(r.y);
                    const rw = Number(r.w);
                    const rh = Number(r.h);
                    if (![rx, ry, rw, rh].every(Number.isFinite)) continue;
                    const x = clamp(rx);
                    const y = clamp(ry);
                    const w = Math.min(Math.max(0, rw), 1 - x);
                    const h = Math.min(Math.max(0, rh), 1 - y);
                    if (w <= 0 || h <= 0) continue;
                    const box = { x, y, w, h, el: null, ai: true, label: r.label || '' };
                    pages[i].boxes.push(box);
                    pages[i].overlay.appendChild(createBox(pages[i], box));
                    added++;
                }

                if (typeof data.costUsd === 'number') totalCost += data.costUsd;
                else costUnknown = true;
                done++;
            }
        } catch (err) {
            stopMessage = 'Không kết nối được máy chủ, vui lòng thử lại.';
            stopIndex = currentIndex;
        } finally {
            if (!stopMessage && suggestBtn) suggestBtn.dataset.done = '1';
            setBusy(false);
            if (added > 0) dirty = true;

            const costText = costUnknown && totalCost === 0
                ? 'chưa rõ'
                : '$' + totalCost.toFixed(6).replace(/0+$/, '').replace(/\.$/, '') + (costUnknown && totalCost > 0 ? ' (chưa đủ)' : '');
            if (suggestStatus) {
                suggestStatus.textContent = 'AI gợi ý ' + added + ' vùng trên ' + done + '/' + pages.length + ' trang · chi phí ước tính ' + costText;
                suggestStatus.classList.remove('hidden');
            }

            if (stopMessage) {
                showError('Gợi ý bằng AI dừng ở trang ' + (stopIndex + 1) + ': ' + stopMessage + ' Các ô đã gợi ý vẫn được giữ.');
                toast('Gợi ý bằng AI chưa xong', stopMessage, 'warning');
            } else if (added === 0) {
                toast('AI không thấy vùng cần che', 'Vẫn nên xem lại cả trang trước khi xác nhận.', 'neutral');
            } else {
                toast('Đã thêm ' + added + ' ô che do AI gợi ý', 'Kiểm tra từng ô (viền vàng nét đứt) rồi bấm “Xác nhận đã che”.', 'success');
            }
        }
    }

    if (suggestBtn) suggestBtn.addEventListener('click', suggest);

    // ---------------------------------------------------------------- xuất ảnh JPEG + gửi lên máy chủ

    function exportBlob(base, boxes, fillBoxes) {
        const canvas = document.createElement('canvas');
        canvas.width = base.width;
        canvas.height = base.height;
        const ctx = canvas.getContext('2d');
        ctx.drawImage(base, 0, 0);
        if (fillBoxes) {
            ctx.fillStyle = '#000';
            for (const box of boxes) {
                const pad = 2;
                const x1 = Math.max(0, Math.floor(box.x * base.width) - pad);
                const y1 = Math.max(0, Math.floor(box.y * base.height) - pad);
                const x2 = Math.min(base.width, Math.ceil((box.x + box.w) * base.width) + pad);
                const y2 = Math.min(base.height, Math.ceil((box.y + box.h) * base.height) + pad);
                if (x2 > x1 && y2 > y1) ctx.fillRect(x1, y1, x2 - x1, y2 - y1);
            }
        }
        return new Promise(resolve => canvas.toBlob(resolve, 'image/jpeg', 0.85));
    }

    async function save(status) {
        if (busy || !pages.length) return;
        setBusy(true);
        showError('');
        try {
            const form = new FormData();
            form.append('status', status);
            form.append('__RequestVerificationToken', token);
            for (let i = 0; i < pages.length; i++) {
                const blob = await exportBlob(pages[i].base, pages[i].boxes, status === 'redacted');
                if (!blob) throw new Error('Không tạo được ảnh.');
                form.append('pages', blob, 'page-' + (i + 1) + '.jpg');
            }
            const res = await fetch(saveUrl, {
                method: 'POST',
                body: form,
                headers: { 'X-Requested-With': 'fetch' },
                credentials: 'same-origin'
            });
            let data = {};
            try { data = await res.json(); } catch (e) { data = {}; }
            if (!res.ok || !data.ok) throw new Error(data.error || 'Không lưu được, vui lòng thử lại.');
            dirty = false;
            window.location.href = data.next;
        } catch (err) {
            setBusy(false);
            const message = err && err.message ? err.message : 'Không lưu được, vui lòng thử lại.';
            showError('Không lưu được chứng từ. ' + message);
            toast('Chưa lưu được', message, 'warning');
        }
    }

    if (confirmBtn) {
        confirmBtn.addEventListener('click', async () => {
            if (busy || !pages.length) return;
            if (!pages.some(page => page.boxes.length > 0)) {
                if (!confirm('Chưa có ô che nào. Lưu như “Không cần che”?')) return;
                await save('notneeded');
                return;
            }
            await save('redacted');
        });
    }

    if (cleanBtn) {
        cleanBtn.addEventListener('click', async () => {
            if (busy || !pages.length) return;
            if (pages.some(page => page.boxes.length > 0) && !confirm('Bạn đã vẽ ô che. Bỏ các ô này và lưu ảnh không che?')) return;
            await save('notneeded');
        });
    }

    window.addEventListener('beforeunload', ev => {
        if (!dirty) return;
        ev.preventDefault();
        ev.returnValue = '';
    });

    // ---------------------------------------------------------------- mở chứng từ

    buttons.forEach(btn => { btn.disabled = true; });
    (async () => {
        try {
            let canvases;
            if (isPdf) canvases = await pdfToCanvases();
            else canvases = [await imageToCanvas()];
            if (!canvases.length) throw new Error('Không có trang nào.');
            if (loading) loading.remove();
            canvases.forEach((canvas, i) => addPage(canvas, i, canvases.length));
            setBusy(false);
        } catch (err) {
            if (loading) loading.remove();
            const message = err && err.friendly ? err.message : 'Không mở được chứng từ. ' + (err && err.message ? err.message : '');
            showError(message);
            buttons.forEach(btn => { btn.disabled = true; });
        }
    })();
}
