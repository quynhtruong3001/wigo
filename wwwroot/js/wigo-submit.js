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
    var GUEST = !!cfg.guest;                 // 1w1 đợt E: người ngoài (/g/{token}) không có nháp trên server; mọi thứ ở trình duyệt đến khi gửi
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
        purpose.placeholder = purpose.dataset['placeholder' + (t === 'thu' ? 'Thu' : 'Chi')];   // 1w40: chỉ gợi ý, ô để trống
        document.querySelectorAll('[data-type-label]').forEach(function (el) { el.textContent = label(); });
        refreshButton();
        if (window.wigoRefund) window.wigoRefund.onType(t);   // 1w30: khoản thu không có phần hoàn tiền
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

    // Cảnh báo "có thể không phải chứng từ" ngay ở bước 1 (kết quả kiểm file của AI), bên cạnh cảnh báo ở thẻ file bước 2.
    function renderStep1DocWarn() {
        var box = $('docWarnStep1');
        if (!box) return;
        var names = allItems().filter(function (x) { return !x.removed && x.docCheck && x.docCheck.suspicious; }).map(function (x) { return '“' + short(x.file.name) + '”'; });
        box.classList.toggle('hidden', names.length === 0); box.classList.toggle('flex', names.length > 0);
        var list = box.querySelector('[data-docwarn-list]');
        if (list) list.textContent = names.length ? 'Có thể không phải hóa đơn hay ảnh chuyển khoản: ' + names.join(', ') + '. Hãy kiểm tra lại file; bạn vẫn gửi được, người duyệt sẽ thấy cảnh báo này.' : '';
    }

    function afterListChange() {
        renderStep1DocWarn();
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
    // Tải pdf.js một lần (giống wigo-redact.js) để render trang 1 của PDF thành ảnh JPEG cho máy chủ phân loại.
    var pdfjsPromise = null;
    function pdfJs() {
        if (!pdfjsPromise) {
            pdfjsPromise = import('/lib/pdfjs/pdf.min.mjs').then(function (pdfjs) {
                pdfjs.GlobalWorkerOptions.workerSrc = '/lib/pdfjs/pdf.worker.min.mjs';
                return pdfjs;
            });
        }
        return pdfjsPromise;
    }
    async function pdfPreview(file) {
        var doc = null;
        try {
            var pdfjs = await pdfJs();
            var buf = await file.arrayBuffer();
            doc = await pdfjs.getDocument({ data: buf, isEvalSupported: false }).promise;
            var page = await doc.getPage(1);
            var base = page.getViewport({ scale: 1 });
            var viewport = page.getViewport({ scale: Math.min(2, 1536 / Math.max(base.width, base.height)) }); // Jev nhận cạnh dài ≤ 1536 px
            var canvas = document.createElement('canvas');
            canvas.width = Math.ceil(viewport.width);
            canvas.height = Math.ceil(viewport.height);
            var ctx = canvas.getContext('2d');
            ctx.fillStyle = '#fff';
            ctx.fillRect(0, 0, canvas.width, canvas.height);
            await page.render({ canvas: canvas, canvasContext: ctx, viewport: viewport }).promise;
            var blob = await new Promise(function (resolve) { canvas.toBlob(resolve, 'image/jpeg', 0.85); });
            return blob || null;
        } catch (e) {
            return null;
        } finally {
            if (doc) { try { await doc.destroy(); } catch (e) { /* bỏ qua */ } }
        }
    }
    function runOcr(items) {
        items = items.filter(function (it) { return !it.removed; });
        if (!items.length) return Promise.resolve();
        var jobs = items.map(function (it) { it.state = 'reading'; it.msg = ''; it.docCheck = null; it.token = ++tokenSeq; renderState(it); return { it: it, token: it.token }; });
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
            for (var k = 0; k < chunk.length; k++) {
                body.append('files', chunk[k].it.file);
                if (isPdf(chunk[k].it.file)) {
                    var pv = await pdfPreview(chunk[k].it.file);
                    if (pv) body.append('preview_' + k, pv, 'preview-' + k + '.jpg');
                }
            }
            body.append('__RequestVerificationToken', csrf());
            res = await fetch(URLS.ocr, { method: 'POST', body: body });
            try { data = await res.json(); } catch (je) { data = null; }
            if (res.ok && data && data.items) results = data.items;
            else failMsg = res.status === 429 ? 'Đọc quá nhiều lần trong một phút, hãy bấm “Đọc lại” sau ít phút.'
                : (data && data.message) || 'Chưa đọc được chứng từ, vui lòng nhập thủ công.';
        } catch (e) { failMsg = 'Lỗi kết nối khi đọc chứng từ, bấm “Đọc lại” hoặc nhập thủ công.'; }
        if (failMsg) toast('Chưa đọc được chứng từ', failMsg);
        var checks = data && Array.isArray(data.checks) ? data.checks : null;
        chunk.forEach(function (j, i) {
            if (j.it.token !== j.token || j.it.removed) return; // thẻ đã xóa / đổi ảnh / đọc lại trong lúc chờ: bỏ kết quả cũ
            applyOcr(j.it, results ? results[i] : null, failMsg, checks ? checks[i] : null);
        });
        renderStep1DocWarn();
        if (checks && checks.some(function (c) { return c && c.suspicious; })) {
            toast('Có file có thể không phải chứng từ', 'Xem dòng cảnh báo màu vàng ở mục Chứng từ. Bạn vẫn gửi được.', 'warning');
        }
        refreshButton();
        refreshDuplicates(); // số hóa đơn vừa được AI điền: so lại giữa các thẻ (trước đây chỉ so khi người dùng sửa ô)
        refreshTotals();
        if (autosaveOn) scheduleSave();
    }
    function applyOcr(it, r, failMsg, check) {
        var ok = !!(r && r.success && !r.isFallback);
        it.state = ok ? 'done' : 'error';
        it.msg = ok ? '' : failMsg || (r && r.message) || 'Chưa đọc được tự động, hãy nhập tay.';
        it.docCheck = check || null;
        if (it.kind === 'invoice') applyCardOcr(it, ok ? r : {}, ok);
        else {
            it.amount = ok && r.totalAmount ? Number(r.totalAmount) : null;
            it.date = ok ? toVnDate(r.transactionDate) : '';
            it.conf = ok ? (r.amountConfidence || 0) : 0;
            // 1w25: người chuyển / người nhận AI đọc từ ảnh; người nộp đã sửa tay thì giữ giá trị của họ.
            it.parties = it.parties || {};
            PARTY_KEYS.forEach(function (k) { if (!it.partyEdited || !it.partyEdited[k]) it.parties[k] = ok && r[k] ? String(r[k]) : ''; });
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
            (extra.ph ? ' placeholder="' + extra.ph + '"' : '') + (extra.mode ? ' inputmode="' + extra.mode + '"' : '') + (extra.max ? ' maxlength="' + extra.max + '"' : '') + ' /><div data-diff class="hidden"></div></div>';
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
            summaryHtml() +
            '<div data-details class="mt-4 hidden border-t pt-4">' + itemsHtml() + adjustmentsHtml() + '</div>';
        card.el = art;
        art.querySelector('[data-name]').textContent = short(card.file.name);
        art.querySelector('[data-name]').title = card.file.name;
        fillThumb(card);
        $('invoiceCards').appendChild(art);
        addItemRow(card, {});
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
    var PARTY_KEYS = ['senderName', 'senderAccount', 'senderBank', 'receiverName', 'receiverAccount', 'receiverBank'];
    var PARTY_LABELS = { senderName: 'Người chuyển', senderAccount: 'STK người chuyển', senderBank: 'Ngân hàng người chuyển', receiverName: 'Người nhận', receiverAccount: 'STK người nhận', receiverBank: 'Ngân hàng người nhận' };
    function partiesHtml() {
        return '<details data-parties class="mt-2 text-[11px]"><summary class="cursor-pointer font-semibold text-primary">Người chuyển / người nhận</summary><div class="mt-2 grid gap-1.5 sm:grid-cols-2">' +
            PARTY_KEYS.map(function (k) {
                return '<label class="min-w-0"><span class="block text-[10px] text-muted-foreground">' + PARTY_LABELS[k] + '</span><input data-party="' + k + '" maxlength="' + (/Name$/.test(k) ? 200 : /Account$/.test(k) ? 50 : 100) + '" class="' + CTL + 'w-full min-w-0" /></label>';
            }).join('') + '</div></details>';
    }
    function fillParties(t) {
        var box = t.el && t.el.querySelector('[data-parties]');
        if (!box) return;
        var p = t.parties || {}, any = false;
        PARTY_KEYS.forEach(function (k) {
            var inp = box.querySelector('[data-party="' + k + '"]');
            if (document.activeElement !== inp) inp.value = p[k] || '';
            if (p[k]) any = true;
        });
        if (any && !box.dataset.touched) box.open = true;
    }
    function buildTransfersJson() {
        return JSON.stringify(transfers.filter(function (t) { return !t.removed; }).map(function (t) {
            var o = { sha256: t.hash };
            PARTY_KEYS.forEach(function (k) { o[k] = (t.parties && t.parties[k]) || ''; });
            return o;
        }));
    }
    function buildTransfer(t) {
        var div = document.createElement('div');
        div.className = 'flex items-start gap-3 rounded-2xl border border-primary/10 bg-card p-3';
        div.setAttribute('data-transfer', t.id);
        div.innerHTML =
            '<button type="button" data-act="view" data-thumb class="grid h-14 w-14 shrink-0 place-items-center overflow-hidden rounded-xl border border-primary/10 bg-secondary text-xs font-bold text-primary" aria-label="Xem ảnh lớn"></button>' +
            '<div class="min-w-0 flex-1"><p data-name class="truncate text-xs font-semibold text-brand-ink"></p>' +
                '<p data-status class="mt-0.5 text-[11px] text-muted-foreground"></p>' +
                '<div class="mt-1 flex flex-wrap gap-1">' + actBtn('view', 'eye', 'Xem') + actBtn('replace', 'image', 'Đổi') + actBtn('reread', 'refresh-cw', 'Đọc lại') + actBtn('remove', 'trash-2', 'Xóa', 'text-destructive') + '</div>' + partiesHtml() + '</div>';
        t.el = div;
        div.querySelectorAll('[data-party]').forEach(function (inp) {
            inp.addEventListener('input', function () {
                t.parties = t.parties || {}; t.partyEdited = t.partyEdited || {};
                t.parties[inp.dataset.party] = inp.value; t.partyEdited[inp.dataset.party] = true;
            });
        });
        div.querySelector('[data-parties]').addEventListener('toggle', function () { this.dataset.touched = '1'; });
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

    function renderDocWarn(it, host) {
        var el = it.el.querySelector('[data-docwarn]');
        var dc = it.docCheck;
        if (dc && dc.suspicious) {
            if (!el) {
                el = document.createElement('p');
                el.setAttribute('data-docwarn', '');
                el.className = 'mt-1 text-[11px] leading-5 text-warning [overflow-wrap:anywhere]';
                host.appendChild(el);
            }
            var pct = (dc.pOther || 0) >= 0.5 ? Math.round((dc.pOther || 0) * 100) + '%' : '';
            el.textContent = 'Ảnh này có vẻ không phải hóa đơn hay ảnh chuyển khoản' + (pct ? ' (khả năng là ảnh khác ' + pct + ')' : '') + '. Hãy kiểm tra lại file; bạn vẫn gửi được, người duyệt sẽ thấy cảnh báo này.';
        } else if (el) {
            el.remove();
        }
    }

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
            renderDocWarn(it, line.parentElement);
            fillParties(it);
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
        renderDocWarn(it, msg.parentElement);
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
    function markAi(card, key, value) { var i = cardInput(card, key); if (i && value) i.dataset.aiValue = String(value).trim(); } // giá trị AI đọc được (dù độ tin cậy thấp) để so với số người nộp sửa

    function resetCardFields(card) {
        card.el.querySelectorAll('input[data-cf], textarea[data-cf]').forEach(function (i) { i.value = ''; i.dataset.aiValue = ''; i.classList.remove('border-[#dcb55f]'); });
        card.el.querySelectorAll('[data-cconfirm]').forEach(function (x) { x.remove(); });
        card.el.querySelectorAll('[data-cconf]').forEach(function (x) { x.textContent = ''; });
        card.confirmed = {}; card.ai = {}; card.desc = '';
        card.printedSubtotal = 0; card.ocrTotal = 0; card.aiAdjTotal = 0;
        fillItems(card, []); fillAdjs(card, []);
        refreshDetails(card);
    }
    function applyCardOcr(card, r, ok) {
        resetCardFields(card);
        setCardField(card, 'vendor', r.merchantName || '', ok ? (r.merchantConfidence || 0) : 0);
        setCardField(card, 'date', toVnDate(r.transactionDate) || todayVn(), r.transactionDate ? (r.dateConfidence || 0) : 0);
        setCardField(card, 'amount', r.totalAmount ? money(r.totalAmount) : '', ok ? (r.amountConfidence || 0) : 0);
        setCardField(card, 'invoiceNumber', r.invoiceNumber || '', ok ? (r.invoiceConfidence || 0) : 0);
        setPlain(card, 'taxCode', r.taxCode); setPlain(card, 'invoiceSymbol', r.invoiceSymbol);
        markAi(card, 'vendor', r.merchantName); markAi(card, 'invoiceNumber', r.invoiceNumber); markAi(card, 'taxCode', r.taxCode); markAi(card, 'invoiceSymbol', r.invoiceSymbol);
        if (r.totalAmount) markAi(card, 'amount', money(r.totalAmount));
        card.ocrTotal = ok && r.totalAmount ? Number(r.totalAmount) : 0;
        card.desc = r.suggestedDescription || '';
        var items = (r.items || []).map(function (it) {
            return { name: it.name, quantity: it.quantity, unitPrice: Number(it.unitPrice) || 0, discounts: it.discounts || [], vatRate: it.vatRate, printed: it.lineTotal };
        });
        var adjs = Array.isArray(r.adjustments) ? r.adjustments : legacyDiscountAdj(Number(r.discountAmount) || 0, r.discountNote);
        if (items.length) fillItems(card, items);
        fillAdjs(card, adjs);
        card.printedSubtotal = r.subtotal > 0 ? Number(r.subtotal) : 0;
        card.aiAdjTotal = adjTotal(readAdjs(card));
        if (adjs.length || items.some(function (it) { return it.discounts.length || it.vatRate; })) openDetails(card, true);
        refreshDetails(card);
    }
    function openDetails(card, open) {
        card.open = open;
        card.el.querySelector('[data-details]').classList.toggle('hidden', !open);
    }

    // ------------------------------------------------------------------ chi tiết hóa đơn: món, điều chỉnh, tóm tắt (dùng chung cho thẻ và ô cấp giao dịch cũ)
    // Một "phạm vi" (scope) là thẻ hóa đơn hoặc `legacy` (form cũ không có thẻ). Quy tắc số khớp Services/Rules/InvoiceMath:
    //   thành tiền món = SL × đơn giá − Σ giảm giá món; tổng dự kiến = Σ thành tiền món + Σ điều chỉnh có ảnh hưởng tổng (thuế "đã gồm" không cộng).
    var MAX_ADJUSTMENTS = 30, MAX_ITEM_DISCOUNTS = 10;
    var KIND_NAMES = { discount: 'Giảm giá / voucher', fee: 'Phí', tax: 'Thuế', other: 'Khác' };
    var legacy = { legacy: true, el: null, printedSubtotal: 0, ocrTotal: 0, aiAdjTotal: 0 };
    var CTL = 'rounded-md border border-input bg-card px-1.5 py-1 text-xs outline-none focus-visible:border-ring ';

    function itemsHtml() {
        return '<div class="flex items-end justify-between gap-2"><div><label class="label">Chi tiết sản phẩm</label><p class="mt-1 text-[11px] text-muted-foreground">Đơn giá đã gồm VAT (nếu hóa đơn không ghi khác). Thành tiền = SL × đơn giá − giảm giá món.</p></div><button type="button" data-act="additem" class="btn btn-ghost btn-sm shrink-0"><i data-lucide="plus"></i> Thêm dòng</button></div>' +
            '<div class="mt-3 overflow-hidden rounded-lg border"><div class="ui-table-wrap"><table class="ui-table" style="min-width:680px"><thead class="bg-[#faf9f7]"><tr><th class="px-2">Tên món</th><th class="text-right">SL</th><th class="text-right">Đơn giá</th><th>Giảm giá món</th><th class="text-right">VAT %</th><th class="px-2 text-right">Thành tiền</th><th></th></tr></thead><tbody data-items></tbody></table></div></div>';
    }
    function adjustmentsHtml() {
        return '<div class="mt-5"><div class="flex items-end justify-between gap-2"><div class="min-w-0"><label class="label shrink-0 whitespace-nowrap">Điều chỉnh</label><p class="mt-1 text-[11px] text-muted-foreground">Voucher, phí dịch vụ, vận chuyển, VAT… theo thứ tự in trên hóa đơn.</p></div><button type="button" data-act="addadj" class="btn btn-ghost btn-sm shrink-0"><i data-lucide="plus"></i> Thêm điều chỉnh</button></div>' +
            '<div data-adjs class="mt-2 space-y-2"></div></div>';
    }
    function summaryHtml() {
        return '<div data-summary class="mt-4 hidden rounded-xl border border-primary/12 bg-brand-lavender/40 p-3 text-xs"></div>' +
            '<div data-reasonbox class="mt-3 hidden rounded-xl bg-warning-soft p-3 text-[11px] leading-5 text-warning"><p data-reason-msg class="[overflow-wrap:anywhere]"></p>' +
            '<label class="label mt-2 block">Lý do sửa số tiền</label><textarea data-cf="amountEditReason" maxlength="300" class="textarea mt-1 min-h-16 bg-card text-brand-ink" placeholder="Ví dụ: ảnh bị mờ, tôi đã đối chiếu với bản giấy"></textarea></div>';
    }
    function numText(v) { return typeof v === 'number' ? (v ? plainMoney(v) : '') : (v == null ? '' : String(v)); }
    function parseRate(v) { var n = parseFloat(String(v || '').replace(',', '.')); return isFinite(n) && n >= 0 ? n : null; }

    function addDiscLine(tr, d) {
        var wrap = tr.querySelector('[data-discs]');
        if (wrap.children.length >= MAX_ITEM_DISCOUNTS) return;
        var div = document.createElement('div');
        div.setAttribute('data-disc', '');
        div.className = 'flex items-center gap-1';
        div.innerHTML = '<input data-d="label" maxlength="100" placeholder="Nhãn" class="' + CTL + 'w-24" /><input data-d="amount" inputmode="numeric" placeholder="Số tiền" class="' + CTL + 'w-20 text-right" />' +
            '<button type="button" data-act="deldisc" class="px-1 text-sm text-destructive" aria-label="Xóa giảm giá">×</button>';
        div.querySelector('[data-d=label]').value = d && d.label ? d.label : '';
        div.querySelector('[data-d=amount]').value = numText(d ? Math.abs(Number(d.amount) || 0) : '');
        wrap.appendChild(div);
    }
    // item: { name, quantity, unitPrice, discounts:[{label,amount}], vatRate, printed (thành tiền in trên ảnh), edited }
    function addItemRow(s, item) {
        item = item || {};
        var tr = document.createElement('tr');
        tr.innerHTML = '<td class="px-2"><input data-item="name" maxlength="200" class="' + CTL + 'w-40" /></td>' +
            '<td><input data-item="quantity" inputmode="numeric" class="' + CTL + 'w-12 text-right" /></td>' +
            '<td><input data-item="unitPrice" inputmode="numeric" class="' + CTL + 'w-24 text-right" /></td>' +
            '<td class="align-top"><div data-discs class="space-y-1"></div><button type="button" data-act="adddisc" class="mt-1 text-[11px] font-semibold text-primary">+ Giảm giá</button></td>' +
            '<td><input data-item="vatRate" inputmode="decimal" placeholder="—" class="' + CTL + 'w-14 text-right" /></td>' +
            '<td class="px-2 text-right"><span data-line class="money text-xs font-semibold"></span><span data-printed class="block text-[10px] font-normal text-warning"></span></td>' +
            '<td><button type="button" data-act="delitem" class="px-1 text-base text-destructive" aria-label="Xóa dòng">×</button></td>';
        tr.querySelector('[data-item=name]').value = item.name || '';
        tr.querySelector('[data-item=quantity]').value = numText(item.quantity == null || item.quantity === '' ? 1 : item.quantity);
        tr.querySelector('[data-item=unitPrice]').value = numText(item.unitPrice);
        tr.querySelector('[data-item=vatRate]').value = item.vatRate == null || item.vatRate === '' ? '' : String(item.vatRate).replace('.', ',');
        (item.discounts || []).forEach(function (d) { addDiscLine(tr, d); });
        tr.dataset.printed = item.printed ? String(item.printed) : '';
        tr.dataset.edited = item.edited ? '1' : '';
        s.el.querySelector('[data-items]').appendChild(tr);
        updateRow(tr);
        return tr;
    }
    function rowDiscounts(tr) {
        var list = [];
        tr.querySelectorAll('[data-disc]').forEach(function (d) {
            var amt = parseMoney(d.querySelector('[data-d=amount]').value);
            if (amt > 0) list.push({ label: d.querySelector('[data-d=label]').value.trim(), amount: amt });
        });
        return list;
    }
    function rowModel(tr) {
        var qty = Math.max(1, parseMoney(tr.querySelector('[data-item=quantity]').value));
        var price = parseMoney(tr.querySelector('[data-item=unitPrice]').value);
        var discounts = rowDiscounts(tr);
        var computed = qty * price - discounts.reduce(function (a, d) { return a + d.amount; }, 0);
        var printed = tr.dataset.printed ? Number(tr.dataset.printed) : null;
        var sendPrinted = printed != null && !tr.dataset.edited;
        return { name: tr.querySelector('[data-item=name]').value.trim(), quantity: qty, unitPrice: price, discounts: discounts,
            vatRate: parseRate(tr.querySelector('[data-item=vatRate]').value), lineTotal: sendPrinted ? printed : null, computed: computed, line: sendPrinted ? printed : computed };
    }
    function updateRow(tr) {
        var m = rowModel(tr);
        tr.querySelector('[data-line]').textContent = money(m.computed);
        var hint = tr.querySelector('[data-printed]');
        hint.textContent = m.lineTotal != null && m.lineTotal !== m.computed ? 'ảnh in ' + money(m.lineTotal) : '';
    }
    function readItems(s) { // chỉ các dòng có tên (giống server: dòng không tên bị bỏ)
        var list = [];
        s.el.querySelectorAll('[data-items] tr').forEach(function (tr) { var m = rowModel(tr); if (m.name) list.push(m); });
        return list;
    }
    function itemsToJson(items) {
        return items.map(function (m) { return { name: m.name, quantity: m.quantity, unitPrice: m.unitPrice, discounts: m.discounts, vatRate: m.vatRate, lineTotal: m.lineTotal }; });
    }
    function snapItems(s) {
        var list = [];
        s.el.querySelectorAll('[data-items] tr').forEach(function (tr) {
            list.push({ name: tr.querySelector('[data-item=name]').value, quantity: tr.querySelector('[data-item=quantity]').value, unitPrice: tr.querySelector('[data-item=unitPrice]').value,
                discounts: rowDiscounts(tr), vatRate: tr.querySelector('[data-item=vatRate]').value, printed: tr.dataset.printed ? Number(tr.dataset.printed) : 0, edited: !!tr.dataset.edited });
        });
        return list;
    }
    // Bản nháp cũ chỉ có { name, quantity, total }: đơn giá = thành tiền / SL.
    function itemFromSnap(it) {
        if (it.unitPrice !== undefined) return it;
        var qty = Math.max(1, parseMoney(it.quantity));
        return { name: it.name, quantity: qty, unitPrice: Math.round(parseMoney(it.total) / qty) };
    }
    function fillItems(s, list) {
        s.el.querySelector('[data-items]').innerHTML = '';
        (list || []).forEach(function (it) { addItemRow(s, itemFromSnap(it)); });
        if (!s.el.querySelector('[data-items] tr')) addItemRow(s, {});
    }

    // adj: { kind, label, amount (có dấu), rate, included }
    function addAdjRow(s, a) {
        var wrap = s.el.querySelector('[data-adjs]');
        if (wrap.children.length >= MAX_ADJUSTMENTS) { toast('Quá số dòng cho phép', 'Mỗi hóa đơn tối đa ' + MAX_ADJUSTMENTS + ' dòng điều chỉnh.'); return null; }
        a = a || { kind: 'discount' };
        var kind = KIND_NAMES[a.kind] ? a.kind : 'other';
        var div = document.createElement('div');
        div.setAttribute('data-adj', '');
        div.className = 'flex flex-wrap items-center gap-2 rounded-xl border border-primary/10 bg-card p-2';
        div.innerHTML = '<select data-a="kind" class="' + CTL + 'h-8">' + Object.keys(KIND_NAMES).map(function (k) { return '<option value="' + k + '">' + KIND_NAMES[k] + '</option>'; }).join('') + '</select>' +
            '<input data-a="label" maxlength="100" placeholder="Tên (ví dụ: Voucher 20K)" class="' + CTL + 'min-w-[8rem] flex-1" />' +
            '<select data-a="sign" class="' + CTL + 'hidden h-8" aria-label="Dấu"><option value="+">+ (cộng)</option><option value="-">− (trừ)</option></select>' +
            '<input data-a="amount" inputmode="numeric" placeholder="Số tiền" class="' + CTL + 'w-28 text-right" />' +
            '<span data-a-rate class="hidden items-center gap-2"><input data-a="rate" inputmode="decimal" placeholder="% thuế/phí" class="' + CTL + 'w-20 text-right" aria-label="Tỉ lệ phần trăm" />' +
                '<label data-a-incl class="hidden items-center gap-1 text-[11px] text-brand-ink"><input type="checkbox" data-a="included" class="accent-primary" /> Đã gồm trong giá</label></span>' +
            '<button type="button" data-act="deladj" class="px-1 text-base text-destructive" aria-label="Xóa điều chỉnh">×</button>';
        div.querySelector('[data-a=kind]').value = kind;
        div.querySelector('[data-a=label]').value = a.label || '';
        div.querySelector('[data-a=sign]').value = (a.amount || 0) < 0 ? '-' : '+';
        div.querySelector('[data-a=amount]').value = numText(Math.abs(Number(a.amount) || 0));
        div.querySelector('[data-a=rate]').value = a.rate == null ? '' : String(a.rate).replace('.', ',');
        div.querySelector('[data-a=included]').checked = a.included !== false;
        wrap.appendChild(div);
        syncAdjRow(div);
        return div;
    }
    function syncAdjRow(div) {
        var kind = div.querySelector('[data-a=kind]').value;
        var rate = div.querySelector('[data-a-rate]'), incl = div.querySelector('[data-a-incl]'), sign = div.querySelector('[data-a=sign]');
        var hasRate = kind === 'tax' || kind === 'fee';
        rate.classList.toggle('hidden', !hasRate); rate.classList.toggle('flex', hasRate);
        incl.classList.toggle('hidden', kind !== 'tax'); incl.classList.toggle('flex', kind === 'tax');
        sign.classList.toggle('hidden', kind !== 'other');
    }
    function adjModel(div) {
        var kind = div.querySelector('[data-a=kind]').value;
        var abs = parseMoney(div.querySelector('[data-a=amount]').value);
        var amount = kind === 'discount' ? -abs : kind === 'other' && div.querySelector('[data-a=sign]').value === '-' ? -abs : abs;
        var m = { kind: kind, label: div.querySelector('[data-a=label]').value.trim() || null, amount: amount };
        // Tỉ lệ gửi cho mọi loại có ô % (thuế, phí); "đã gồm trong giá" chỉ có ở thuế.
        if (kind === 'tax' || kind === 'fee') m.rate = parseRate(div.querySelector('[data-a=rate]').value);
        if (kind === 'tax') m.included = div.querySelector('[data-a=included]').checked;
        return m;
    }
    function readAdjs(s) { // dòng số tiền 0 bị bỏ
        var list = [];
        s.el.querySelectorAll('[data-adj]').forEach(function (div) { var m = adjModel(div); if (m.amount !== 0) list.push(m); });
        return list;
    }
    function adjAffects(a) { return !(a.kind === 'tax' && a.included !== false); }
    function adjTotal(list) { return list.filter(adjAffects).reduce(function (t, a) { return t + a.amount; }, 0); }
    function fillAdjs(s, list) {
        s.el.querySelector('[data-adjs]').innerHTML = '';
        (list || []).forEach(function (a) { addAdjRow(s, a); });
    }
    function legacyDiscountAdj(amount, note) { return amount > 0 ? [{ kind: 'discount', label: note || 'Giảm giá', amount: -amount }] : []; }

    function scopeAmount(s) { return s.legacy ? parseMoney(form.Amount.value) : cardAmount(s); }
    function scopeOcrTotal(s) { return s.legacy ? parseMoney(form.Amount.dataset.aiValue) : (s.ocrTotal || 0); }
    function reasonText(s) {
        var box = s.el.querySelector('[data-reasonbox]');
        return box.classList.contains('hidden') ? '' : s.el.querySelector('[data-cf=amountEditReason]').value.trim();
    }

    // Tóm tắt phép tính, cảnh báo lệch tổng, ô lý do sửa số tiền (chỉ cảnh báo, không chặn gửi), dòng "khác số đọc từ ảnh".
    function refreshDetails(s) {
        if (!s.el) return;
        s.el.querySelectorAll('[data-items] tr').forEach(updateRow);
        var items = readItems(s), adjs = readAdjs(s), amount = scopeAmount(s);
        var box = s.el.querySelector('[data-summary]');
        var base = items.length ? items.reduce(function (t, m) { return t + m.line; }, 0) : (s.printedSubtotal || 0);
        var show = items.length > 0 || adjs.length > 0 || (s.printedSubtotal || 0) > 0;
        box.classList.toggle('hidden', !show);
        if (show) {
            var expected = base + adjTotal(adjs);
            var rows = '<div class="flex justify-between gap-3"><span class="text-muted-foreground">' + (items.length ? 'Tạm tính (tổng các món)' : 'Tạm tính in trên hóa đơn') + '</span><span class="money font-semibold">' + money(base) + '</span></div>';
            adjs.forEach(function (a) {
                var name = a.label || KIND_NAMES[a.kind];
                var info = !adjAffects(a);
                rows += '<div class="flex justify-between gap-3' + (info ? ' text-muted-foreground' : '') + '"><span class="min-w-0 [overflow-wrap:anywhere]">' + esc(name) + (a.rate != null ? ' ' + esc(String(a.rate).replace('.', ',')) + '%' : '') + (info ? ' (đã gồm trong giá, không cộng)' : '') +
                    '</span><span class="money shrink-0">' + (a.amount < 0 ? '−' : '+') + money(Math.abs(a.amount)) + '</span></div>';
            });
            rows += '<div class="mt-1 flex justify-between gap-3 border-t border-primary/10 pt-1 font-semibold text-brand-ink"><span>Tổng theo hóa đơn</span><span class="money">' + money(expected) + '</span></div>';
            if (amount > 0) {
                if (amount !== expected) rows += '<p class="mt-2 rounded-lg bg-warning-soft p-2 text-[11px] leading-5 text-warning" role="alert">Tổng tiền đã nhập ' + money(amount) + ' khác tổng theo hóa đơn ' + money(expected) + ' (lệch ' + money(Math.abs(amount - expected)) + '). Hãy kiểm tra món, giảm giá, điều chỉnh hoặc tổng tiền; vẫn có thể gửi, người phụ trách sẽ thấy cảnh báo.</p>';
                else rows += '<p class="mt-2 text-[11px] font-semibold text-success">✓ Khớp tổng tiền đã nhập</p>';
            }
            box.innerHTML = rows;
        }
        // Lý do sửa số tiền: chỉ khi tổng tiền khác số AI đọc từ ảnh.
        var ocr = scopeOcrTotal(s), differs = ocr > 0 && amount > 0 && amount !== ocr;
        var rbox = s.el.querySelector('[data-reasonbox]');
        rbox.classList.toggle('hidden', !differs);
        if (differs) rbox.querySelector('[data-reason-msg]').textContent = 'Tổng tiền ' + money(amount) + ' khác số đọc từ ảnh (' + money(ocr) + '). Nên ghi lý do sửa để người duyệt hiểu; có thể bỏ trống.';
        refreshDiffs(s);
    }
    function isEdited(input, key) {
        var ai = (input.dataset.aiValue || '').trim();
        if (!ai) return false;
        return key === 'amount' ? parseMoney(input.value) !== parseMoney(ai) : input.value.trim() !== ai;
    }
    function refreshDiffs(s) {
        if (s.legacy) return;
        ['vendor', 'taxCode', 'invoiceSymbol', 'invoiceNumber', 'date', 'amount'].forEach(function (k) {
            var wrap = s.el.querySelector('[data-cfield="' + k + '"]'), input = wrap && wrap.querySelector('[data-cf]');
            var line = wrap && wrap.querySelector('[data-diff]');
            if (!line) return;
            var edited = isEdited(input, k);
            line.className = edited ? 'mt-1 flex items-center justify-between gap-2 rounded-lg bg-warning-soft px-2 py-1 text-[11px] text-warning' : 'hidden';
            if (edited) line.innerHTML = '<span class="min-w-0 [overflow-wrap:anywhere]">Khác số đọc từ ảnh: <strong>' + esc(input.dataset.aiValue) + '</strong></span><button type="button" data-act="restore" data-key="' + k + '" class="shrink-0 font-bold underline">Dùng lại</button>';
            else line.innerHTML = '';
        });
    }
    // Xử lý nút trong phần chi tiết; trả true nếu đã xử lý.
    function detailAct(s, act, btn) {
        if (act === 'additem') { var tr = addItemRow(s, {}); var n = tr.querySelector('[data-item=name]'); if (n) n.focus(); }
        else if (act === 'delitem') { var row = btn.closest('tr'); row.remove(); if (!s.el.querySelector('[data-items] tr')) addItemRow(s, {}); }
        else if (act === 'adddisc') { var r2 = btn.closest('tr'); addDiscLine(r2, null); r2.dataset.edited = '1'; var inp = r2.querySelector('[data-disc]:last-child [data-d=amount]'); if (inp) inp.focus(); }
        else if (act === 'deldisc') { var r3 = btn.closest('tr'); btn.closest('[data-disc]').remove(); r3.dataset.edited = '1'; }
        else if (act === 'addadj') { var d = addAdjRow(s, { kind: 'discount' }); if (d) d.querySelector('[data-a=label]').focus(); }
        else if (act === 'deladj') btn.closest('[data-adj]').remove();
        else if (act === 'restore' && !s.legacy) {
            var input = cardInput(s, btn.getAttribute('data-key'));
            if (input) { input.value = input.dataset.aiValue || ''; input.dispatchEvent(new Event('input', { bubbles: true })); }
            return true;
        } else return false;
        refreshDetails(s);
        if (s.legacy) refreshConfirm(); else refreshTotals();
        if (autosaveOn) scheduleSave();
        return true;
    }
    // Sửa trong phần chi tiết: đánh dấu dòng đã sửa (không gửi thành tiền in trên ảnh nữa), đổi loại điều chỉnh thì bật/tắt ô thuế và dấu.
    function onDetailInput(t) {
        var tr = t.closest('tr');
        if (tr && (t.matches('[data-item=quantity], [data-item=unitPrice]') || t.closest('[data-discs]'))) tr.dataset.edited = '1';
        var adj = t.closest('[data-adj]');
        if (adj && t.matches('[data-a=kind]')) syncAdjRow(adj);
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
        if (!multi) refreshDetails(legacy);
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
        } else if (detailAct(it, act, btn)) { /* món, giảm giá món, điều chỉnh, "Dùng lại" */ }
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
        onDetailInput(t);
        refreshDetails(card);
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
    function addItem() { addItemRow(legacy, {}); refreshDetails(legacy); }
    function legacyRows() { return legacy.el.querySelectorAll('[data-items] tr'); }
    function setupLegacy() {
        legacy.el = $('legacyDetails');
        legacy.el.innerHTML = itemsHtml() + adjustmentsHtml() + summaryHtml();
        legacy.el.querySelector('[data-reasonbox] textarea').setAttribute('maxlength', '300');
        addItemRow(legacy, {});
        legacy.el.addEventListener('click', function (e) {
            var btn = e.target.closest('[data-act]');
            if (btn && detailAct(legacy, btn.getAttribute('data-act'), btn)) icons();
        });
        legacy.el.addEventListener('input', function (e) { onDetailInput(e.target); refreshDetails(legacy); });
        icons();
    }
    setupLegacy();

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
        if (!legacyRows().length) addItem();
        refreshDetails(legacy);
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
        if (!legacyRows().length) addItem();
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
    form.Amount.addEventListener('input', function () { refreshConfirm(); refreshDetails(legacy); refreshTotals(); });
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
            [['amount', 'amount'], ['date', 'date'], ['vendor', 'vendor'], ['invoiceNumber', 'invoiceNumber']].forEach(function (p) {
                var el = cardInput(c, p[0]);
                if (el && isEdited(el, p[0])) edited.push(p[1]);
            });
            var adjs = readAdjs(c);
            if (c.ocrTotal > 0 && adjTotal(adjs) !== (c.aiAdjTotal || 0)) edited.push('adjustmentsTotal');
            var dt = parseVnDate(cardVal(c, 'date'));
            return {
                sha256: c.hash, vendor: cardVal(c, 'vendor'), taxCode: cardVal(c, 'taxCode'), invoiceSymbol: cardVal(c, 'invoiceSymbol'),
                invoiceNumber: cardVal(c, 'invoiceNumber'), invoiceDate: dt ? isoDate(dt) : '', amount: cardAmount(c),
                subtotal: c.printedSubtotal || null, // chỉ số tạm tính AI đọc từ ảnh, giữ nguyên để server đối chiếu
                items: itemsToJson(readItems(c)), adjustments: adjs, amountEditReason: reasonText(c), editedFields: edited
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
        var legAdjs = readAdjs(legacy);
        $('itemsJson').value = useCards() ? '' : JSON.stringify(itemsToJson(readItems(legacy)));
        $('adjustmentsJson').value = useCards() || !legAdjs.length ? '' : JSON.stringify(legAdjs); // rỗng = server coi như không có điều chỉnh
        $('amountEditReason').value = useCards() ? '' : reasonText(legacy);
        $('invoicesJson').value = manualMode ? '' : buildInvoicesJson();
        $('transfersJson').value = manualMode ? '' : buildTransfersJson();
        // 'none' = form không còn ảnh chuyển khoản nào (chuỗi rỗng sẽ bị model binding đổi thành null, server hiểu là "form cũ, giữ hết ảnh nháp").
        $('transferHashes').value = manualMode ? '' : (transfers.length ? transfers.map(function (t) { return t.hash; }).join(',') : 'none');
        // Chỉ để hiển thị cho người duyệt (đường cũ không có thẻ): trường AI đã điền rồi bị người nộp sửa lại.
        var edited = [];
        [['amount', 'amount'], ['date', 'date'], ['vendor', 'vendor'], ['invoice', 'invoiceNumber']].forEach(function (p) {
            var el = form.querySelector('[data-field="' + p[0] + '"] input');
            if (el && el.dataset.aiValue && el.value.trim() !== el.dataset.aiValue.trim()) edited.push(p[1]);
        });
        $('ocrEditedFields').value = manualMode || useCards() ? '' : edited.join(',');
        if (manualMode) { inputs.invoice.value = ''; inputs.transfer.value = ''; } // không có file: "Không có minh chứng"
    });

    // ------------------------------------------------------------------ nháp trên server
    var FIELD_NAMES = ['SubmitterName', 'PayerName', 'Activity', 'Purpose', 'Vendor', 'TransactionDate', 'TransactionTime', 'Amount', 'InvoiceNumber', 'Category', 'FundingSource', 'RecipientName', 'NoEvidenceReason'];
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
        ['vendor', 'taxCode', 'invoiceSymbol', 'invoiceNumber', 'date', 'amount'].forEach(function (k) {
            var i = cardInput(c, k); fields[k] = i ? i.value : ''; ai[k] = i ? (i.dataset.aiValue || '') : '';
        });
        return { hash: c.hash, state: c.state === 'done' || c.state === 'error' ? c.state : 'pending', msg: c.msg, fields: fields, ai: ai, confs: c.ai, confirmed: c.confirmed,
            items: snapItems(c), adjs: readAdjs(c), reason: cardVal(c, 'amountEditReason'), printedSubtotal: c.printedSubtotal || 0, ocrTotal: c.ocrTotal || 0, aiAdjTotal: c.aiAdjTotal || 0,
            open: !!c.open, desc: c.desc };
    }
    function snapshot() {
        var fields = {};
        FIELD_NAMES.forEach(function (n) { fields[n] = form.elements[n] ? form.elements[n].value : ''; });
        return {
            v: 2, type: type(), manual: manualMode,
            step: $('stepReview').classList.contains('hidden') ? 'submit' : 'review',
            fields: fields, refund: window.wigoRefund ? window.wigoRefund.get() : null, commitment: $('commitment').checked,
            items: snapItems(legacy), legacyAdjs: readAdjs(legacy), legacyReason: legacy.el.querySelector('[data-cf=amountEditReason]').value, confs: confs, confirmed: confirmed, recipientTouched: recipientTouched,
            reviewInit: reviewInit, legacyInit: legacyInit,
            cards: cards.map(snapshotCard),
            transfers: transfers.map(function (t) { return { hash: t.hash, state: t.state === 'done' || t.state === 'error' ? t.state : 'pending', amount: t.amount, date: t.date, conf: t.conf, parties: t.parties || {}, partyEdited: t.partyEdited || {} }; })
        };
    }
    function scheduleSave(delay) {
        if (!autosaveOn || GUEST) return;
        clearTimeout(saveTimer);
        saveTimer = setTimeout(saveDraft, delay === undefined ? 1500 : delay);
    }
    async function saveDraft() {
        if (!autosaveOn || GUEST) return;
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
        ['taxCode', 'invoiceSymbol'].forEach(function (k) { setPlain(card, k, f[k]); cardInput(card, k).dataset.aiValue = ai[k] || ''; });
        fillItems(card, s.items);
        // Bản nháp cũ (chưa có danh sách điều chỉnh): giảm giá cũ thành một dòng giảm giá; tạm tính cũ thành số tạm tính AI.
        fillAdjs(card, Array.isArray(s.adjs) ? s.adjs : legacyDiscountAdj(parseMoney(f.discount), f.discountNote));
        card.printedSubtotal = s.printedSubtotal !== undefined ? Number(s.printedSubtotal) || 0 : parseMoney(f.subtotal);
        card.ocrTotal = s.ocrTotal !== undefined ? Number(s.ocrTotal) || 0 : parseMoney(ai.amount);
        card.aiAdjTotal = Array.isArray(s.adjs) ? Number(s.aiAdjTotal) || 0 : -parseMoney(ai.discount);
        setPlain(card, 'amountEditReason', s.reason);
        card.desc = s.desc || '';
        openDetails(card, !!s.open);
        card.state = s.state === 'error' ? 'error' : 'done';
        card.msg = s.state === 'error' ? (s.msg || '') : '';
        refreshDetails(card);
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
            if (st.refund && window.wigoRefund) window.wigoRefund.set(st.refund);   // 1w30: lựa chọn hoàn tiền + tài khoản nhận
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
                    it.parties = snap.parties && typeof snap.parties === 'object' ? snap.parties : {}; it.partyEdited = snap.partyEdited && typeof snap.partyEdited === 'object' ? snap.partyEdited : {}; // người chuyển / người nhận (1w25)
                    if (snap.state === 'pending') needOcr.push(it); else renderState(it);
                } else if (snap.state === 'pending') { needOcr.push(it); applyCardSnapshot(it, snap); it.state = 'pending'; }
                else { applyCardSnapshot(it, snap); renderState(it); }
            }
            cards.sort(function (a, b) { return (order[a.id] || 0) - (order[b.id] || 0); });
            transfers.sort(function (a, b) { return (order[a.id] || 0) - (order[b.id] || 0); });
            cards.forEach(function (c) { $('invoiceCards').appendChild(c.el); });
            transfers.forEach(function (t) { $('transferList').appendChild(t.el); });

            var saved = st.confirmed || {};
            fillItems(legacy, st.items);
            // Bản nháp cũ lưu giảm giá ở ô DiscountAmount / DiscountNote: đổi thành một dòng điều chỉnh giảm giá.
            fillAdjs(legacy, Array.isArray(st.legacyAdjs) ? st.legacyAdjs : legacyDiscountAdj(parseMoney(fields.DiscountAmount), fields.DiscountNote));
            legacy.el.querySelector('[data-cf=amountEditReason]').value = st.legacyReason || '';
            reviewInit = !!st.reviewInit || st.step === 'review';
            if (st.step === 'review') {
                if (st.manual) {
                    setMode(true);
                    if (!legacyRows().length) addItem();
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
                    if (!legacyRows().length) addItem();
                    setMode(false);
                    afterListChange();
                    showReview();
                }
            }
            refreshDetails(legacy);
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
