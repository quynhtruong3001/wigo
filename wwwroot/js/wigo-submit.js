// Form nộp giao dịch (Views/Expenses/Create.cshtml): giao dịch chứa NHIỀU hóa đơn (1w23).
// Mỗi file hóa đơn là một thẻ có kết quả OCR và ô riêng; ảnh chuyển khoản chỉ đọc số tiền + ngày.
// Giá trị từ server truyền qua window.WIGO_SUBMIT (đặt trong Create.cshtml): projectId, draftId, activities, categories, prefill, urls.
// Không có bước build: file chạy thẳng trong trình duyệt. Chữ hiển thị bằng tiếng Việt có dấu.
(function () {
    'use strict';

    var cfg = window.WIGO_SUBMIT || {};
    var form = document.getElementById('memberForm');
    if (!form) return;
    var URLS = cfg.urls || {};
    var PROJECT_ID = cfg.projectId;
    var draftId = cfg.draftId || '';
    var restoring = draftId !== '';
    var activities = cfg.activities || { chi: [], thu: [] };
    var categories = cfg.categories || [];

    var MAX_FILES = 20;                      // mỗi vùng tải (hóa đơn / chuyển khoản)
    var MAX_PIXELS = 3000000, MAX_BYTES = 1.5 * 1024 * 1024, JPEG_QUALITY = 0.85;
    var MAX_OCR_REQUEST_BYTES = 30 * 1024 * 1024; // server giới hạn 40 MB mỗi lần gọi OCR
    var LEGACY_KEYS = ['vendor', 'date', 'time', 'amount', 'invoice']; // ô cấp giao dịch cũ, chỉ dùng khi không có thẻ hóa đơn
    var TRACKED = ['vendor', 'date', 'amount', 'invoiceNumber'];       // ô thẻ có độ tin cậy AI (phải xác nhận khi < 85%)

    var inputs = { invoice: document.getElementById('invoice-upload'), transfer: document.getElementById('transfer-upload') };
    var cards = [];        // thẻ hóa đơn, đúng thứ tự thêm vào
    var transfers = [];    // ảnh chuyển khoản
    var nextId = 1, tokenSeq = 0;
    var inflight = new Set();
    var confirmed = {};    // xác nhận ô cấp giao dịch (category, funding, và các ô cũ khi không có thẻ)
    var confs = {};
    var manualMode = false, reviewInit = false, legacyInit = false, reviewShown = false;
    var recipientTouched = false;
    var autosaveOn = false, saveTimer = null, saving = false, savePending = false;

    function $(id) { return document.getElementById(id); }
    function type() { return $('txType').value; }
    function label() { return type() === 'thu' ? 'khoản thu' : 'khoản chi'; }
    function icons() { if (window.wigoIcons) wigoIcons(); }
    function toast(title, text, kind) { if (window.wigoToast) wigoToast(title, text, kind || 'warning'); }
    function csrf() { return form.querySelector('input[name="__RequestVerificationToken"]').value; }
    function short(name) { return window.wigoShortName ? wigoShortName(name) : name; }
    function pad(n) { return (n < 10 ? '0' : '') + n; }
    function money(v) { return new Intl.NumberFormat('vi-VN').format(v) + '₫'; }
    function plainMoney(v) { return new Intl.NumberFormat('vi-VN').format(v); }
    function parseMoney(v) { return Number(String(v || '').replace(/[^0-9]/g, '')) || 0; }
    function todayVn() { return new Date().toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric' }); }
    function toVnDate(v) {
        if (!v) return '';
        var m = /^(\d{4})-(\d{2})-(\d{2})/.exec(v);
        return m ? m[3] + '/' + m[2] + '/' + m[1] : v;
    }
    function parseVnDate(v) { // dd/mm/yyyy hoặc yyyy-mm-dd -> Date (giờ địa phương) hoặc null
        v = String(v || '').trim();
        var m = /^(\d{1,2})\/(\d{1,2})\/(\d{4})$/.exec(v), y, mo, d;
        if (m) { d = +m[1]; mo = +m[2]; y = +m[3]; }
        else if ((m = /^(\d{4})-(\d{2})-(\d{2})/.exec(v))) { y = +m[1]; mo = +m[2]; d = +m[3]; }
        else return null;
        var dt = new Date(y, mo - 1, d);
        return dt.getFullYear() === y && dt.getMonth() === mo - 1 && dt.getDate() === d ? dt : null;
    }
    function isoDate(dt) { return dt.getFullYear() + '-' + pad(dt.getMonth() + 1) + '-' + pad(dt.getDate()); }
    function isFuture(dt) { var now = new Date(); return dt > new Date(now.getFullYear(), now.getMonth(), now.getDate() + 1); }
    function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
    function isImage(f) { return /^image\//i.test(f.type); }
    function isPdf(f) { return f.type === 'application/pdf' || /\.pdf$/i.test(f.name); }
    function fileCount() { return cards.length + transfers.length; }
    function allItems() { return cards.concat(transfers); }

    // ------------------------------------------------------------------ loại giao dịch
    function setType(t) {
        $('txType').value = t;
        var base = 'rounded-lg px-4 py-2.5 text-sm font-semibold transition ';
        $('tabChi').className = base + (t === 'chi' ? 'bg-card text-primary shadow-sm' : 'text-muted-foreground');
        $('tabThu').className = base + (t === 'thu' ? 'bg-success-soft text-success shadow-sm' : 'text-muted-foreground');
        document.querySelectorAll('[data-label-chi]').forEach(function (el) { el.textContent = el.dataset['label' + (t === 'thu' ? 'Thu' : 'Chi')]; });
        var select = $('activity');
        select.innerHTML = activities[t].map(function (a) { return '<option>' + esc(a) + '</option>'; }).join('');
        var purpose = $('purpose');
        purpose.value = purpose.dataset['default' + (t === 'thu' ? 'Thu' : 'Chi')];
        document.querySelectorAll('[data-type-label]').forEach(function (el) { el.textContent = label(); });
        refreshButton();
    }

    // ------------------------------------------------------------------ SHA-256 + thu nhỏ ảnh
    // Hash do trình duyệt tính chỉ để bỏ file chọn trùng và để server ghép thẻ với file (server tự băm lại file nhận được).
    async function fingerprint(file) {
        if (!window.crypto || !crypto.subtle) return file.name + ':' + file.size + ':' + file.lastModified;
        var digest = await crypto.subtle.digest('SHA-256', await file.arrayBuffer());
        return Array.from(new Uint8Array(digest), function (b) { return b.toString(16).padStart(2, '0'); }).join('');
    }
    // Thu nhỏ ảnh lớn TRƯỚC khi băm/đọc/lưu nháp/nộp: file sau nén thay luôn file gốc nên mọi bước dùng cùng một dãy byte
    // (khóa bộ đệm OCR và bước đối chiếu lúc nộp đều là SHA-256 của file). Giới hạn theo TỔNG ĐIỂM ẢNH: w*h > 3.000.000 thì co theo sqrt(3.000.000 / (w*h)).
    // Ảnh nhỏ giữ nguyên byte; PDF, GIF, SVG không đụng tới.
    async function shrinkImage(file) {
        if (!/^image\/(jpeg|png|webp)$/i.test(file.type) || typeof createImageBitmap !== 'function') return file;
        var bmp = null;
        try {
            try { bmp = await createImageBitmap(file, { imageOrientation: 'from-image' }); }
            catch (e1) { bmp = await createImageBitmap(file); }
            var pixels = bmp.width * bmp.height;
            if (pixels <= MAX_PIXELS && file.size <= MAX_BYTES) return file;
            var scale = pixels > MAX_PIXELS ? Math.sqrt(MAX_PIXELS / pixels) : 1;
            var w = Math.max(1, Math.round(bmp.width * scale)), h = Math.max(1, Math.round(bmp.height * scale));
            var canvas = document.createElement('canvas');
            canvas.width = w; canvas.height = h;
            var ctx = canvas.getContext('2d');
            ctx.fillStyle = '#fff'; ctx.fillRect(0, 0, w, h); // PNG/WebP trong suốt -> nền trắng khi sang JPEG
            ctx.drawImage(bmp, 0, 0, w, h);
            var blob = await new Promise(function (resolve) { canvas.toBlob(resolve, 'image/jpeg', JPEG_QUALITY); });
            if (!blob || (scale === 1 && blob.size >= file.size)) return file; // không nhỏ hơn thì giữ nguyên
            var name = file.name.replace(/\.[^.\/\\]+$/, '') + '.jpg';
            return new File([blob], name, { type: 'image/jpeg', lastModified: file.lastModified });
        } catch (e) { return file; }
        finally { if (bmp && bmp.close) bmp.close(); }
    }

    // ------------------------------------------------------------------ danh sách file (hai input thật nằm trong form để POST)
    function syncInputs() {
        [['invoice', cards], ['transfer', transfers]].forEach(function (p) {
            var dt = new DataTransfer();
            // File đã lưu vào nháp trên server không gửi lại theo form; server ghép ảnh nháp khi nộp.
            p[1].forEach(function (x) { if (!x.server) dt.items.add(x.file); });
            inputs[p[0]].files = dt.files;
        });
    }
    function showLimitNote(text) {
        var el = $('fileLimitNote');
        el.textContent = text || ''; el.classList.toggle('hidden', !text);
    }
    function showDuplicateNote(names) {
        var warn = $('duplicateWarning');
        if (names.length) {
            warn.querySelector('span').textContent = names.join(', ') + ' trùng hoàn toàn với file đã chọn trong lần nộp này nên chỉ giữ một bản.';
            warn.classList.remove('hidden'); warn.classList.add('flex');
            toast('Bỏ file chọn trùng', 'Chỉ giữ một bản của các file giống hệt nhau.');
        } else { warn.classList.add('hidden'); warn.classList.remove('flex'); }
    }
    function newItem(kind, file, hash) {
        var it = { id: nextId++, kind: kind, file: file, hash: hash, state: 'pending', token: 0, msg: '', removed: false, url: null };
        if (kind === 'invoice') { it.confirmed = {}; it.ai = {}; it.open = false; it.desc = ''; }
        else { it.amount = null; it.date = ''; it.conf = 0; }
        it.url = (isImage(file) || isPdf(file)) ? URL.createObjectURL(file) : null;
        return it;
    }

    async function addFiles(kind, files) {
        var list = kind === 'transfer' ? transfers : cards;
        var known = new Set();
        allItems().forEach(function (x) { known.add(x.hash); });
        var room = Math.max(0, MAX_FILES - list.length);
        var overflow = Math.max(0, files.length - room);
        if (overflow) {
            files = files.slice(0, room);
            var note = 'Mỗi vùng tối đa ' + MAX_FILES + ' file; đã bỏ ' + overflow + ' file cuối.';
            showLimitNote(note);
            toast('Quá số file cho phép', note);
        } else showLimitNote('');
        var badge = $('fileCountBadge'), dupes = [], added = [];
        for (var i = 0; i < files.length; i++) {
            if (isImage(files[i])) badge.textContent = 'Đang nén ảnh…';
            var f = await shrinkImage(files[i]);
            var h = await fingerprint(f);
            if (known.has(h)) { dupes.push(short(f.name)); continue; }
            known.add(h);
            var it = newItem(kind, f, h);
            list.push(it); added.push(it);
            renderItem(it);
        }
        showDuplicateNote(dupes);
        afterListChange();
        if (added.length) runOcr(added);
        if (autosaveOn) scheduleSave(0);
    }

    function afterListChange() {
        syncInputs();
        renderBoxes();
        refreshButton();
        refreshCounts();
        refreshDuplicates();
        refreshTotals();
    }

    function renderBoxes() {
        [['invoice', cards], ['transfer', transfers]].forEach(function (p) {
            var input = inputs[p[0]], list = p[1], n = list.length;
            var box = input.closest('[data-upload-box]');
            box.className = 'group grid min-h-40 place-items-center rounded-2xl border border-dashed p-4 text-center transition-all hover:-translate-y-0.5 hover:border-primary/50 hover:bg-secondary/30 ' + (n ? 'border-primary/35 bg-secondary/45' : 'border-primary/16 bg-white/60');
            box.querySelector('[data-upload-title]').textContent = n ? n + (p[0] === 'invoice' ? ' hóa đơn' : ' ảnh chuyển khoản') : input.dataset.label;
            var detailEl = box.querySelector('[data-upload-detail]');
            detailEl.textContent = n ? list.slice(-2).map(function (x) { return short(x.file.name); }).join(' · ') : input.dataset.detail;
            detailEl.title = n ? list.slice(-2).map(function (x) { return x.file.name; }).join(' · ') : '';
            var icon = box.querySelector('[data-upload-icon]');
            icon.innerHTML = '<i data-lucide="' + (n ? 'circle-check' : icon.dataset.icon) + '"></i>';
        });
        icons();
    }
    function refreshButton() {
        var n = fileCount(), btn = $('readBtn');
        btn.disabled = n === 0;
        btn.querySelector('span').textContent = n ? 'Kiểm tra ' + n + ' chứng từ' : 'Kiểm tra chứng từ';
        $('fileCountBadge').textContent = n ? n + ' file' : 'Tối đa 20 file mỗi vùng';
        var none = $('noFileWarning');
        none.classList.toggle('hidden', n > 0); none.classList.toggle('flex', n === 0);
        var reading = allItems().filter(function (x) { return x.state === 'reading' || x.state === 'pending'; }).length;
        var prog = $('ocrProgress');
        prog.textContent = !n ? '' : reading ? 'Đang đọc ' + reading + '/' + n + ' chứng từ…' : 'Đã đọc xong ' + n + ' chứng từ.';
    }
    function refreshCounts() {
        $('invCount').textContent = cards.length;
        $('trCount').textContent = transfers.length;
        $('processedCount').textContent = fileCount();
        $('invoiceEmpty').classList.toggle('hidden', cards.length > 0);
    }

    ['invoice', 'transfer'].forEach(function (kind) {
        var input = inputs[kind];
        input.addEventListener('change', function () {
            var files = Array.prototype.slice.call(input.files);
            input.value = '';
            syncInputs();
            addFiles(kind, files);
        });
        var box = input.closest('[data-upload-box]');
        ['dragenter', 'dragover'].forEach(function (ev) { box.addEventListener(ev, function (e) { e.preventDefault(); box.classList.add('border-primary'); }); });
        ['dragleave', 'drop'].forEach(function (ev) { box.addEventListener(ev, function () { box.classList.remove('border-primary'); }); });
        box.addEventListener('drop', function (e) {
            e.preventDefault();
            var accept = (input.getAttribute('accept') || '').toLowerCase();
            var files = Array.prototype.slice.call((e.dataTransfer && e.dataTransfer.files) || []).filter(function (f) {
                return /^image\//i.test(f.type) || (accept.indexOf('pdf') >= 0 && isPdf(f));
            });
            if (files.length) addFiles(kind, files);
        });
    });
    $('addInvoiceBtn').addEventListener('click', function () { inputs.invoice.click(); });
    $('addTransferBtn').addEventListener('click', function () { inputs.transfer.click(); });

    // ------------------------------------------------------------------ OCR theo từng file
    // Một lần gọi batch cho các file mới (server đọc song song tối đa 5). Kết quả ghép lại theo thứ tự gửi; gói tin trả về cho thẻ đã xóa,
    // đã đổi ảnh hoặc đã được đọc lại (token khác) bị bỏ qua nên không bao giờ ghi nhầm vào thẻ khác.
    function track(promise) {
        inflight.add(promise);
        promise.then(function () { inflight.delete(promise); refreshButton(); }, function () { inflight.delete(promise); });
        return promise;
    }
    function runOcr(items) {
        items = items.filter(function (it) { return !it.removed; });
        if (!items.length) return Promise.resolve();
        var jobs = items.map(function (it) { it.state = 'reading'; it.msg = ''; it.token = ++tokenSeq; renderState(it); return { it: it, token: it.token }; });
        refreshButton();
        var chunks = [], cur = [], size = 0;
        jobs.forEach(function (j) {
            if (cur.length && (cur.length >= MAX_FILES || size + j.it.file.size > MAX_OCR_REQUEST_BYTES)) { chunks.push(cur); cur = []; size = 0; }
            cur.push(j); size += j.it.file.size;
        });
        if (cur.length) chunks.push(cur);
        var chain = chunks.reduce(function (p, chunk) { return p.then(function () { return ocrChunk(chunk); }); }, Promise.resolve());
        return track(chain);
    }
    async function ocrChunk(chunk) {
        chunk = chunk.filter(function (j) { return j.it.token === j.token && !j.it.removed; });
        if (!chunk.length) return;
        var res = null, data = null, results = null, failMsg = '';
        try {
            var body = new FormData();
            chunk.forEach(function (j) { body.append('files', j.it.file); });
            body.append('__RequestVerificationToken', csrf());
            res = await fetch(URLS.ocr, { method: 'POST', body: body });
            try { data = await res.json(); } catch (je) { data = null; }
            if (res.ok && data && data.items) results = data.items;
            else failMsg = res.status === 429 ? 'Đọc quá nhiều lần trong một phút, hãy bấm “Đọc lại” sau ít phút.'
                : (data && data.message) || 'Chưa đọc được chứng từ, vui lòng nhập thủ công.';
        } catch (e) { failMsg = 'Lỗi kết nối khi đọc chứng từ, bấm “Đọc lại” hoặc nhập thủ công.'; }
        if (failMsg) toast('Chưa đọc được chứng từ', failMsg);
        chunk.forEach(function (j, i) {
            if (j.it.token !== j.token || j.it.removed) return; // thẻ đã xóa / đổi ảnh / đọc lại trong lúc chờ: bỏ kết quả cũ
            applyOcr(j.it, results ? results[i] : null, failMsg);
        });
        refreshButton();
        refreshTotals();
        if (autosaveOn) scheduleSave();
    }
    function applyOcr(it, r, failMsg) {
        var ok = !!(r && r.success && !r.isFallback);
        it.state = ok ? 'done' : 'error';
        it.msg = ok ? '' : failMsg || (r && r.message) || 'Chưa đọc được tự động, hãy nhập tay.';
        if (it.kind === 'invoice') applyCardOcr(it, ok ? r : {}, ok);
        else {
            it.amount = ok && r.totalAmount ? Number(r.totalAmount) : null;
            it.date = ok ? toVnDate(r.transactionDate) : '';
            it.conf = ok ? (r.amountConfidence || 0) : 0;
        }
        renderState(it);
    }
    function reread(it) {
        if (it.kind === 'invoice') resetCardFields(it);
        runOcr([it]);
    }

    // ------------------------------------------------------------------ thẻ hóa đơn
    function fieldHtml(key, text, extra) {
        extra = extra || {};
        return '<div class="space-y-1.5' + (extra.wide ? ' sm:col-span-2 lg:col-span-1' : '') + '" data-cfield="' + key + '"><div class="flex items-center justify-between gap-2"><label class="label">' + text +
            '</label><span data-cconf class="text-[10px] font-semibold"></span></div><input data-cf="' + key + '" class="input' + (extra.bold ? ' font-semibold' : '') + '"' +
            (extra.ph ? ' placeholder="' + extra.ph + '"' : '') + (extra.mode ? ' inputmode="' + extra.mode + '"' : '') + (extra.max ? ' maxlength="' + extra.max + '"' : '') + ' /></div>';
    }
    function actBtn(act, icon, text, cls) {
        return '<button type="button" data-act="' + act + '" class="btn btn-ghost btn-sm ' + (cls || '') + '"><i data-lucide="' + icon + '"></i> <span>' + text + '</span></button>';
    }
    function buildCard(card) {
        var art = document.createElement('article');
        art.className = 'soft-card p-4 sm:p-5';
        art.setAttribute('data-card', card.id);
        art.innerHTML =
            '<div class="flex items-start gap-3">' +
                '<button type="button" data-act="view" data-thumb class="grid h-16 w-16 shrink-0 place-items-center overflow-hidden rounded-xl border border-primary/10 bg-secondary text-xs font-bold text-primary" aria-label="Xem ảnh lớn"></button>' +
                '<div class="min-w-0 flex-1">' +
                    '<div class="flex flex-wrap items-center justify-between gap-2"><p data-name class="min-w-0 truncate text-sm font-semibold text-brand-ink"></p><span data-status class="badge badge-outline rounded-full text-[10px]"></span></div>' +
                    '<p data-ocrmsg class="mt-1 hidden text-[11px] leading-5 text-warning [overflow-wrap:anywhere]"></p>' +
                    '<div class="mt-2 flex flex-wrap gap-1">' + actBtn('view', 'eye', 'Xem ảnh') + actBtn('replace', 'image', 'Đổi ảnh') + actBtn('reread', 'refresh-cw', 'Đọc lại') +
                        actBtn('toggle', 'chevrons-up-down', 'Chi tiết') + actBtn('remove', 'trash-2', 'Xóa', 'text-destructive') + '</div>' +
                '</div>' +
            '</div>' +
            '<div class="mt-4 grid gap-3 sm:grid-cols-2 lg:grid-cols-3">' +
                fieldHtml('vendor', 'Người bán') + fieldHtml('taxCode', 'Mã số thuế', { mode: 'numeric', max: 20 }) + fieldHtml('invoiceSymbol', 'Ký hiệu', { max: 20, ph: '1C24TAA' }) +
                fieldHtml('invoiceNumber', 'Số hóa đơn') + fieldHtml('date', 'Ngày hóa đơn', { ph: 'dd/mm/yyyy' }) + fieldHtml('amount', 'Tổng tiền', { bold: true, ph: '690.000₫', mode: 'numeric' }) +
            '</div>' +
            '<div data-dup class="mt-3 hidden items-start justify-between gap-3 rounded-xl bg-warning-soft p-3 text-[11px] leading-5 text-warning" role="alert"><span data-dup-text class="min-w-0 [overflow-wrap:anywhere]"></span><button type="button" data-act="dupdel" class="btn btn-outline btn-sm shrink-0"><i data-lucide="trash-2"></i> <span>Xóa thẻ thứ hai</span></button></div>' +
            '<div data-details class="mt-4 hidden border-t pt-4">' +
                '<div class="flex items-end justify-between"><div><label class="label">Chi tiết sản phẩm</label><p class="mt-1 text-[11px] text-muted-foreground">Bạn có thể sửa tên hoặc số lượng nếu chưa chính xác.</p></div><button type="button" data-act="additem" class="btn btn-ghost btn-sm"><i data-lucide="plus"></i> Thêm dòng</button></div>' +
                '<div class="mt-3 overflow-hidden rounded-lg border"><div class="ui-table-wrap"><table class="ui-table"><thead class="bg-[#faf9f7]"><tr><th class="px-4">Sản phẩm</th><th class="text-right">SL</th><th class="px-4 text-right">Thành tiền</th></tr></thead><tbody data-items></tbody></table></div></div>' +
                '<div class="mt-4 grid gap-3 sm:grid-cols-3">' +
                    '<div class="space-y-1.5"><label class="label">Tạm tính (trước giảm giá)</label><input data-cf="subtotal" class="input" inputmode="numeric" placeholder="Không có" /></div>' +
                    '<div class="space-y-1.5"><label class="label">Giảm giá</label><input data-cf="discount" class="input" inputmode="numeric" placeholder="Không có" /></div>' +
                    '<div class="space-y-1.5"><label class="label">Ghi chú giảm giá</label><input data-cf="discountNote" maxlength="200" class="input" placeholder="Ví dụ: Giảm 10%" /></div>' +
                '</div>' +
                '<p class="mt-2 text-[11px] leading-5 text-muted-foreground">“Tổng tiền” ở trên là số cuối cùng đã trả, sau khi trừ giảm giá.</p>' +
                '<div data-mismatch role="alert" class="mt-3 hidden items-start gap-2 rounded-xl bg-warning-soft p-3 text-[11px] leading-5 text-warning"><i data-lucide="triangle-alert" class="mt-0.5 size-[15px] shrink-0"></i><span class="min-w-0 [overflow-wrap:anywhere]"></span></div>' +
            '</div>';
        card.el = art;
        art.querySelector('[data-name]').textContent = short(card.file.name);
        art.querySelector('[data-name]').title = card.file.name;
        fillThumb(card);
        $('invoiceCards').appendChild(art);
        addItemRow(card, { name: '', quantity: 1, unitPrice: 0 });
        return art;
    }
    function fillThumb(it) {
        var holder = it.el.querySelector('[data-thumb]');
        holder.replaceChildren();
        if (isImage(it.file) && it.url) {
            var img = document.createElement('img');
            img.src = it.url; img.alt = it.file.name; img.className = 'h-full w-full object-cover';
            holder.appendChild(img);
        } else holder.textContent = isPdf(it.file) ? 'PDF' : 'FILE';
    }
    function buildTransfer(t) {
        var div = document.createElement('div');
        div.className = 'flex items-start gap-3 rounded-2xl border border-primary/10 bg-card p-3';
        div.setAttribute('data-transfer', t.id);
        div.innerHTML =
            '<button type="button" data-act="view" data-thumb class="grid h-14 w-14 shrink-0 place-items-center overflow-hidden rounded-xl border border-primary/10 bg-secondary text-xs font-bold text-primary" aria-label="Xem ảnh lớn"></button>' +
            '<div class="min-w-0 flex-1"><p data-name class="truncate text-xs font-semibold text-brand-ink"></p>' +
                '<p data-status class="mt-0.5 text-[11px] text-muted-foreground"></p>' +
                '<div class="mt-1 flex flex-wrap gap-1">' + actBtn('view', 'eye', 'Xem') + actBtn('replace', 'image', 'Đổi') + actBtn('reread', 'refresh-cw', 'Đọc lại') + actBtn('remove', 'trash-2', 'Xóa', 'text-destructive') + '</div></div>';
        t.el = div;
        div.querySelector('[data-name]').textContent = short(t.file.name);
        div.querySelector('[data-name]').title = t.file.name;
        fillThumb(t);
        $('transferList').appendChild(div);
    }
    function renderItem(it) {
        if (it.kind === 'invoice') buildCard(it); else buildTransfer(it);
        renderState(it);
        icons();
    }

    function cardInput(card, key) { return card.el.querySelector('[data-cf="' + key + '"]'); }
    function cardVal(card, key) { var i = cardInput(card, key); return i ? i.value.trim() : ''; }
    function cardAmount(card) { return parseMoney(cardVal(card, 'amount')); }

    function renderState(it) {
        if (!it.el) return;
        var st = it.state, el = it.el;
        if (it.kind === 'transfer') {
            var line = el.querySelector('[data-status]');
            if (st === 'reading' || st === 'pending') line.textContent = 'Đang đọc…';
            else if (st === 'error') line.textContent = 'Chưa đọc được số tiền';
            else line.textContent = (it.amount ? money(it.amount) : 'Không thấy số tiền') + (it.date ? ' · ' + it.date : '');
            line.className = 'mt-0.5 text-[11px] ' + (st === 'error' ? 'text-warning' : 'text-muted-foreground');
            el.querySelector('[data-act=reread]').disabled = st === 'reading';
            return;
        }
        var badge = el.querySelector('[data-status]');
        var spec = st === 'reading' || st === 'pending' ? ['Đang đọc…', 'border-primary/20 bg-secondary text-primary', 'loader-circle']
            : st === 'error' ? ['Lỗi · nhập tay', 'border-warning/25 bg-warning-soft text-warning', 'triangle-alert']
            : ['Đã đọc', 'border-success/20 bg-success-soft text-success', 'circle-check'];
        badge.className = 'badge badge-outline rounded-full text-[10px] ' + spec[1];
        badge.innerHTML = '<i data-lucide="' + spec[2] + '" class="size-3' + (spec[2] === 'loader-circle' ? ' animate-spin' : '') + '"></i> ' + spec[0];
        var msg = el.querySelector('[data-ocrmsg]');
        msg.textContent = it.msg || ''; msg.classList.toggle('hidden', !it.msg);
        el.querySelector('[data-act=reread]').disabled = st === 'reading';
        el.querySelectorAll('input[data-cf]').forEach(function (i) { i.disabled = st === 'reading'; });
        icons();
    }

    // Đặt một ô thẻ có độ tin cậy AI: dưới 85% thì bắt người nộp tích "đã đối chiếu".
    function setCardField(card, key, value, confidence) {
        var wrap = card.el.querySelector('[data-cfield="' + key + '"]');
        var input = wrap.querySelector('input');
        if (value !== undefined && value !== null) input.value = value;
        input.dataset.aiValue = confidence > 0 ? input.value : '';
        var caution = confidence < 85;
        var conf = wrap.querySelector('[data-cconf]');
        conf.className = 'text-[10px] font-semibold ' + (caution ? 'text-warning' : 'text-success');
        conf.textContent = confidence + '% · ' + (caution ? 'Vui lòng kiểm tra lại' : 'Tin cậy cao');
        var old = wrap.querySelector('[data-cconfirm]');
        if (old) old.remove();
        input.classList.toggle('border-[#dcb55f]', caution);
        delete card.confirmed[key];
        card.ai[key] = confidence;
        if (caution) {
            card.confirmed[key] = false;
            var lbl = document.createElement('label');
            lbl.setAttribute('data-cconfirm', '');
            lbl.className = 'flex cursor-pointer items-center gap-2 text-[11px] font-medium text-warning';
            lbl.innerHTML = '<input type="checkbox" class="accent-primary" />Tôi đã đối chiếu với ảnh gốc';
            lbl.querySelector('input').addEventListener('change', function (e) { card.confirmed[key] = e.target.checked; refreshConfirm(); if (autosaveOn) scheduleSave(); });
            wrap.appendChild(lbl);
        }
    }
    function setPlain(card, key, value) { var i = cardInput(card, key); if (i) i.value = value || ''; }

    function resetCardFields(card) {
        card.el.querySelectorAll('input[data-cf]').forEach(function (i) { i.value = ''; i.dataset.aiValue = ''; i.classList.remove('border-[#dcb55f]'); });
        card.el.querySelectorAll('[data-cconfirm]').forEach(function (x) { x.remove(); });
        card.el.querySelectorAll('[data-cconf]').forEach(function (x) { x.textContent = ''; });
        card.confirmed = {}; card.ai = {}; card.desc = '';
        card.el.querySelector('[data-items]').innerHTML = '';
        addItemRow(card, { name: '', quantity: 1, unitPrice: 0 });
    }
    function applyCardOcr(card, r, ok) {
        resetCardFields(card);
        setCardField(card, 'vendor', r.merchantName || '', ok ? (r.merchantConfidence || 0) : 0);
        setCardField(card, 'date', toVnDate(r.transactionDate) || todayVn(), r.transactionDate ? (r.dateConfidence || 0) : 0);
        setCardField(card, 'amount', r.totalAmount ? money(r.totalAmount) : '', ok ? (r.amountConfidence || 0) : 0);
        setCardField(card, 'invoiceNumber', r.invoiceNumber || '', ok ? (r.invoiceConfidence || 0) : 0);
        setPlain(card, 'taxCode', r.taxCode); setPlain(card, 'invoiceSymbol', r.invoiceSymbol);
        card.desc = r.suggestedDescription || '';
        var tbody = card.el.querySelector('[data-items]');
        if ((r.items || []).length) { tbody.innerHTML = ''; r.items.forEach(function (it) { addItemRow(card, it); }); }
        setPlain(card, 'subtotal', r.subtotal ? money(r.subtotal) : '');
        setPlain(card, 'discount', r.discountAmount ? money(r.discountAmount) : '');
        setPlain(card, 'discountNote', r.discountAmount ? (r.discountNote || '') : '');
        cardInput(card, 'discount').dataset.aiValue = cardInput(card, 'discount').value;
        refreshCardMismatch(card);
    }

    function addItemRow(card, item) {
        var tr = document.createElement('tr');
        tr.innerHTML = '<td class="px-4 text-xs font-medium"><input class="w-full bg-transparent outline-none" data-item="name"></td><td class="text-right text-xs"><input class="w-12 bg-transparent text-right outline-none" data-item="quantity" inputmode="numeric"></td><td class="money px-4 text-right text-xs font-semibold"><input class="w-28 bg-transparent text-right font-semibold outline-none" data-item="total"></td>';
        tr.querySelector('[data-item=name]').value = item.name || '';
        tr.querySelector('[data-item=quantity]').value = item.quantity || 1;
        tr.querySelector('[data-item=total]').value = item.total !== undefined ? item.total : money((item.quantity || 1) * (item.unitPrice || 0));
        card.el.querySelector('[data-items]').appendChild(tr);
        return tr;
    }
    function cardItems(card) {
        var items = [];
        card.el.querySelectorAll('[data-items] tr').forEach(function (tr) {
            var name = tr.querySelector('[data-item=name]').value.trim();
            var qty = Math.max(1, parseMoney(tr.querySelector('[data-item=quantity]').value));
            var total = parseMoney(tr.querySelector('[data-item=total]').value);
            if (name) items.push({ name: name, quantity: qty, unitPrice: Math.round(total / qty) });
        });
        return items;
    }
    // Cảnh báo (không chặn gửi): tổng các món trừ giảm giá lệch tổng tiền của thẻ.
    function refreshCardMismatch(card) {
        var box = card.el.querySelector('[data-mismatch]');
        var sum = 0, count = 0;
        card.el.querySelectorAll('[data-items] tr').forEach(function (tr) {
            if (!tr.querySelector('[data-item=name]').value.trim()) return;
            count++; sum += parseMoney(tr.querySelector('[data-item=total]').value);
        });
        var discount = parseMoney(cardVal(card, 'discount')), total = cardAmount(card);
        var bad = count > 0 && total > 0 && sum - discount !== total;
        box.classList.toggle('hidden', !bad); box.classList.toggle('flex', bad);
        if (bad) box.querySelector('span').textContent = 'Tổng các món ' + money(sum) + (discount ? ' trừ giảm giá ' + money(discount) : '') + ' = ' + money(sum - discount) + ', khác tổng tiền ' + money(total) + '. Hãy kiểm tra lại món, giảm giá hoặc tổng tiền; vẫn có thể gửi, người phụ trách sẽ thấy cảnh báo.';
    }

    // Hai thẻ cùng số hóa đơn (và cùng MST + ký hiệu khi cả hai thẻ đều có): cảnh báo trên cả hai, kèm nút xóa thẻ thứ hai.
    function normNumber(s) { return String(s || '').toLowerCase().replace(/[^a-z0-9]/g, '').replace(/^0+/, ''); }
    function refreshDuplicates() {
        var groups = [];
        cards.forEach(function (c) {
            var num = normNumber(cardVal(c, 'invoiceNumber'));
            if (!num) return;
            var tax = cardVal(c, 'taxCode').toLowerCase(), sym = cardVal(c, 'invoiceSymbol').toLowerCase();
            var g = groups.find(function (x) {
                if (x.num !== num) return false;
                if (x.tax && tax && x.tax !== tax) return false;
                if (x.sym && sym && x.sym !== sym) return false;
                return true;
            });
            if (g) g.cards.push(c); else groups.push({ num: num, tax: tax, sym: sym, cards: [c] });
        });
        cards.forEach(function (c) {
            var box = c.el.querySelector('[data-dup]');
            var g = groups.find(function (x) { return x.cards.length > 1 && x.cards.indexOf(c) >= 0; });
            c.dupTarget = g ? g.cards[1].id : null;
            box.classList.toggle('hidden', !g); box.classList.toggle('flex', !!g);
            if (g) box.querySelector('[data-dup-text]').textContent = 'Hai thẻ có cùng số hóa đơn — có phải cùng một hóa đơn? (' + g.cards.map(function (x) { return short(x.file.name); }).join(' và ') + ')';
        });
    }

    // Tổng giao dịch = tổng tiền các thẻ; khoảng ngày; dòng so khớp chuyển khoản.
    function fmtDM(d) { return pad(d.getDate()) + '/' + pad(d.getMonth() + 1); }
    function fmtFull(d) { return fmtDM(d) + '/' + d.getFullYear(); }
    function dateRangeText(dates) {
        if (!dates.length) return '—';
        var min = dates[0], max = dates[0];
        dates.forEach(function (d) { if (d < min) min = d; if (d > max) max = d; });
        if (min.getTime() === max.getTime()) return fmtFull(min);
        return (min.getFullYear() === max.getFullYear() ? fmtDM(min) : fmtFull(min)) + ' – ' + fmtFull(max);
    }
    function useCards() { return !manualMode && cards.length > 0; }
    function refreshTotals() {
        var multi = useCards();
        $('legacyFields').classList.toggle('hidden', multi);
        $('multiSummary').classList.toggle('hidden', !multi);
        if (!multi && !manualMode && reviewShown && !legacyInit) initLegacy();
        var total = 0, dates = [];
        cards.forEach(function (c) { total += cardAmount(c); var d = parseVnDate(cardVal(c, 'date')); if (d) dates.push(d); });
        if (multi) {
            form.Amount.value = total ? money(total) : '';
            $('multiTotal').textContent = money(total);
            $('multiRange').textContent = dateRangeText(dates);
        }
        var line = $('transferLine');
        line.classList.toggle('hidden', manualMode || transfers.length === 0);
        if (transfers.length && !manualMode) {
            var base = multi ? total : parseMoney(form.Amount.value);
            var allKnown = transfers.every(function (t) { return t.amount > 0; });
            var sum = transfers.reduce(function (s, t) { return s + (t.amount > 0 ? t.amount : 0); }, 0);
            var text = 'Chuyển khoản: ' + transfers.map(function (t) { return t.amount > 0 ? plainMoney(t.amount) : '?'; }).join(' + ') + (transfers.length > 1 && allKnown ? ' = ' + plainMoney(sum) : '');
            var cls = 'text-muted-foreground';
            if (allKnown && base > 0) {
                if (sum === base) { text += ' ✓'; cls = 'text-success'; }
                else { text += ' ✗ (lệch ' + plainMoney(Math.abs(sum - base)) + '₫ so với ' + (multi ? 'tổng hóa đơn' : 'số tiền giao dịch') + ' ' + plainMoney(base) + '₫)'; cls = 'text-warning'; }
            }
            line.className = 'mt-3 text-xs font-semibold ' + cls;
            line.textContent = text;
        }
        refreshConfirm();
    }

    // ------------------------------------------------------------------ thao tác trên thẻ / ảnh chuyển khoản
    var pendingUndo = null, undoTimer = null;
    function finalizeUndo() {
        clearTimeout(undoTimer);
        if (pendingUndo && pendingUndo.it.url && pendingUndo.it.removed) URL.revokeObjectURL(pendingUndo.it.url);
        pendingUndo = null;
        $('undoBar').classList.add('hidden');
    }
    function removeItem(it) {
        finalizeUndo();
        var list = it.kind === 'transfer' ? transfers : cards;
        var idx = list.indexOf(it);
        if (idx < 0) return;
        list.splice(idx, 1);
        it.removed = true; it.token = ++tokenSeq; // kết quả OCR đang bay về cho thẻ này sẽ bị bỏ
        it.el.remove();
        pendingUndo = { it: it, idx: idx };
        $('undoText').textContent = 'Đã xóa ' + (it.kind === 'transfer' ? 'ảnh chuyển khoản' : 'hóa đơn') + ' ' + short(it.file.name);
        $('undoBar').classList.remove('hidden');
        undoTimer = setTimeout(finalizeUndo, 5000);
        afterListChange();
        if (autosaveOn) scheduleSave(0);
    }
    function undoRemove() {
        if (!pendingUndo) return;
        var it = pendingUndo.it, list = it.kind === 'transfer' ? transfers : cards;
        clearTimeout(undoTimer);
        it.removed = false;
        delete it.server; // bản nháp có thể đã xóa file này trên server: tải lại ở lần lưu kế tiếp
        list.splice(Math.min(pendingUndo.idx, list.length), 0, it);
        var holder = it.kind === 'transfer' ? $('transferList') : $('invoiceCards');
        var next = holder.children[pendingUndo.idx];
        holder.insertBefore(it.el, next || null);
        pendingUndo = null;
        $('undoBar').classList.add('hidden');
        if (it.state === 'reading' || it.state === 'pending') runOcr([it]);
        afterListChange();
        if (autosaveOn) scheduleSave(0);
    }
    $('undoBtn').addEventListener('click', undoRemove);

    function viewItem(it) {
        if (!it.url) return;
        var box = $('lightboxBody');
        box.replaceChildren();
        var node;
        if (isImage(it.file)) { node = document.createElement('img'); node.className = 'max-h-[85vh] max-w-[92vw] rounded-xl bg-white object-contain'; node.alt = it.file.name; }
        else { node = document.createElement('iframe'); node.className = 'h-[85vh] w-[min(900px,92vw)] rounded-xl bg-white'; node.title = it.file.name; }
        node.src = it.url;
        box.appendChild(node);
        var lb = $('lightbox');
        lb.classList.remove('hidden'); lb.classList.add('grid');
    }
    function closeLightbox() {
        var lb = $('lightbox');
        lb.classList.add('hidden'); lb.classList.remove('grid');
        $('lightboxBody').replaceChildren();
    }
    $('lightbox').addEventListener('click', function (e) { if (e.target === this || e.target.closest('[data-close]')) closeLightbox(); });
    document.addEventListener('keydown', function (e) { if (e.key === 'Escape' && !$('lightbox').classList.contains('hidden')) closeLightbox(); });

    // Đổi ảnh: giữ vị trí thẻ, thay file, xóa ô cũ rồi đọc lại.
    var replaceTarget = null;
    var replaceInput = $('replaceInput');
    function replaceItem(it) { replaceTarget = it; replaceInput.accept = it.kind === 'transfer' ? 'image/*' : 'image/*,.pdf,application/pdf'; replaceInput.click(); }
    replaceInput.addEventListener('change', async function () {
        var target = replaceTarget, file = replaceInput.files && replaceInput.files[0];
        replaceInput.value = ''; replaceTarget = null;
        if (!target || !file || target.removed) return;
        var f = await shrinkImage(file), h = await fingerprint(f);
        if (target.removed) return;
        if (allItems().some(function (x) { return x !== target && x.hash === h; })) { toast('File trùng', 'File này đã có ở một thẻ khác nên không đổi.'); return; }
        if (target.url) URL.revokeObjectURL(target.url);
        target.file = f; target.hash = h; target.url = (isImage(f) || isPdf(f)) ? URL.createObjectURL(f) : null;
        delete target.server; // file nháp cũ bị xóa khỏi nháp ở lần lưu kế tiếp
        target.el.querySelector('[data-name]').textContent = short(f.name);
        target.el.querySelector('[data-name]').title = f.name;
        fillThumb(target);
        if (target.kind === 'invoice') resetCardFields(target); else { target.amount = null; target.date = ''; }
        syncInputs(); renderBoxes(); refreshDuplicates();
        runOcr([target]);
        refreshTotals();
        if (autosaveOn) scheduleSave(0);
    });

    $('invoiceCards').addEventListener('click', function (e) { onItemClick(e, cards, '[data-card]', 'card'); });
    $('transferList').addEventListener('click', function (e) { onItemClick(e, transfers, '[data-transfer]', 'transfer'); });
    function onItemClick(e, list, sel, attr) {
        var btn = e.target.closest('[data-act]');
        if (!btn) return;
        var holder = btn.closest(sel);
        if (!holder) return;
        var it = list.find(function (x) { return String(x.id) === holder.getAttribute('data-' + attr); });
        if (!it) return;
        var act = btn.getAttribute('data-act');
        if (act === 'view') viewItem(it);
        else if (act === 'replace') replaceItem(it);
        else if (act === 'reread') reread(it);
        else if (act === 'remove') removeItem(it);
        else if (act === 'toggle') {
            it.open = !it.open;
            it.el.querySelector('[data-details]').classList.toggle('hidden', !it.open);
        } else if (act === 'additem') { addItemRow(it, { name: '', quantity: 1, unitPrice: 0 }); }
        else if (act === 'dupdel') {
            var target = cards.find(function (x) { return x.id === it.dupTarget; });
            if (target) removeItem(target);
        }
    }
    $('invoiceCards').addEventListener('input', function (e) {
        var t = e.target, holder = t.closest('[data-card]');
        if (!holder) return;
        var card = cards.find(function (x) { return String(x.id) === holder.getAttribute('data-card'); });
        if (!card) return;
        var key = t.getAttribute('data-cf');
        if (key && card.confirmed[key] !== undefined) { // sửa ô AI chưa chắc chắn: phải xác nhận lại
            card.confirmed[key] = false;
            var cb = t.closest('[data-cfield]').querySelector('[data-cconfirm] input');
            if (cb) cb.checked = false;
        }
        if (key === 'invoiceNumber' || key === 'taxCode' || key === 'invoiceSymbol') refreshDuplicates();
        refreshCardMismatch(card);
        refreshTotals();
    });

    // ------------------------------------------------------------------ bước 2 (kiểm tra)
    function setField(name, value, confidence) { // ô cấp giao dịch (chỉ dùng khi không có thẻ hóa đơn + hạng mục / nguồn)
        var wrap = form.querySelector('[data-field="' + name + '"]');
        var input = wrap.querySelector('input');
        if (value !== undefined && value !== null && value !== '') input.value = value;
        input.dataset.aiValue = confidence > 0 ? input.value : '';
        var caution = confidence < 85;
        confs[name] = confidence;
        var conf = wrap.querySelector('[data-conf]');
        conf.className = 'text-[10px] font-semibold ' + (caution ? 'text-warning' : 'text-success');
        conf.textContent = confidence + '% · ' + (caution ? 'Vui lòng kiểm tra lại' : 'Tin cậy cao');
        var box = wrap.querySelector('[data-confirm]');
        if (box) box.remove();
        input.classList.toggle('border-[#dcb55f]', caution);
        delete confirmed[name];
        if (caution) {
            confirmed[name] = false;
            var lbl = document.createElement('label');
            lbl.setAttribute('data-confirm', '');
            lbl.className = 'flex cursor-pointer items-center gap-2 text-[11px] font-medium text-warning';
            lbl.innerHTML = '<input type="checkbox" class="accent-primary" />Tôi đã đối chiếu với ảnh gốc';
            lbl.querySelector('input').addEventListener('change', function (e) { confirmed[name] = e.target.checked; refreshConfirm(); });
            input.addEventListener('input', function () { if (confirmed[name] !== undefined) { confirmed[name] = false; lbl.querySelector('input').checked = false; refreshConfirm(); } });
            wrap.appendChild(lbl);
        }
    }

    function refreshConfirm() {
        if (manualMode) { refreshManual(); return; }
        var multi = cards.length > 0, missing = 0;
        cards.forEach(function (c) { Object.keys(c.confirmed).forEach(function (k) { if (!c.confirmed[k]) missing++; }); });
        Object.keys(confirmed).forEach(function (k) {
            if (multi && LEGACY_KEYS.indexOf(k) >= 0) return; // ô cấp giao dịch cũ bị ẩn khi có thẻ
            if (!confirmed[k]) missing++;
        });
        var reading = allItems().some(function (x) { return x.state === 'reading' || x.state === 'pending'; });
        var reason = '';
        if (reading) reason = 'Đang đọc chứng từ, vui lòng chờ xong rồi gửi.';
        else if (multi && cards.some(function (c) { return cardAmount(c) <= 0; })) reason = 'Mỗi hóa đơn cần có tổng tiền lớn hơn 0.';
        else if (!multi && !parseMoney(form.Amount.value)) reason = 'Số tiền phải lớn hơn 0.';
        $('confirmCounter').textContent = 'Cần xác nhận ' + missing + ' mục';
        $('confirmCounter').classList.remove('hidden');
        var warn = $('confirmWarning');
        var show = missing > 0 || reason !== '';
        warn.classList.toggle('hidden', !show); warn.classList.toggle('flex', show);
        warn.querySelector('span').textContent = missing > 0 ? 'Vui lòng kiểm tra lại và xác nhận các trường có độ tin cậy dưới 85%.' : reason;
        $('sendBtn').disabled = show;
        var catOk = confirmed.category === undefined || confirmed.category;
        var g = $('guardCategory');
        g.textContent = catOk ? 'Đã xác nhận' : 'Cần xác nhận';
        g.className = 'mt-1 text-[11px] font-semibold ' + (catOk ? 'text-success' : 'text-warning');
        refreshBudget();
    }
    function refreshBudget() {
        var name = form.Category.value, amount = parseMoney(form.Amount.value);
        var cat = categories.find(function (c) { return c.name === name; });
        var over = type() === 'chi' && cat && amount > cat.left;
        var g = $('guardBudget');
        g.textContent = over ? 'Vượt hạn mức hạng mục' : 'Còn trong hạn mức';
        g.className = 'mt-1 text-[11px] font-semibold ' + (over ? 'text-warning' : 'text-success');
    }

    // ---- ô cấp giao dịch cũ (không có thẻ hóa đơn: chỉ ảnh chuyển khoản hoặc nhập tay) ----
    function itemRow(item) {
        var tr = document.createElement('tr');
        tr.innerHTML = '<td class="px-4 text-xs font-medium"><input class="w-full bg-transparent outline-none" data-item="name"></td><td class="text-right text-xs"><input class="w-12 bg-transparent text-right outline-none" data-item="quantity" inputmode="numeric"></td><td class="money px-4 text-right text-xs font-semibold"><input class="w-28 bg-transparent text-right font-semibold outline-none" data-item="total"></td>';
        tr.querySelector('[data-item=name]').value = item.name || '';
        tr.querySelector('[data-item=quantity]').value = item.quantity || 1;
        tr.querySelector('[data-item=total]').value = money((item.quantity || 1) * (item.unitPrice || 0));
        $('itemRows').appendChild(tr);
    }
    function addItem() { itemRow({ name: '', quantity: 1, unitPrice: 0 }); }
    function collectItems() {
        var items = [];
        document.querySelectorAll('#itemRows tr').forEach(function (tr) {
            var name = tr.querySelector('[data-item=name]').value.trim();
            var qty = Math.max(1, parseMoney(tr.querySelector('[data-item=quantity]').value));
            var total = parseMoney(tr.querySelector('[data-item=total]').value);
            if (name) items.push({ name: name, quantity: qty, unitPrice: Math.round(total / qty) });
        });
        return JSON.stringify(items);
    }
    function refreshMismatch() {
        var box = $('itemsMismatchWarning');
        var sum = 0, count = 0;
        document.querySelectorAll('#itemRows tr').forEach(function (tr) {
            if (!tr.querySelector('[data-item=name]').value.trim()) return;
            count++; sum += parseMoney(tr.querySelector('[data-item=total]').value);
        });
        var discount = parseMoney(form.DiscountAmount.value), total = parseMoney(form.Amount.value);
        var bad = count > 0 && total > 0 && sum - discount !== total;
        box.classList.toggle('hidden', !bad); box.classList.toggle('flex', bad);
        if (bad) box.querySelector('span').textContent = 'Tổng các món ' + money(sum) + (discount ? ' trừ giảm giá ' + money(discount) : '') + ' = ' + money(sum - discount) + ', khác tổng tiền ' + money(total) + '. Hãy kiểm tra lại món, giảm giá hoặc tổng tiền; vẫn có thể gửi, người phụ trách sẽ thấy cảnh báo.';
    }
    $('itemRows').addEventListener('input', refreshMismatch);
    form.DiscountAmount.addEventListener('input', refreshMismatch);

    // Điền ô cấp giao dịch cũ từ ảnh chuyển khoản (chỉ số tiền + ngày); người nộp tự nhập nơi bán, số hóa đơn nếu cần.
    function initLegacy() {
        legacyInit = true;
        var known = transfers.filter(function (t) { return t.amount > 0; });
        var sum = known.reduce(function (s, t) { return s + t.amount; }, 0);
        var allKnown = transfers.length > 0 && known.length === transfers.length;
        var dates = transfers.map(function (t) { return parseVnDate(t.date); }).filter(Boolean);
        var latest = dates.length ? dates.reduce(function (a, b) { return a > b ? a : b; }) : null;
        var minConf = known.length ? Math.min.apply(null, known.map(function (t) { return t.conf || 0; })) : 0;
        setField('vendor', '', 0);
        setField('date', latest ? fmtFull(latest) : (form.TransactionDate.value || todayVn()), latest ? 85 : 0);
        setField('time', '', 0);
        setField('amount', sum ? money(sum) : '', allKnown ? minConf : 0);
        setField('invoice', '', 0);
        if (!document.querySelectorAll('#itemRows tr').length) addItem();
        refreshMismatch();
    }
    function initReview() {
        reviewInit = true;
        var guess = categories.length ? categories[0].name : '';
        var text = ($('purpose').value + ' ' + (cards.length ? cards[0].desc : '')).toLowerCase();
        categories.forEach(function (c) { if (c.name.toLowerCase().split(/[ &,]+/).some(function (w) { return w.length > 3 && text.indexOf(w) !== -1; })) guess = c.name; });
        if (type() === 'thu') guess = $('activity').value;
        setField('category', guess, 81);
        setField('funding', form.FundingSource.value, form.FundingSource.value ? 90 : 0);
    }

    function showReview() {
        reviewShown = true;
        $('stepSubmit').classList.add('hidden');
        $('stepReview').classList.remove('hidden');
        icons();
        window.scrollTo(0, 0);
    }
    async function read() {
        if (!fileCount()) return;
        var pend = Array.from(inflight);
        if (pend.length) {
            var overlay = $('processingOverlay');
            $('processingLabel').textContent = 'Đang đọc nốt các chứng từ cho ' + label();
            overlay.classList.remove('hidden'); overlay.classList.add('grid');
            try { await Promise.all(pend); } catch (e) { /* trạng thái lỗi đã hiển thị trên thẻ */ }
            overlay.classList.add('hidden'); overlay.classList.remove('grid');
        }
        setMode(false);
        reviewShown = true;
        if (!reviewInit) initReview();
        if (!cards.length && !legacyInit) initLegacy();
        refreshCounts();
        refreshTotals();
        showReview();
        autosaveOn = true; scheduleSave(300);
    }
    function back() {
        $('stepReview').classList.add('hidden');
        $('stepSubmit').classList.remove('hidden');
        window.scrollTo(0, 0);
    }

    // ---- "Không có minh chứng": nhập tay (giữ nguyên như trước) ----
    function setMode(manual) {
        manualMode = manual;
        if (!manual) { var d = $('guardDup'); d.textContent = 'Không phát hiện'; d.className = 'mt-1 text-[11px] font-semibold text-success'; }
        $('noEvidence').value = manual ? 'true' : 'false';
        $('manualPanel').classList.toggle('hidden', !manual);
        $('ocrPanel').classList.toggle('hidden', manual);
        $('txCard').classList.toggle('lg:col-span-2', !manual);
        $('manualBadge').classList.toggle('hidden', !manual);
        $('ocrBadge').classList.toggle('hidden', manual);
        $('reviewTitle').textContent = manual ? 'Nhập tay' : 'Kiểm tra thông tin';
        $('reviewLead').textContent = manual ? 'Không có chứng từ — điền thông tin. Người phụ trách sẽ thấy lý do bạn ghi.' : 'Kiểm tra từng hóa đơn và xác nhận các trường dưới 85% trước khi gửi.';
        $('backBtn').textContent = manual ? 'Quay lại' : 'Đổi chứng từ';
        $('confirmCounter').classList.toggle('hidden', manual);
        $('legacyFields').classList.toggle('hidden', !manual && cards.length > 0);
        $('multiSummary').classList.toggle('hidden', manual || cards.length === 0);
    }
    function manual() {
        setMode(true);
        confirmed = {};
        form.querySelectorAll('[data-confirm]').forEach(function (x) { x.remove(); });
        form.querySelectorAll('[data-conf]').forEach(function (x) { x.textContent = ''; });
        form.querySelectorAll('[data-field] input').forEach(function (x) { x.classList.remove('border-[#dcb55f]'); });
        if (!form.TransactionDate.value) form.TransactionDate.value = todayVn();
        if (!document.querySelectorAll('#itemRows tr').length) addItem();
        var sup = $('voiceSupport');
        sup.textContent = window.wigoVoice && wigoVoice.supported ? 'Giọng nói: sẵn sàng' : 'Trình duyệt chưa hỗ trợ giọng nói';
        refreshManual();
        refreshTotals();
        showReview();
        autosaveOn = true; scheduleSave(300);
    }
    function reason(value) {
        var box = $('noEvidenceReason');
        if (value && value !== 'other') box.value = value;
        if (value === 'other') { box.value = ''; box.focus(); }
        refreshManual();
    }
    function refreshManual() {
        var ok = parseMoney(form.Amount.value) > 0
            && $('noEvidenceReason').value.trim().length > 2
            && $('commitment').checked
            && $('purpose').value.trim().length > 0;
        $('sendBtn').disabled = !ok;
        var warn = $('confirmWarning');
        warn.classList.toggle('hidden', ok); warn.classList.toggle('flex', !ok);
        warn.querySelector('span').textContent = 'Cần có tổng tiền, nội dung, lý do không có chứng từ và xác nhận cam kết.';
        var inBudget = categories.some(function (c) { return c.name === form.Category.value; });
        var g = $('guardCategory');
        g.textContent = type() === 'thu' ? 'Khoản thu' : inBudget ? 'Thuộc ngân sách' : 'Ngoài danh sách hạng mục';
        g.className = 'mt-1 text-[11px] font-semibold ' + (type() === 'thu' || inBudget ? 'text-success' : 'text-warning');
        var d = $('guardDup');
        d.textContent = 'Người phụ trách sẽ đối chiếu';
        d.className = 'mt-1 text-[11px] font-semibold text-warning';
        refreshBudget();
    }
    function chip(text, value) {
        if (!value) return '';
        var el = document.createElement('span');
        el.className = 'rounded-full border border-primary/15 bg-card px-2.5 py-1 text-[10px] font-semibold text-brand-ink';
        el.textContent = text + ': ' + value;
        return el.outerHTML;
    }
    function fill(name, value) {
        if (!value) return;
        var el = form.elements[name];
        el.value = value;
        el.dispatchEvent(new Event('input', { bubbles: true }));
    }
    function voice() {
        if (!window.wigoVoice) return;
        var big = $('voiceBig'), state = $('voiceState');
        big.classList.add('animate-pulse', 'bg-destructive');
        state.textContent = 'Đang nghe… nói xong sẽ tự dừng';
        wigoVoice.listen({
            onInterim: function (t) { $('voiceTranscript').textContent = t; },
            onResult: function (t) {
                $('voiceTranscript').textContent = t;
                var r = wigoVoice.parseSentence(t, { categories: categories.map(function (c) { return c.name; }) });
                if (r.type !== type()) setType(r.type);
                if (r.purpose) $('purpose').value = r.purpose;
                fill('Vendor', r.vendor);
                fill('Amount', r.amount ? money(r.amount) : '');
                fill('TransactionDate', r.date);
                fill('TransactionTime', r.time);
                fill('Category', r.category);
                fill('RecipientName', r.recipient || r.vendor);
                $('voiceParsed').innerHTML = [chip('Nội dung', r.purpose), chip('Số tiền', r.amount ? money(r.amount) : ''), chip('Nơi mua', r.vendor), chip('Ngày', r.date), chip('Giờ', r.time), chip('Hạng mục', r.category), chip('Người nhận', r.recipient)].join('');
                if (!r.amount) toast('Chưa nghe rõ số tiền', 'Bạn có thể nói riêng ở ô “Tổng tiền”.');
                refreshManual();
            },
            onEnd: function () { big.classList.remove('animate-pulse', 'bg-destructive'); state.textContent = 'Bấm để nói lại'; }
        });
    }
    $('recipient').addEventListener('input', function (e) { if (e.isTrusted) recipientTouched = true; });
    form.Vendor.addEventListener('input', function () { if (!recipientTouched && type() === 'chi' && !useCards()) form.RecipientName.value = form.Vendor.value; });
    $('noEvidenceReason').addEventListener('input', refreshManual);
    $('purpose').addEventListener('input', function () { if (manualMode) refreshManual(); });
    form.Amount.addEventListener('input', function () { refreshConfirm(); refreshMismatch(); refreshTotals(); });
    form.Category.addEventListener('input', function () { if (manualMode) refreshManual(); else refreshBudget(); });

    function help(force) {
        var box = $('memberHelp');
        var open = force === undefined ? box.classList.contains('hidden') : force;
        box.classList.toggle('hidden', !open);
        $('memberHelpToggle').setAttribute('aria-expanded', open ? 'true' : 'false');
    }

    // ------------------------------------------------------------------ gửi
    function buildInvoicesJson() {
        return JSON.stringify(cards.map(function (c) {
            var edited = [];
            [['amount', 'amount'], ['date', 'date'], ['vendor', 'vendor'], ['invoiceNumber', 'invoiceNumber'], ['discount', 'discount']].forEach(function (p) {
                var el = cardInput(c, p[0]);
                if (el && el.dataset.aiValue && el.value.trim() !== el.dataset.aiValue.trim()) edited.push(p[1]);
            });
            var dt = parseVnDate(cardVal(c, 'date'));
            var sub = parseMoney(cardVal(c, 'subtotal')), disc = parseMoney(cardVal(c, 'discount'));
            return {
                sha256: c.hash, vendor: cardVal(c, 'vendor'), taxCode: cardVal(c, 'taxCode'), invoiceSymbol: cardVal(c, 'invoiceSymbol'),
                invoiceNumber: cardVal(c, 'invoiceNumber'), invoiceDate: dt ? isoDate(dt) : '', amount: cardAmount(c),
                subtotal: sub || null, discountAmount: disc || null, discountNote: cardVal(c, 'discountNote'),
                items: cardItems(c), editedFields: edited
            };
        }));
    }
    form.addEventListener('submit', function (e) {
        if ($('stepReview').classList.contains('hidden')) { e.preventDefault(); return; }
        if (!manualMode && allItems().some(function (x) { return x.state === 'reading' || x.state === 'pending'; })) {
            e.preventDefault(); toast('Chưa gửi được', 'Đang đọc chứng từ, vui lòng chờ xong.'); return;
        }
        // Kiểm tra cứng (server vẫn là nơi quyết định): số tiền > 0, ngày không quá ngày mai.
        if (useCards()) {
            for (var i = 0; i < cards.length; i++) {
                var n = i + 1;
                if (cardAmount(cards[i]) <= 0) { e.preventDefault(); toast('Chưa gửi được', 'Hóa đơn ' + n + ': số tiền phải lớn hơn 0.'); return; }
                var dt = parseVnDate(cardVal(cards[i], 'date'));
                if (cardVal(cards[i], 'date') && !dt) { e.preventDefault(); toast('Chưa gửi được', 'Hóa đơn ' + n + ': ngày không đúng định dạng dd/mm/yyyy.'); return; }
                if (dt && isFuture(dt)) { e.preventDefault(); toast('Chưa gửi được', 'Hóa đơn ' + n + ': ngày hóa đơn không được ở tương lai.'); return; }
            }
        } else {
            if (parseMoney(form.Amount.value) <= 0) { e.preventDefault(); toast('Chưa gửi được', 'Số tiền phải lớn hơn 0.'); return; }
            var ld = parseVnDate(form.TransactionDate.value);
            if (ld && isFuture(ld)) { e.preventDefault(); toast('Chưa gửi được', 'Ngày giao dịch không được ở tương lai.'); return; }
        }
        autosaveOn = false; clearTimeout(saveTimer); // server chuyển ảnh nháp thành chứng từ rồi xóa nháp; không lưu thêm nữa
        $('itemsJson').value = useCards() ? '' : collectItems();
        $('invoicesJson').value = manualMode ? '' : buildInvoicesJson();
        // 'none' = form không còn ảnh chuyển khoản nào (chuỗi rỗng sẽ bị model binding đổi thành null, server hiểu là "form cũ, giữ hết ảnh nháp").
        $('transferHashes').value = manualMode ? '' : (transfers.length ? transfers.map(function (t) { return t.hash; }).join(',') : 'none');
        // Chỉ để hiển thị cho người duyệt (đường cũ không có thẻ): trường AI đã điền rồi bị người nộp sửa lại.
        var edited = [];
        [['amount', 'amount'], ['date', 'date'], ['vendor', 'vendor'], ['invoice', 'invoiceNumber'], ['discount', 'discount']].forEach(function (p) {
            var el = p[0] === 'discount' ? form.DiscountAmount : form.querySelector('[data-field="' + p[0] + '"] input');
            if (el && el.dataset.aiValue && el.value.trim() !== el.dataset.aiValue.trim()) edited.push(p[1]);
        });
        $('ocrEditedFields').value = manualMode || useCards() ? '' : edited.join(',');
        if (manualMode) { inputs.invoice.value = ''; inputs.transfer.value = ''; } // không có file: "Không có minh chứng"
    });

    // ------------------------------------------------------------------ nháp trên server
    var FIELD_NAMES = ['SubmitterName', 'PayerName', 'Activity', 'Purpose', 'Vendor', 'TransactionDate', 'TransactionTime', 'Amount', 'InvoiceNumber', 'Category', 'FundingSource', 'RecipientName', 'NoEvidenceReason', 'Subtotal', 'DiscountAmount', 'DiscountNote'];
    var REVIEW_FIELDS = { vendor: 'Vendor', date: 'TransactionDate', time: 'TransactionTime', amount: 'Amount', invoice: 'InvoiceNumber', category: 'Category', funding: 'FundingSource' };

    function setStatus(text, isError) {
        document.querySelectorAll('[data-draft-status]').forEach(function (el) {
            el.textContent = text;
            el.classList.toggle('text-destructive', !!isError);
            el.classList.toggle('text-muted-foreground', !isError);
        });
    }
    function snapshotCard(c) {
        var fields = {}, ai = {};
        ['vendor', 'taxCode', 'invoiceSymbol', 'invoiceNumber', 'date', 'amount', 'subtotal', 'discount', 'discountNote'].forEach(function (k) {
            var i = cardInput(c, k); fields[k] = i ? i.value : ''; ai[k] = i ? (i.dataset.aiValue || '') : '';
        });
        var items = [];
        c.el.querySelectorAll('[data-items] tr').forEach(function (tr) {
            items.push({ name: tr.querySelector('[data-item=name]').value, quantity: tr.querySelector('[data-item=quantity]').value, total: tr.querySelector('[data-item=total]').value });
        });
        return { hash: c.hash, state: c.state === 'done' || c.state === 'error' ? c.state : 'pending', msg: c.msg, fields: fields, ai: ai, confs: c.ai, confirmed: c.confirmed, items: items, open: !!c.open, desc: c.desc };
    }
    function snapshot() {
        var fields = {};
        FIELD_NAMES.forEach(function (n) { fields[n] = form.elements[n] ? form.elements[n].value : ''; });
        var items = [];
        document.querySelectorAll('#itemRows tr').forEach(function (tr) {
            items.push({ name: tr.querySelector('[data-item=name]').value, quantity: tr.querySelector('[data-item=quantity]').value, total: tr.querySelector('[data-item=total]').value });
        });
        return {
            v: 2, type: type(), manual: manualMode,
            step: $('stepReview').classList.contains('hidden') ? 'submit' : 'review',
            fields: fields, commitment: $('commitment').checked,
            items: items, discountAiValue: form.DiscountAmount.dataset.aiValue || '', confs: confs, confirmed: confirmed, recipientTouched: recipientTouched,
            reviewInit: reviewInit, legacyInit: legacyInit,
            cards: cards.map(snapshotCard),
            transfers: transfers.map(function (t) { return { hash: t.hash, state: t.state === 'done' || t.state === 'error' ? t.state : 'pending', amount: t.amount, date: t.date, conf: t.conf }; })
        };
    }
    function scheduleSave(delay) {
        if (!autosaveOn) return;
        clearTimeout(saveTimer);
        saveTimer = setTimeout(saveDraft, delay === undefined ? 1500 : delay);
    }
    async function saveDraft() {
        if (!autosaveOn) return;
        if (saving) { savePending = true; return; }
        saving = true;
        setStatus('Đang lưu nháp…');
        var fresh = [];
        try {
            var body = new FormData();
            body.append('projectId', PROJECT_ID);
            if (draftId) body.append('draftId', draftId);
            body.append('formJson', JSON.stringify(snapshot()));
            // Danh sách file nháp còn dùng: file của thẻ / ảnh đã xóa hoặc đã đổi bị server xóa khỏi nháp (không mồ côi, không gắn lại khi mở nháp).
            body.append('pruneFiles', 'true');
            [['transfer', transfers], ['invoice', cards]].forEach(function (p) {
                p[1].forEach(function (x) {
                    if (x.server) { body.append('keep', x.server.name); return; }
                    if (!x.file.size) return;
                    fresh.push(x); body.append('files', x.file); body.append('slots', p[0]);
                });
            });
            body.append('__RequestVerificationToken', csrf());
            var res = await fetch(URLS.saveDraft, { method: 'POST', body: body });
            var data = null;
            try { data = await res.json(); } catch (je) { data = null; }
            if (res.ok && data && data.success) {
                draftId = data.draftId;
                $('draftId').value = draftId;
                var url = new URL(window.location.href);
                url.searchParams.set('projectId', PROJECT_ID); url.searchParams.set('draftId', draftId);
                ['type', 'activity', 'purpose', 'payer', 'fundingSource'].forEach(function (k) { url.searchParams.delete(k); });
                history.replaceState(null, '', url.toString());
                (data.added || []).forEach(function (a, i) { if (fresh[i]) fresh[i].server = a; });
                syncInputs();
                setStatus('Đã lưu nháp lúc ' + data.updatedAt);
            } else if (res.status === 404 && data && data.gone) {
                // nháp đã bị xóa/đã gửi ở nơi khác: lần lưu kế tiếp tạo nháp mới và tải lại ảnh
                draftId = ''; $('draftId').value = '';
                allItems().forEach(function (x) { delete x.server; });
                syncInputs();
                savePending = true;
            } else {
                setStatus((data && data.message) || 'Chưa lưu được nháp.', true);
            }
        } catch (e) { setStatus('Chưa lưu được nháp (lỗi kết nối). Thử lại khi bạn sửa tiếp.', true); }
        saving = false;
        if (savePending) { savePending = false; scheduleSave(0); }
    }
    form.addEventListener('input', function () { scheduleSave(); });
    form.addEventListener('change', function () { scheduleSave(); });

    function applyCardSnapshot(card, s) {
        var f = s.fields || {}, ai = s.ai || {}, cf = s.confs || {}, cc = s.confirmed || {};
        TRACKED.forEach(function (k) {
            setCardField(card, k, f[k] || '', cf[k] || 0);
            var i = cardInput(card, k);
            if (i) i.dataset.aiValue = ai[k] || '';
            if (cc[k] !== undefined) {
                card.confirmed[k] = !!cc[k];
                var box = card.el.querySelector('[data-cfield="' + k + '"] [data-cconfirm] input');
                if (box) box.checked = !!cc[k];
            } else {
                delete card.confirmed[k];
                var lbl = card.el.querySelector('[data-cfield="' + k + '"] [data-cconfirm]');
                if (lbl) lbl.remove();
            }
        });
        ['taxCode', 'invoiceSymbol', 'subtotal', 'discount', 'discountNote'].forEach(function (k) { setPlain(card, k, f[k]); });
        cardInput(card, 'discount').dataset.aiValue = ai.discount || '';
        var tbody = card.el.querySelector('[data-items]');
        tbody.innerHTML = '';
        (s.items || []).forEach(function (it) { addItemRow(card, { name: it.name, quantity: it.quantity, total: it.total }); });
        if (!tbody.children.length) addItemRow(card, { name: '', quantity: 1, unitPrice: 0 });
        card.desc = s.desc || '';
        card.open = !!s.open;
        card.el.querySelector('[data-details]').classList.toggle('hidden', !card.open);
        card.state = s.state === 'error' ? 'error' : 'done';
        card.msg = s.state === 'error' ? (s.msg || '') : '';
        refreshCardMismatch(card);
    }

    async function restore() {
        setStatus('Đang mở bản nháp…');
        try {
            var res = await fetch(URLS.getDraft + '?id=' + encodeURIComponent(draftId));
            var data = res.ok ? await res.json() : null;
            if (!data || !data.success) { setStatus('Không mở được bản nháp.', true); draftId = ''; $('draftId').value = ''; return; }
            var st = data.form || {};
            setType(st.type || 'chi');
            var fields = st.fields || {};
            FIELD_NAMES.forEach(function (n) {
                var el = form.elements[n];
                if (!el || fields[n] === undefined) return;
                if (n === 'Activity' && fields[n] && !Array.prototype.some.call(el.options, function (o) { return o.value === fields[n]; })) {
                    var opt = document.createElement('option'); opt.textContent = fields[n]; el.appendChild(opt);
                }
                el.value = fields[n];
            });
            $('commitment').checked = !!st.commitment;
            recipientTouched = !!st.recipientTouched;
            confs = st.confs || {};

            // Ảnh: tải lại từ server thành File. Nháp mới (v2) ghép từng file với thẻ theo SHA-256; file không thẻ nào dùng nữa (mồ côi) bị bỏ qua
            // và không nằm trong danh sách "keep" nên lần lưu kế tiếp xóa luôn khỏi nháp. Nháp cũ (v1, một bộ ô gộp) tạo thẻ mới và đọc lại.
            var snapCards = st.v >= 2 && Array.isArray(st.cards) ? st.cards : null;
            var snapTr = st.v >= 2 && Array.isArray(st.transfers) ? st.transfers : null;
            var known = new Set(), needOcr = [], order = {};
            for (var i = 0; i < (data.files || []).length; i++) {
                var f = data.files[i];
                var blob = await (await fetch(f.url)).blob();
                var file = new File([blob], f.originalName, { type: f.contentType });
                var hash = await fingerprint(file);
                if (known.has(hash)) continue;
                var isTr = f.slot === 'transfer';
                var snap = isTr ? (snapTr || []).find(function (s) { return s.hash === hash; }) : (snapCards || []).find(function (s) { return s.hash === hash; });
                if ((isTr ? snapTr : snapCards) && !snap) continue; // mồ côi
                known.add(hash);
                var it = newItem(isTr ? 'transfer' : 'invoice', file, hash);
                it.server = f;
                (isTr ? transfers : cards).push(it);
                renderItem(it);
                if (!snap) { needOcr.push(it); continue; }
                order[it.id] = (isTr ? snapTr : snapCards).indexOf(snap);
                if (isTr) {
                    it.state = snap.state === 'pending' ? 'pending' : snap.state; it.amount = snap.amount || null; it.date = snap.date || ''; it.conf = snap.conf || 0;
                    if (snap.state === 'pending') needOcr.push(it); else renderState(it);
                } else if (snap.state === 'pending') { needOcr.push(it); applyCardSnapshot(it, snap); it.state = 'pending'; }
                else { applyCardSnapshot(it, snap); renderState(it); }
            }
            cards.sort(function (a, b) { return (order[a.id] || 0) - (order[b.id] || 0); });
            transfers.sort(function (a, b) { return (order[a.id] || 0) - (order[b.id] || 0); });
            cards.forEach(function (c) { $('invoiceCards').appendChild(c.el); });
            transfers.forEach(function (t) { $('transferList').appendChild(t.el); });

            var saved = st.confirmed || {};
            $('itemRows').innerHTML = '';
            (st.items || []).forEach(function (it) {
                itemRow({ name: it.name, quantity: 1, unitPrice: 0 });
                var tr = document.querySelector('#itemRows tr:last-child');
                tr.querySelector('[data-item=quantity]').value = it.quantity; tr.querySelector('[data-item=total]').value = it.total;
            });
            reviewInit = !!st.reviewInit || st.step === 'review';
            if (st.step === 'review') {
                if (st.manual) {
                    setMode(true);
                    if (!document.querySelectorAll('#itemRows tr').length) addItem();
                    refreshManual();
                    showReview();
                } else {
                    Object.keys(REVIEW_FIELDS).forEach(function (k) { setField(k, undefined, confs[k] || 0); });
                    legacyInit = true;
                    Object.keys(saved).forEach(function (k) {
                        confirmed[k] = !!saved[k];
                        var box = form.querySelector('[data-field="' + k + '"] [data-confirm] input');
                        if (box) box.checked = !!saved[k];
                    });
                    if (!document.querySelectorAll('#itemRows tr').length) addItem();
                    setMode(false);
                    afterListChange();
                    showReview();
                }
            }
            form.DiscountAmount.dataset.aiValue = st.discountAiValue || '';
            refreshMismatch();
            afterListChange();
            icons();
            autosaveOn = true;
            if (needOcr.length) runOcr(needOcr);
            setStatus('Đã mở bản nháp. Mọi chỉnh sửa tự động lưu lại.');
        } catch (e) { setStatus('Không mở được bản nháp (lỗi kết nối).', true); }
    }

    // ------------------------------------------------------------------ điền sẵn từ "Nộp giao dịch tiếp theo"
    function applyPrefill(p) {
        if (!p) return;
        if (p.type === 'chi' || p.type === 'thu') setType(p.type);
        if (p.activity && Array.prototype.some.call($('activity').options, function (o) { return o.value === p.activity; })) $('activity').value = p.activity;
        if (p.purpose) $('purpose').value = p.purpose;
        if (p.payer) $('payer').value = p.payer;
        if (p.fundingSource) form.FundingSource.value = p.fundingSource;
    }

    setType('chi');
    renderBoxes();
    refreshButton();
    refreshCounts();
    if (restoring) restore(); else applyPrefill(cfg.prefill);
    window.wigoMember = { setType: setType, read: read, back: back, addItem: addItem, help: help, manual: manual, voice: voice, reason: reason, refreshManual: refreshManual };
})();
