// Trình xem ảnh toàn site (không rời trang) và chuyển tab "Bản gốc / Bản đã che". Không phụ thuộc thư viện.
// Nạp một lần từ Views/Shared/_WigoHead.cshtml (dùng chung _Layout, _AuthLayout, _DashboardLayout).
// Cách dùng (opt-in, không tự bắt mọi liên kết):
// - Phần tử bất kỳ có data-lightbox="url1|url2|..." (tùy chọn data-lightbox-title) mở bộ ảnh đó.
// - Thẻ <a data-viewer href="..."> mở chính href trong trình xem. Các <a> cùng data-viewer-group tạo thành một thư viện
//   (trước/sau theo thứ tự DOM). Tiêu đề lấy từ data-viewer-title, rồi alt của <img> bên trong, rồi title/aria-label.
//   Giữ href làm đường lui khi tắt JS; Ctrl/Cmd/Shift/chuột giữa vẫn mở theo cách mặc định của trình duyệt.
// - Khối [data-redact-tabs] chứa nút [data-tab="orig|red"] và vùng [data-pane="orig|red"] để đổi qua lại.
// Trình xem: thu/phóng (nút, lăn chuột, nhấp đúp, chụm 2 ngón), kéo để di chuyển khi đã phóng, xoay 90°, trước/sau
// (nút, phím ←/→, vuốt), Esc / nút đóng / bấm nền để đóng.
(function () {
    'use strict';

    var MAX_SCALE = 8;
    var st = null; // trạng thái phiên đang mở; null khi đóng

    var ICONS = {
        close: '<path d="M18 6 6 18M6 6l12 12"/>',
        prev: '<path d="m15 18-6-6 6-6"/>',
        next: '<path d="m9 18 6-6-6-6"/>',
        zin: '<circle cx="11" cy="11" r="7"/><path d="m21 21-4.3-4.3M11 8v6M8 11h6"/>',
        zout: '<circle cx="11" cy="11" r="7"/><path d="m21 21-4.3-4.3M8 11h6"/>',
        rotate: '<path d="M21 12a9 9 0 1 1-3-6.7L21 8"/><path d="M21 3v5h-5"/>',
        ext: '<path d="M15 3h6v6M10 14 21 3M18 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h6"/>'
    };

    function svg(name) {
        return '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">' + ICONS[name] + '</svg>';
    }

    function el(tag, cls, attrs) {
        var n = document.createElement(tag);
        if (cls) n.className = cls;
        if (attrs) for (var k in attrs) if (Object.prototype.hasOwnProperty.call(attrs, k)) n.setAttribute(k, attrs[k]);
        return n;
    }

    function iconBtn(name, label, cls) {
        var b = el('button', cls || 'grid h-10 w-10 shrink-0 place-items-center rounded-lg text-white hover:bg-white/15 disabled:opacity-30 focus-visible:outline focus-visible:outline-2 focus-visible:outline-white', { type: 'button', 'aria-label': label, title: label });
        b.innerHTML = svg(name);
        return b;
    }

    // ---------- hiển thị ----------
    function stageSize() {
        var r = st.stage.getBoundingClientRect();
        return { w: r.width, h: r.height };
    }

    function apply(animate) {
        var img = st.img;
        var odd = (Math.round(st.rot / 90) % 2 + 2) % 2 === 1;
        var s = stageSize();
        // Khi xoay ngang/dọc, đổi chiều giới hạn để ảnh vẫn vừa khung ở mức 1x.
        img.style.maxWidth = (odd ? s.h : s.w) + 'px';
        img.style.maxHeight = (odd ? s.w : s.h) + 'px';
        img.style.transition = animate ? 'transform .15s ease-out' : 'none';
        img.style.transform = 'translate(' + st.tx + 'px,' + st.ty + 'px) rotate(' + st.rot + 'deg) scale(' + st.scale + ')';
        img.style.cursor = st.scale > 1 ? (st.dragging ? 'grabbing' : 'grab') : 'zoom-in';
        st.zin.disabled = st.scale >= MAX_SCALE - 0.01;
        st.zout.disabled = st.scale <= 1.01;
    }

    function resetView() {
        st.scale = 1; st.tx = 0; st.ty = 0; st.rot = 0;
    }

    // Phóng/thu về mức newScale, giữ điểm (cx, cy) (tọa độ màn hình) đứng yên.
    function zoomTo(newScale, cx, cy, animate) {
        newScale = Math.max(1, Math.min(MAX_SCALE, newScale));
        var k = newScale / st.scale;
        if (cx != null) {
            var r = st.stage.getBoundingClientRect();
            var rx = cx - (r.left + r.width / 2) - st.tx;
            var ry = cy - (r.top + r.height / 2) - st.ty;
            st.tx -= rx * (k - 1);
            st.ty -= ry * (k - 1);
        }
        st.scale = newScale;
        if (newScale <= 1) { st.tx = 0; st.ty = 0; }
        apply(animate);
    }

    function show(i) {
        var it = st.items[i];
        st.i = i;
        resetView();
        st.token++;
        var token = st.token;
        st.err.hidden = true;
        st.spin.hidden = false;
        st.img.style.visibility = 'hidden';
        st.img.onload = function () {
            if (!st || token !== st.token) return;
            st.spin.hidden = true;
            st.img.style.visibility = 'visible';
            apply(false);
        };
        st.img.onerror = function () {
            if (!st || token !== st.token) return;
            st.spin.hidden = true;
            st.img.style.visibility = 'hidden';
            st.err.hidden = false;
        };
        st.img.alt = it.title || 'Ảnh';
        st.img.src = it.url;
        st.caption.textContent = it.title || '';
        st.counter.textContent = (i + 1) + ' / ' + st.items.length;
        st.counter.hidden = st.items.length < 2;
        st.prev.hidden = st.next.hidden = st.items.length < 2;
        st.prev.disabled = i === 0;
        st.next.disabled = i === st.items.length - 1;
        st.open.href = it.url;
        st.overlay.setAttribute('aria-label', it.title || 'Xem ảnh');
        apply(false);
        // Nạp trước ảnh kế bên cho mượt.
        [i - 1, i + 1].forEach(function (j) { if (st.items[j]) { var p = new Image(); p.src = st.items[j].url; } });
    }

    function go(d) {
        if (!st) return;
        var j = st.i + d;
        if (j < 0 || j >= st.items.length) return;
        show(j);
    }

    function close() {
        if (!st) return;
        var s = st;
        st = null;
        s.overlay.remove();
        document.body.style.overflow = s.prevOverflow;
        document.removeEventListener('keydown', onKey, true);
        window.removeEventListener('resize', onResize);
        if (s.lastFocus && s.lastFocus.focus) s.lastFocus.focus();
    }

    function onResize() { if (st) apply(false); }

    function rotate() {
        st.rot += 90;
        st.tx = 0; st.ty = 0;
        apply(true);
    }

    function onKey(e) {
        if (!st) return;
        if (e.key === 'Escape') { e.preventDefault(); close(); return; }
        if (e.key === 'ArrowLeft') { e.preventDefault(); go(-1); return; }
        if (e.key === 'ArrowRight') { e.preventDefault(); go(1); return; }
        if (e.key === '+' || e.key === '=') { e.preventDefault(); zoomTo(st.scale * 1.5, null, null, true); return; }
        if (e.key === '-' || e.key === '_') { e.preventDefault(); zoomTo(st.scale / 1.5, null, null, true); return; }
        if (e.key === '0') { e.preventDefault(); zoomTo(1, null, null, true); return; }
        if (e.key === 'r' || e.key === 'R') { e.preventDefault(); rotate(); return; }
        if (e.key === 'Tab') {
            var f = Array.prototype.filter.call(st.overlay.querySelectorAll('button,a[href]'), function (n) { return !n.disabled && !n.hidden && n.offsetParent !== null; });
            if (!f.length) return;
            var first = f[0], last = f[f.length - 1], act = document.activeElement;
            if (!st.overlay.contains(act)) { e.preventDefault(); first.focus(); }
            else if (e.shiftKey && act === first) { e.preventDefault(); last.focus(); }
            else if (!e.shiftKey && act === last) { e.preventDefault(); first.focus(); }
        }
    }

    // ---------- tương tác con trỏ (chuột + cảm ứng) ----------
    function bindPointers() {
        var stage = st.stage;
        var ptrs = {};          // pointerId -> {x, y}
        var count = 0;
        var panStart = null;    // {x, y, tx, ty}
        var pinch = null;       // {dist, scale}
        var down = null;        // {x, y, t, type} cho nhận biết chạm / vuốt
        var lastTap = null;     // {x, y, t}

        function pair() {
            var a = Object.keys(ptrs).map(function (k) { return ptrs[k]; });
            var dx = a[0].x - a[1].x, dy = a[0].y - a[1].y;
            return { d: Math.sqrt(dx * dx + dy * dy), cx: (a[0].x + a[1].x) / 2, cy: (a[0].y + a[1].y) / 2 };
        }

        stage.addEventListener('pointerdown', function (e) {
            if (e.pointerType === 'mouse' && e.button !== 0) return;
            if (e.target.closest && e.target.closest('button,a')) return;
            ptrs[e.pointerId] = { x: e.clientX, y: e.clientY };
            count++;
            try { stage.setPointerCapture(e.pointerId); } catch (x) { /* bỏ qua */ }
            st.moved = false;
            if (count === 1) {
                down = { x: e.clientX, y: e.clientY, t: Date.now(), type: e.pointerType };
                panStart = { x: e.clientX, y: e.clientY, tx: st.tx, ty: st.ty };
            } else if (count === 2) {
                panStart = null; down = null;
                pinch = { dist: pair().d, scale: st.scale };
            }
        });

        stage.addEventListener('pointermove', function (e) {
            if (!ptrs[e.pointerId]) return;
            ptrs[e.pointerId] = { x: e.clientX, y: e.clientY };
            if (count === 2 && pinch) {
                var p = pair();
                if (pinch.dist > 0) { st.moved = true; zoomTo(pinch.scale * p.d / pinch.dist, p.cx, p.cy, false); }
                return;
            }
            if (count === 1 && down) {
                var dx = e.clientX - down.x, dy = e.clientY - down.y;
                if (Math.abs(dx) > 8 || Math.abs(dy) > 8) st.moved = true;
                if (st.scale > 1 && panStart) {
                    st.dragging = true;
                    st.tx = panStart.tx + (e.clientX - panStart.x);
                    st.ty = panStart.ty + (e.clientY - panStart.y);
                    apply(false);
                }
            }
        });

        function end(e) {
            if (!ptrs[e.pointerId]) return;
            var wasDown = count === 1 ? down : null;
            delete ptrs[e.pointerId];
            count--;
            st.dragging = false;
            if (count < 2) pinch = null;
            if (count === 1) { // còn 1 ngón sau pinch: tiếp tục kéo từ vị trí hiện tại
                var k = Object.keys(ptrs)[0];
                panStart = { x: ptrs[k].x, y: ptrs[k].y, tx: st.tx, ty: st.ty };
                down = null;
            } else {
                panStart = null;
            }
            if (count === 0) down = null;
            apply(false);
            if (e.type === 'pointercancel' || !wasDown) return;
            var dx = e.clientX - wasDown.x, dy = e.clientY - wasDown.y, dt = Date.now() - wasDown.t;
            // Vuốt ngang (chỉ cảm ứng/bút, khi chưa phóng) để chuyển ảnh.
            if (wasDown.type !== 'mouse' && st.scale <= 1.01 && Math.abs(dx) > 50 && Math.abs(dx) > Math.abs(dy) * 1.5 && dt < 700) {
                go(dx < 0 ? 1 : -1);
                lastTap = null;
                return;
            }
            // Chạm nhanh, gần như không di chuyển trên ảnh: nhận biết nhấp đúp.
            if (Math.abs(dx) < 10 && Math.abs(dy) < 10 && dt < 350 && e.target === st.img) {
                var now = Date.now();
                if (lastTap && now - lastTap.t < 320 && Math.abs(e.clientX - lastTap.x) < 30 && Math.abs(e.clientY - lastTap.y) < 30) {
                    lastTap = null;
                    if (st.scale > 1.01) zoomTo(1, null, null, true); else zoomTo(2, e.clientX, e.clientY, true);
                } else {
                    lastTap = { x: e.clientX, y: e.clientY, t: now };
                }
            }
        }
        stage.addEventListener('pointerup', end);
        stage.addEventListener('pointercancel', end);

        stage.addEventListener('wheel', function (e) {
            e.preventDefault();
            var k = Math.exp(-e.deltaY * (e.deltaMode === 1 ? 0.05 : 0.0015));
            zoomTo(st.scale * k, e.clientX, e.clientY, false);
        }, { passive: false });

        // Bấm vào nền (ngoài ảnh, không phải sau khi kéo) để đóng.
        st.overlay.addEventListener('click', function (e) {
            if (st.moved) { st.moved = false; return; }
            if (e.target === st.overlay || e.target === st.stage) close();
        });
    }

    // ---------- dựng giao diện ----------
    function open(items, start) {
        close();
        if (!items.length) return;
        var lastFocus = document.activeElement;
        var overlay = el('div', 'fixed inset-0 z-[120] flex flex-col bg-black/90', { role: 'dialog', 'aria-modal': 'true', 'aria-label': 'Xem ảnh' });

        var bar = el('div', 'flex shrink-0 items-center gap-1 px-2 py-2 text-white sm:px-4');
        var caption = el('p', 'min-w-0 flex-1 truncate px-2 text-sm font-semibold');
        var zout = iconBtn('zout', 'Thu nhỏ');
        var zin = iconBtn('zin', 'Phóng to');
        var rot = iconBtn('rotate', 'Xoay 90°');
        var open_ = el('a', 'inline-flex h-10 shrink-0 items-center gap-1.5 rounded-lg px-2.5 text-xs font-semibold text-white hover:bg-white/15 focus-visible:outline focus-visible:outline-2 focus-visible:outline-white', { target: '_blank', rel: 'noopener', title: 'Mở tab mới', 'aria-label': 'Mở tab mới' });
        open_.innerHTML = svg('ext') + '<span class="hidden sm:inline">Mở tab mới</span>';
        var closeBtn = iconBtn('close', 'Đóng (Esc)');
        [caption, zout, zin, rot, open_, closeBtn].forEach(function (n) { bar.appendChild(n); });

        var stage = el('div', 'relative flex min-h-0 flex-1 items-center justify-center overflow-hidden');
        stage.style.touchAction = 'none';
        var img = el('img', 'block select-none');
        img.draggable = false;
        img.style.maxWidth = '100%';
        img.style.maxHeight = '100%';
        img.style.willChange = 'transform';
        var spin = el('div', 'pointer-events-none absolute inset-0 grid place-items-center');
        spin.innerHTML = '<span style="width:36px;height:36px;border-radius:9999px;border:3px solid rgba(255,255,255,.3);border-top-color:#fff;display:block;animation:wigoLbSpin .8s linear infinite"></span>';
        var err = el('div', 'absolute inset-0 grid place-items-center px-6 text-center text-sm text-white');
        err.hidden = true;
        err.innerHTML = '<p>Không tải được ảnh này. Bạn có thể thử <strong>Mở tab mới</strong> hoặc xem ảnh khác.</p>';
        var navCls = 'absolute top-1/2 z-10 grid h-11 w-11 -translate-y-1/2 place-items-center rounded-full bg-black/55 text-white hover:bg-black/75 disabled:opacity-30 focus-visible:outline focus-visible:outline-2 focus-visible:outline-white';
        var prev = iconBtn('prev', 'Ảnh trước', navCls + ' left-2');
        var next = iconBtn('next', 'Ảnh sau', navCls + ' right-2');
        var counter = el('div', 'pointer-events-none absolute bottom-3 left-1/2 z-10 -translate-x-1/2 rounded-full bg-black/60 px-3 py-1 text-xs font-semibold text-white');
        [img, spin, err, prev, next, counter].forEach(function (n) { stage.appendChild(n); });

        overlay.appendChild(bar);
        overlay.appendChild(stage);

        if (!document.getElementById('wigoLbStyle')) {
            var style = el('style', null, { id: 'wigoLbStyle' });
            style.textContent = '@keyframes wigoLbSpin{to{transform:rotate(360deg)}}';
            document.head.appendChild(style);
        }

        st = {
            items: items, i: 0, scale: 1, tx: 0, ty: 0, rot: 0, token: 0, moved: false, dragging: false,
            overlay: overlay, stage: stage, img: img, spin: spin, err: err, caption: caption, counter: counter,
            prev: prev, next: next, zin: zin, zout: zout, open: open_,
            lastFocus: lastFocus, prevOverflow: document.body.style.overflow
        };

        closeBtn.addEventListener('click', close);
        prev.addEventListener('click', function () { go(-1); });
        next.addEventListener('click', function () { go(1); });
        zin.addEventListener('click', function () { zoomTo(st.scale * 1.5, null, null, true); });
        zout.addEventListener('click', function () { zoomTo(st.scale / 1.5, null, null, true); });
        rot.addEventListener('click', rotate);

        document.body.appendChild(overlay);
        document.body.style.overflow = 'hidden';
        document.addEventListener('keydown', onKey, true);
        window.addEventListener('resize', onResize);
        bindPointers();
        show(Math.max(0, Math.min(items.length - 1, start || 0)));
        closeBtn.focus();
    }

    // ---------- kích hoạt ----------
    function titleOf(a) {
        var t = a.getAttribute('data-viewer-title');
        if (t) return t;
        var im = a.querySelector('img');
        if (im && im.alt) return im.alt;
        return a.getAttribute('title') || a.getAttribute('aria-label') || '';
    }

    document.addEventListener('click', function (e) {
        if (!e.target.closest) return;

        var lb = e.target.closest('[data-lightbox]');
        if (lb) {
            var urls = (lb.getAttribute('data-lightbox') || '').split('|').filter(Boolean);
            if (urls.length) {
                e.preventDefault();
                var title = lb.getAttribute('data-lightbox-title') || '';
                open(urls.map(function (u, i) { return { url: u, title: title + (urls.length > 1 && title ? ' · trang ' + (i + 1) : '') }; }), 0);
            }
            return;
        }

        var a = e.target.closest('a[data-viewer]');
        if (a && a.getAttribute('href')) {
            if (e.defaultPrevented || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
            e.preventDefault();
            var group = a.getAttribute('data-viewer-group');
            var links = [a];
            if (group) {
                links = Array.prototype.filter.call(document.querySelectorAll('a[data-viewer][data-viewer-group]'), function (n) {
                    return n.getAttribute('data-viewer-group') === group && n.getAttribute('href');
                });
            }
            var start = Math.max(0, links.indexOf(a));
            open(links.map(function (n) { return { url: n.getAttribute('href'), title: titleOf(n) }; }), start);
            return;
        }

        var tab = e.target.closest('[data-redact-tabs] [data-tab]');
        if (tab && !tab.disabled) {
            var tg = tab.closest('[data-redact-tabs]');
            var name = tab.getAttribute('data-tab');
            tg.querySelectorAll('[data-tab]').forEach(function (t) {
                var on = t === tab;
                t.setAttribute('aria-selected', on ? 'true' : 'false');
                t.classList.toggle('border-primary', on);
                t.classList.toggle('bg-secondary', on);
                t.classList.toggle('text-primary', on);
                t.classList.toggle('border-primary/10', !on);
                t.classList.toggle('text-muted-foreground', !on);
            });
            tg.querySelectorAll('[data-pane]').forEach(function (p) {
                p.classList.toggle('hidden', p.getAttribute('data-pane') !== name);
            });
        }
    });
})();
