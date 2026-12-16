/*
 * WIGO · câu trả lời tra cứu sổ Thu · Chi.
 * Renders a LedgerAnswer ({ text, groups[], suggestions[] }) from /Portal/{id}/Ask or /api/Chat:
 *   "Quà tặng trẻ em: 12.400.000₫, gồm 8 khoản — Xem chi tiết" → list → "Xem bằng chứng" → image viewer.
 */
(function () {
    function money(v) { return new Intl.NumberFormat('vi-VN').format(v) + '₫'; }
    function el(tag, cls, text) { var e = document.createElement(tag); if (cls) e.className = cls; if (text !== undefined) e.textContent = text; return e; }
    function icons() { if (window.wigoIcons) wigoIcons(); }

    // ------------------------------------------------------------------ evidence viewer
    var viewer, state = { items: [], index: 0, title: '' };

    function ensureViewer() {
        if (viewer) return viewer;
        viewer = document.createElement('dialog');
        viewer.id = 'wigoEvidenceViewer';
        viewer.className = 'fixed inset-0 m-auto h-[min(92vh,860px)] w-[min(96vw,980px)] max-w-none overflow-hidden rounded-2xl border-0 bg-[#18122a] p-0 text-white shadow-2xl backdrop:bg-black/70';
        viewer.innerHTML =
            '<div class="flex h-full flex-col">' +
            '  <div class="flex items-center justify-between gap-3 border-b border-white/10 px-4 py-3">' +
            '    <div class="min-w-0"><p data-ev-title class="truncate text-sm font-semibold"></p><p data-ev-sub class="mt-0.5 text-[11px] text-white/60"></p></div>' +
            '    <div class="flex shrink-0 items-center gap-1"><a data-ev-open target="_blank" rel="noopener" class="grid h-9 w-9 place-items-center rounded-lg hover:bg-white/10" title="Mở ảnh gốc"><i data-lucide="external-link" class="size-4"></i></a>' +
            '    <button type="button" data-ev-close class="grid h-9 w-9 place-items-center rounded-lg hover:bg-white/10" aria-label="Đóng"><i data-lucide="x" class="size-4"></i></button></div>' +
            '  </div>' +
            '  <div class="relative flex min-h-0 flex-1 items-center justify-center bg-black/30 p-3" data-ev-stage></div>' +
            '  <div class="flex items-center justify-between gap-3 border-t border-white/10 px-4 py-3">' +
            '    <button type="button" data-ev-prev class="flex items-center gap-1 rounded-lg px-3 py-2 text-xs font-semibold hover:bg-white/10"><i data-lucide="chevron-left" class="size-4"></i> Trước</button>' +
            '    <p data-ev-count class="text-xs text-white/60"></p>' +
            '    <button type="button" data-ev-next class="flex items-center gap-1 rounded-lg px-3 py-2 text-xs font-semibold hover:bg-white/10">Sau <i data-lucide="chevron-right" class="size-4"></i></button>' +
            '  </div>' +
            '</div>';
        document.body.appendChild(viewer);
        viewer.querySelector('[data-ev-close]').onclick = function () { viewer.close(); };
        viewer.querySelector('[data-ev-prev]').onclick = function () { show(state.index - 1); };
        viewer.querySelector('[data-ev-next]').onclick = function () { show(state.index + 1); };
        viewer.addEventListener('click', function (e) { if (e.target === viewer) viewer.close(); });
        viewer.addEventListener('keydown', function (e) { if (e.key === 'ArrowLeft') show(state.index - 1); if (e.key === 'ArrowRight') show(state.index + 1); });
        return viewer;
    }

    function show(i) {
        var n = state.items.length;
        if (!n) return;
        state.index = (i + n) % n;
        var item = state.items[state.index], stage = viewer.querySelector('[data-ev-stage]');
        viewer.querySelector('[data-ev-title]').textContent = state.title;
        viewer.querySelector('[data-ev-sub]').textContent = item.label + (item.isPdf ? ' · PDF' : '');
        viewer.querySelector('[data-ev-count]').textContent = (state.index + 1) + ' / ' + n;
        viewer.querySelector('[data-ev-prev]').style.visibility = n > 1 ? 'visible' : 'hidden';
        viewer.querySelector('[data-ev-next]').style.visibility = n > 1 ? 'visible' : 'hidden';
        var open = viewer.querySelector('[data-ev-open]');
        stage.innerHTML = '';
        if (!item.url) {
            open.style.display = 'none';
            stage.appendChild(el('p', 'max-w-sm text-center text-sm text-white/70', 'Bản ghi mẫu chưa có ảnh gốc. Chứng từ thật sẽ hiển thị tại đây sau khi thành viên tải lên.'));
            return;
        }
        open.style.display = '';
        open.href = item.url;
        if (item.isPdf) {
            var frame = el('iframe', 'h-full w-full rounded-lg bg-white');
            frame.src = item.url; frame.title = item.label;
            stage.appendChild(frame);
        } else {
            var img = el('img', 'max-h-full max-w-full rounded-lg object-contain');
            img.src = item.url; img.alt = item.label;
            img.onerror = function () { stage.innerHTML = ''; stage.appendChild(el('p', 'text-sm text-white/70', 'Không tải được ảnh chứng từ.')); };
            stage.appendChild(img);
        }
    }

    function openEvidence(title, items, start) {
        ensureViewer();
        state = { items: items || [], index: 0, title: title };
        if (typeof viewer.showModal === 'function') viewer.showModal(); else viewer.setAttribute('open', '');
        show(start || 0);
        icons();
    }

    // ------------------------------------------------------------------ answer
    function itemRow(item, opts) {
        var li = el('li', 'px-3 py-2.5');
        var top = el('div', 'flex items-start justify-between gap-3');
        var left = el('div', 'min-w-0');
        var title = document.createElement(opts.admin ? 'a' : 'span');
        title.className = 'block truncate text-[12px] font-semibold text-brand-ink' + (opts.admin ? ' hover:text-primary hover:underline' : '');
        title.textContent = item.title;
        if (opts.admin) title.href = item.detailUrl;
        left.appendChild(title);
        left.appendChild(el('span', 'mt-0.5 block text-[10px] text-muted-foreground', item.code + ' · ' + item.date + (item.vendor && item.vendor !== '—' ? ' · ' + item.vendor : '') + (opts.admin ? ' · ' + item.statusLabel : '')));
        top.appendChild(left);
        top.appendChild(el('strong', 'money shrink-0 text-[12px] ' + (item.isIncome ? 'text-success' : 'text-brand-ink'), (item.isIncome ? '+' : '−') + money(item.amount)));
        li.appendChild(top);

        (item.invoices || []).forEach(function (line) {
            li.appendChild(el('p', 'mt-1 text-[10px] leading-4 text-muted-foreground', line));
        });

        (item.flags || []).forEach(function (f) {
            li.appendChild(el('p', 'mt-1.5 rounded-md bg-warning-soft px-2 py-1 text-[10px] leading-4 text-warning', '⚠ ' + f));
        });

        var actions = el('div', 'mt-1.5 flex flex-wrap items-center gap-2');
        if (item.noEvidence) {
            actions.appendChild(el('span', 'rounded-md bg-muted px-2 py-1 text-[10px] font-semibold text-muted-foreground', 'Không có chứng từ · nhập tay'));
        } else if (item.evidence && item.evidence.length) {
            var btn = el('button', 'inline-flex items-center gap-1 rounded-md border border-primary/15 bg-secondary/60 px-2 py-1 text-[10px] font-semibold text-primary hover:bg-secondary');
            btn.type = 'button';
            btn.innerHTML = '<i data-lucide="file-check-2" class="size-3"></i> Xem bằng chứng (' + item.evidence.length + ')';
            btn.onclick = function () { openEvidence(item.code + ' · ' + item.title, item.evidence, 0); };
            actions.appendChild(btn);
        }
        var link = el('a', 'text-[10px] font-semibold text-muted-foreground hover:text-primary', opts.admin ? 'Mở giao dịch →' : 'Trang chi tiết →');
        link.href = item.detailUrl;
        if (!opts.admin) link.target = '_blank';
        actions.appendChild(link);
        li.appendChild(actions);
        return li;
    }

    function render(container, answer, opts) {
        opts = opts || {};
        var wrap = el('div', 'space-y-2.5');
        if (answer.text) wrap.appendChild(el('p', 'whitespace-pre-line', answer.text));
        (answer.groups || []).forEach(function (g, gi) {
            var card = el('div', 'overflow-hidden rounded-xl border border-primary/10 bg-card text-left');
            var head = el('button', 'flex w-full items-center justify-between gap-2 px-3 py-2.5 text-left transition hover:bg-secondary/40');
            head.type = 'button';
            head.innerHTML = '<span class="min-w-0"><strong class="block truncate text-[12px] text-brand-ink"></strong><span class="money mt-0.5 block text-[11px] text-muted-foreground"></span></span><span class="flex shrink-0 items-center gap-1 text-[11px] font-semibold text-primary"><span data-label>Xem chi tiết</span><i data-lucide="chevron-down" class="size-3.5 transition"></i></span>';
            head.querySelector('strong').textContent = g.label;
            head.querySelector('.money').textContent = (g.isIncome ? '+' : '') + money(g.total) + ', gồm ' + g.count + ' khoản';
            var list = el('ul', 'hidden divide-y border-t border-primary/10 bg-white/60');
            g.items.forEach(function (item) { list.appendChild(itemRow(item, opts)); });
            head.onclick = function () {
                var open = list.classList.toggle('hidden') === false;
                head.querySelector('[data-label]').textContent = open ? 'Thu gọn' : 'Xem chi tiết';
                head.querySelector('svg, i').classList.toggle('rotate-180', open);
            };
            card.appendChild(head);
            card.appendChild(list);
            wrap.appendChild(card);
            if (gi === 0 && (answer.groups.length === 1)) head.onclick();
        });
        container.appendChild(wrap);
        icons();
        return wrap;
    }

    // ------------------------------------------------------------------ floating chat (public portal)
    function mount(opts) {
        var panel = document.getElementById(opts.panel), log = document.getElementById(opts.log), form = document.getElementById(opts.form), input = document.getElementById(opts.input);
        function bubble(cls, node) { var b = el('div', cls); if (typeof node === 'string') b.textContent = node; else if (node) b.appendChild(node); log.appendChild(b); log.scrollTop = log.scrollHeight; return b; }
        async function ask(q) {
            q = (q || '').trim();
            if (!q) return;
            input.value = '';
            bubble('ml-auto w-fit max-w-[85%] rounded-xl bg-primary px-3 py-2 text-xs leading-5 text-white', q);
            var typing = bubble('flex w-fit items-center gap-1.5 rounded-xl border bg-[#fbfaf8] px-3 py-2.5', null);
            typing.innerHTML = '<span class="h-1.5 w-1.5 animate-bounce rounded-full bg-primary/40"></span><span class="h-1.5 w-1.5 animate-bounce rounded-full bg-primary/60 [animation-delay:.1s]"></span><span class="h-1.5 w-1.5 animate-bounce rounded-full bg-primary/80 [animation-delay:.2s]"></span>';
            try {
                var res = await fetch(opts.endpoint + '?q=' + encodeURIComponent(q));
                var data = await res.json();
                typing.remove();
                var b = bubble('max-w-[95%] rounded-xl bg-brand-lavender/65 p-3 text-xs leading-5 text-brand-ink', null);
                render(b, data, { admin: false });
                log.scrollTop = log.scrollHeight;
            } catch (e) {
                typing.remove();
                bubble('max-w-[90%] rounded-xl bg-danger-soft p-3 text-xs text-destructive', 'Không kết nối được máy chủ. Vui lòng thử lại.');
            }
        }
        form.addEventListener('submit', function (e) { e.preventDefault(); ask(input.value); });
        panel.querySelectorAll('[data-ask]').forEach(function (b) { b.addEventListener('click', function () { ask(b.getAttribute('data-ask')); }); });
        if (opts.mic) {
            var mic = document.getElementById(opts.mic);
            mic.addEventListener('click', function () {
                if (!window.wigoVoice) return;
                mic.classList.add('animate-pulse', 'text-destructive');
                wigoVoice.listen({
                    onInterim: function (t) { input.value = t; },
                    onResult: function (t) { ask(t); },
                    onEnd: function () { mic.classList.remove('animate-pulse', 'text-destructive'); }
                });
            });
        }
        return { ask: ask };
    }

    window.wigoLedger = { render: render, openEvidence: openEvidence, mount: mount, money: money };
})();
