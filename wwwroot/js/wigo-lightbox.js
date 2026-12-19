// Xem ảnh đã che phóng to (lightbox) và chuyển tab "Bản gốc / Bản đã che". Không phụ thuộc thư viện.
// - Phần tử có data-lightbox="url1|url2|..." (và tùy chọn data-lightbox-title) mở lớp phủ cuộn dọc các trang.
// - Khối [data-redact-tabs] chứa nút [data-tab="orig|red"] và vùng [data-pane="orig|red"] để đổi qua lại.
(function () {
    'use strict';

    var overlay = null;
    var lastFocus = null;

    function close() {
        if (!overlay) return;
        overlay.remove();
        overlay = null;
        document.body.style.overflow = '';
        document.removeEventListener('keydown', onKey, true);
        if (lastFocus && lastFocus.focus) lastFocus.focus();
    }

    function onKey(e) {
        if (e.key === 'Escape') { e.preventDefault(); close(); }
    }

    function open(urls, title) {
        close();
        lastFocus = document.activeElement;
        overlay = document.createElement('div');
        overlay.setAttribute('role', 'dialog');
        overlay.setAttribute('aria-modal', 'true');
        overlay.setAttribute('aria-label', title || 'Bản đã che');
        overlay.className = 'fixed inset-0 z-[120] flex flex-col bg-black/80';
        overlay.addEventListener('click', function (e) { if (e.target === overlay || e.target.dataset.lbBody) close(); });

        var bar = document.createElement('div');
        bar.className = 'flex shrink-0 items-center justify-between gap-3 px-4 py-3 text-white';
        var label = document.createElement('p');
        label.className = 'min-w-0 truncate text-sm font-semibold';
        label.textContent = (title || 'Bản đã che') + (urls.length > 1 ? ' · ' + urls.length + ' trang' : '');
        var btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'rounded-lg border border-white/30 px-3 py-1.5 text-xs font-semibold hover:bg-white/10';
        btn.textContent = 'Đóng (Esc)';
        btn.addEventListener('click', close);
        bar.appendChild(label);
        bar.appendChild(btn);

        var body = document.createElement('div');
        body.dataset.lbBody = '1';
        body.className = 'min-h-0 flex-1 overflow-y-auto px-3 pb-6';
        var inner = document.createElement('div');
        inner.className = 'mx-auto flex max-w-3xl flex-col gap-4';
        urls.forEach(function (u, i) {
            var fig = document.createElement('figure');
            fig.className = 'm-0';
            var img = document.createElement('img');
            img.src = u;
            img.alt = 'Bản đã che, trang ' + (i + 1);
            img.className = 'w-full rounded-lg bg-white object-contain';
            fig.appendChild(img);
            if (urls.length > 1) {
                var cap = document.createElement('figcaption');
                cap.className = 'mt-1 text-center text-[11px] text-white/70';
                cap.textContent = 'Trang ' + (i + 1) + '/' + urls.length;
                fig.appendChild(cap);
            }
            inner.appendChild(fig);
        });
        body.appendChild(inner);

        overlay.appendChild(bar);
        overlay.appendChild(body);
        document.body.appendChild(overlay);
        document.body.style.overflow = 'hidden';
        document.addEventListener('keydown', onKey, true);
        btn.focus();
    }

    document.addEventListener('click', function (e) {
        var trigger = e.target.closest ? e.target.closest('[data-lightbox]') : null;
        if (trigger) {
            var urls = (trigger.getAttribute('data-lightbox') || '').split('|').filter(Boolean);
            if (urls.length) {
                e.preventDefault();
                open(urls, trigger.getAttribute('data-lightbox-title'));
            }
            return;
        }
        var tab = e.target.closest ? e.target.closest('[data-redact-tabs] [data-tab]') : null;
        if (tab && !tab.disabled) {
            var group = tab.closest('[data-redact-tabs]');
            var name = tab.getAttribute('data-tab');
            group.querySelectorAll('[data-tab]').forEach(function (t) {
                var on = t === tab;
                t.setAttribute('aria-selected', on ? 'true' : 'false');
                t.classList.toggle('border-primary', on);
                t.classList.toggle('bg-secondary', on);
                t.classList.toggle('text-primary', on);
                t.classList.toggle('border-primary/10', !on);
                t.classList.toggle('text-muted-foreground', !on);
            });
            group.querySelectorAll('[data-pane]').forEach(function (p) {
                p.classList.toggle('hidden', p.getAttribute('data-pane') !== name);
            });
        }
    });
})();
