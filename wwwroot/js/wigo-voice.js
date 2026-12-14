/*
 * WIGO · Nhập bằng giọng nói (Web Speech API, tiếng Việt).
 *
 *   <input data-voice="text|money|date|time" …>   → a mic button is added inside the field
 *   wigoVoice.listen({ onResult, onInterim, onEnd }) → raw recognition, returns stop()
 *   wigoVoice.parseMoney("4 triệu 680 nghìn") → 4680000
 *   wigoVoice.parseSentence("Mua bánh ở Hỷ Lâm Môn hết 4 triệu 680 nghìn ngày 28 tháng 8", { categories })
 *
 * Works in Chrome / Edge / Safari. Audio is processed by the browser's speech service; WIGO only receives text.
 */
(function () {
    var Recognition = window.SpeechRecognition || window.webkitSpeechRecognition;
    var active = null;

    function norm(s) {
        return (s || '').toLowerCase().replace(/đ/g, 'd').normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/[^a-z0-9,./:\s]/g, ' ').replace(/\s+/g, ' ').trim();
    }

    // ------------------------------------------------------------------ numbers
    // Words are matched WITH diacritics: "tư" (4) ≠ "từ", "sáu" (6) ≠ "sau", "năm" (5) is only a digit inside a number run.
    var DIGITS = { 'không': 0, 'một': 1, 'mốt': 1, 'hai': 2, 'ba': 3, 'bốn': 4, 'tư': 4, 'năm': 5, 'lăm': 5, 'nhăm': 5, 'sáu': 6, 'bảy': 7, 'bẩy': 7, 'tám': 8, 'chín': 9 };
    var SCALES = { 'nghìn': 1e3, 'ngàn': 1e3, 'k': 1e3, 'triệu': 1e6, 'tr': 1e6, 'củ': 1e6, 'tỷ': 1e9, 'tỉ': 1e9 };
    var NUMRE = /^\d+([.,]\d+)*$/;

    function isNumberToken(t) {
        return NUMRE.test(t) || /^\d+k$/.test(t) || DIGITS.hasOwnProperty(t) || SCALES.hasOwnProperty(t) || t === 'mười' || t === 'mươi' || t === 'trăm' || t === 'rưỡi';
    }

    function literal(t) {
        // "4.680.000" (dots = thousands) vs "4,68" (comma = decimal) vs "4.68"
        if (/^\d{1,3}([.,]\d{3})+$/.test(t)) return parseFloat(t.replace(/[.,]/g, ''));
        return parseFloat(t.replace(',', '.'));
    }

    function wordsToNumber(tokens) {
        var total = 0, current = 0, lastDigit = 0, lastScale = 0, seen = false, afterScale = false;
        tokens.forEach(function (t, i) {
            var last = i === tokens.length - 1;
            if (/^\d+k$/.test(t)) { total += parseFloat(t) * 1000; lastScale = 1e3; seen = true; afterScale = true; return; }
            if (NUMRE.test(t)) {
                var v = literal(t);
                // "3 triệu 6" → 3,6 triệu ; "2 triệu 8" → 2,8 triệu
                if (afterScale && last && current === 0 && v < 10 && lastScale >= 1e3) { total += v * lastScale / 10; seen = true; return; }
                current += v; lastDigit = v; seen = true; afterScale = false; return;
            }
            if (DIGITS.hasOwnProperty(t)) {
                if (afterScale && last && current === 0 && lastScale >= 1e3) { total += DIGITS[t] * lastScale / 10; seen = true; return; }
                current += DIGITS[t]; lastDigit = DIGITS[t]; seen = true; afterScale = false; return;
            }
            if (t === 'mười') { current += 10; lastDigit = 0; seen = true; afterScale = false; return; }
            if (t === 'mươi') { current = current - lastDigit + lastDigit * 10; lastDigit = 0; seen = true; return; }
            if (t === 'trăm') { current = (current || 1) * 100; lastDigit = 0; seen = true; return; }
            if (SCALES.hasOwnProperty(t)) { total += (current || 1) * SCALES[t]; current = 0; lastDigit = 0; lastScale = SCALES[t]; seen = true; afterScale = true; return; }
            if (t === 'rưỡi') { if (current === 0 && lastScale) total += lastScale / 2; else current += 0.5; return; }
        });
        return seen ? Math.round(total + current) : 0;
    }

    /** Lower-case NFC tokens keeping diacritics; "850k" / "2tr" are split from their unit. */
    function tokensOf(text) {
        return (text || '').toLowerCase().normalize('NFC')
            .replace(/(\d)\s*(k|tr)(?=\s|$|[,.;])/g, '$1 $2')
            .replace(/[^\p{L}\p{N}.,/:\s]/gu, ' ')
            .split(/\s+/).filter(Boolean)
            .map(function (t) { return NUMRE.test(t) ? t : t.replace(/[,.:]+$/, ''); })
            .map(function (t) { return t === 'đ' || t === 'vnđ' || t === 'vnd' ? 'đồng' : t; });
    }

    function parseMoney(text) {
        return wordsToNumber(tokensOf(text).filter(isNumberToken));
    }

    var COUNTERS = ['phần', 'cái', 'chiếc', 'hộp', 'bộ', 'người', 'em', 'suất', 'quyển', 'cuốn', 'thùng', 'kg', 'lần', 'ngày', 'tháng', 'giờ', 'phút', 'năm'];

    /** The money amount inside a sentence: a run of number words that has a scale (nghìn/triệu/k) or is followed by "đồng". */
    function findAmount(text) {
        var tokens = tokensOf(text), runs = [], run = [];
        for (var i = 0; i <= tokens.length; i++) {
            var t = tokens[i];
            var inRun = t !== undefined && (isNumberToken(t) || ((t === 'linh' || t === 'lẻ') && run.length));
            // "năm" right before a 4-digit number is "year", not 5
            if (inRun && t === 'năm' && NUMRE.test(tokens[i + 1] || '') && (tokens[i + 1] || '').length === 4) inRun = false;
            if (inRun) { run.push(t); continue; }
            if (run.length) { runs.push({ words: run, next: t, prev: tokens[i - run.length - 1] }); run = []; }
        }
        var best = 0;
        runs.forEach(function (r) {
            var money = r.words.some(function (w) { return SCALES.hasOwnProperty(w) || /^\d+k$/.test(w); }) || r.next === 'đồng';
            var scaled = r.words.some(function (w) { return SCALES.hasOwnProperty(w) || /^\d+k$/.test(w); });
            var notMoney = r.prev === 'ngày' || r.prev === 'tháng' || r.prev === 'lúc' || r.prev === 'năm' || (!scaled && COUNTERS.indexOf(r.next) !== -1);
            if (!money || notMoney) return;
            var v = wordsToNumber(r.words);
            if (v > best) best = v;
        });
        return best;
    }

    // ------------------------------------------------------------------ dates & times
    function pad(n) { return String(n).padStart(2, '0'); }
    function fmtDate(d) { return pad(d.getDate()) + '/' + pad(d.getMonth() + 1) + '/' + d.getFullYear(); }

    function parseDate(text) {
        var t = norm(text), now = new Date();
        if (/hom nay/.test(t)) return fmtDate(now);
        if (/hom qua/.test(t)) { now.setDate(now.getDate() - 1); return fmtDate(now); }
        if (/hom kia/.test(t)) { now.setDate(now.getDate() - 2); return fmtDate(now); }
        var m = /(\d{1,2})\s*[\/.-]\s*(\d{1,2})(?:\s*[\/.-]\s*(\d{2,4}))?/.exec(t)
            || /(?:ngay\s*)?(\d{1,2})\s*thang\s*(\d{1,2})(?:\s*(?:nam)?\s*(\d{4}))?/.exec(t);
        if (!m) return '';
        var day = +m[1], month = +m[2], year = m[3] ? +m[3] : now.getFullYear();
        if (year < 100) year += 2000;
        if (day < 1 || day > 31 || month < 1 || month > 12) return '';
        return pad(day) + '/' + pad(month) + '/' + year;
    }

    function parseTime(text) {
        var t = norm(text);
        var m = /(\d{1,2})\s*[:h]\s*(\d{2})/.exec(t) || /(\d{1,2})\s*gio(?:\s*(\d{1,2}|ruoi))?(?:\s*phut)?(?:\s*(sang|trua|chieu|toi|dem))?/.exec(t);
        if (!m) return '';
        var h = +m[1], min = m[2] === 'ruoi' ? 30 : m[2] ? +m[2] : 0, part = m[3];
        if ((part === 'chieu' || part === 'toi') && h < 12) h += 12;
        if (part === 'dem' && h < 5) h += 0; else if (part === 'dem' && h < 12) h += 12;
        if (h > 23 || min > 59) return '';
        return pad(h) + ':' + pad(min);
    }

    function money(v) { return v ? new Intl.NumberFormat('vi-VN').format(v) + '₫' : ''; }

    // ------------------------------------------------------------------ full sentence
    var STOP_AFTER = '(?:hết|giá|tổng|với|vào|ngày|hôm|lúc|là|mất|số tiền|tiền|trả|thanh toán|chuyển khoản|cho)';

    // spoken word → part of a category name (accent-free)
    var SYNONYMS = {
        'xe': 'chuyen', 'van chuyen': 'chuyen', 'ship': 'chuyen', 'giao hang': 'chuyen', 'grab': 'chuyen', 'xang': 'chuyen', 'cho hang': 'chuyen',
        'poster': 'truyen thong', 'in an': 'truyen thong', 'banner': 'truyen thong', 'quang cao': 'truyen thong', 'facebook': 'truyen thong', 'in': 'truyen thong',
        'banh': 'qua', 'keo': 'qua', 'sach': 'qua', 'vo': 'qua', 'but': 'qua', 'do choi': 'qua', 'long den': 'qua',
        'loa': 'dia diem', 'am thanh': 'dia diem', 'san khau': 'dia diem', 'thue cho': 'dia diem', 'trang tri': 'dia diem', 'hoi truong': 'dia diem'
    };

    function parseSentence(text, opts) {
        opts = opts || {};
        var original = (text || '').trim(), t = norm(original), out = { transcript: original };
        out.type = /(^|\s)(thu duoc|ban duoc|doanh thu|nhan duoc|nhan tien|quyen gop|ung ho|tai tro|khoan thu)(\s|$)/.test(t) ? 'thu' : 'chi';
        out.amount = findAmount(original);
        out.date = parseDate(original);
        out.time = parseTime(original);

        var vendor = new RegExp('(?:^|\\s)(?:ở|tại|của|bên|từ|chỗ)\\s+(.+?)(?=\\s+' + STOP_AFTER + '(?:\\s|$)|[,.;]|$)', 'i').exec(original);
        if (vendor) out.vendor = vendor[1].trim().replace(/\s+\d[\d.,]*(\s.*)?$/, '');

        var recipient = /(?:^|\s)(?:chuyển (?:khoản )?cho|trả cho|đưa cho|gửi cho|người nhận(?: là)?)\s+(.+?)(?=\s+(?:hết|số tiền|tiền|ngày|lúc|vào)(?:\s|$)|[,.;]|$)/i.exec(original);
        if (recipient) out.recipient = recipient[1].trim();

        var lead = new RegExp('^(.+?)(?=\\s+(?:ở|tại|của|bên|từ|chỗ|' + STOP_AFTER.slice(3, -1) + ')(?:\\s|$)|[,.;]|$)', 'i').exec(original);
        if (lead) out.purpose = lead[1].charAt(0).toUpperCase() + lead[1].slice(1);

        if (out.type === 'chi' && opts.categories && opts.categories.length) {
            var words = t.split(' '), best = null, bestScore = 0;
            opts.categories.forEach(function (c) {
                var key = norm(c);
                var score = key.split(' ').filter(function (w) { return w.length >= 3 && words.indexOf(w) !== -1; }).length;
                Object.keys(SYNONYMS).forEach(function (k) {
                    if ((' ' + t + ' ').indexOf(' ' + k + ' ') !== -1 && key.indexOf(SYNONYMS[k]) !== -1) score += 2;
                });
                if (score > bestScore) { best = c; bestScore = score; }
            });
            if (best) out.category = best;
        }
        if (!out.purpose || out.purpose.length < 6) out.purpose = original.charAt(0).toUpperCase() + original.slice(1);
        return out;
    }

    // ------------------------------------------------------------------ recognition
    function listen(handlers) {
        handlers = handlers || {};
        if (!Recognition) {
            if (window.wigoToast) wigoToast('Trình duyệt chưa hỗ trợ nhập giọng nói', 'Hãy dùng Chrome, Edge hoặc Safari mới nhất.', 'warning');
            if (handlers.onEnd) handlers.onEnd('');
            return function () { };
        }
        if (active) { try { active.stop(); } catch (e) { } }
        var rec = new Recognition();
        rec.lang = 'vi-VN';
        rec.interimResults = true;
        rec.continuous = !!handlers.continuous;
        rec.maxAlternatives = 1;
        var finalText = '';
        rec.onresult = function (event) {
            var interim = '';
            for (var i = event.resultIndex; i < event.results.length; i++) {
                if (event.results[i].isFinal) finalText += event.results[i][0].transcript + ' ';
                else interim += event.results[i][0].transcript;
            }
            if (handlers.onInterim) handlers.onInterim((finalText + interim).trim());
        };
        rec.onerror = function (e) {
            var msg = e.error === 'not-allowed' || e.error === 'service-not-allowed' ? 'Hãy cho phép trình duyệt dùng micro.' : e.error === 'no-speech' ? 'Không nghe thấy giọng nói.' : 'Lỗi nhận dạng: ' + e.error;
            if (window.wigoToast) wigoToast('Chưa nhận được giọng nói', msg, 'warning');
        };
        rec.onend = function () {
            active = null;
            var text = finalText.trim();
            if (text && handlers.onResult) handlers.onResult(text);
            if (handlers.onEnd) handlers.onEnd(text);
        };
        active = rec;
        rec.start();
        return function () { try { rec.stop(); } catch (e) { } };
    }

    // ------------------------------------------------------------------ mic buttons on fields
    function setValue(el, value, append) {
        if (value === '' || value === null || value === undefined) return;
        el.value = append && el.value.trim() ? el.value.trim() + ' ' + value : value;
        el.dispatchEvent(new Event('input', { bubbles: true }));
        el.dispatchEvent(new Event('change', { bubbles: true }));
    }

    function apply(el, text) {
        var kind = el.getAttribute('data-voice') || 'text';
        if (kind === 'money') {
            var v = findAmount(text) || parseMoney(text);
            if (!v) { if (window.wigoToast) wigoToast('Chưa hiểu số tiền', '“' + text + '”', 'warning'); return; }
            setValue(el, money(v));
        } else if (kind === 'date') {
            var d = parseDate(text);
            if (!d) { if (window.wigoToast) wigoToast('Chưa hiểu ngày', 'Ví dụ: “28 tháng 8”, “hôm qua”.', 'warning'); return; }
            setValue(el, d);
        } else if (kind === 'time') {
            var tm = parseTime(text);
            if (!tm) { if (window.wigoToast) wigoToast('Chưa hiểu giờ', 'Ví dụ: “7 giờ 30 tối”.', 'warning'); return; }
            setValue(el, tm);
        } else {
            var clean = text.charAt(0).toUpperCase() + text.slice(1);
            if (el.tagName === 'SELECT') {
                var n = norm(text), match = Array.prototype.find.call(el.options, function (o) { return norm(o.text).indexOf(n) !== -1 || n.indexOf(norm(o.text)) !== -1; });
                if (match) { el.value = match.value; el.dispatchEvent(new Event('change', { bubbles: true })); }
                return;
            }
            setValue(el, clean, el.tagName === 'TEXTAREA');
        }
    }

    var MIC_IDLE = 'absolute right-1.5 grid h-8 w-8 place-items-center rounded-lg text-muted-foreground transition hover:bg-secondary hover:text-primary';
    var MIC_ON = 'absolute right-1.5 grid h-8 w-8 place-items-center rounded-lg bg-danger-soft text-destructive animate-pulse';

    function attach(root) {
        (root || document).querySelectorAll('[data-voice]:not([data-voice-ready])').forEach(function (el) {
            el.setAttribute('data-voice-ready', '1');
            var wrap = document.createElement('div');
            wrap.className = 'relative';
            el.parentNode.insertBefore(wrap, el);
            wrap.appendChild(el);
            el.classList.add('pr-11');
            var btn = document.createElement('button');
            btn.type = 'button';
            btn.setAttribute('aria-label', 'Nhập bằng giọng nói');
            btn.title = 'Nhập bằng giọng nói';
            var top = el.tagName === 'TEXTAREA' ? ' top-1.5' : ' top-1/2 -translate-y-1/2';
            btn.className = MIC_IDLE + top;
            btn.innerHTML = '<i data-lucide="mic" class="size-4"></i>';
            var stop = null;
            btn.addEventListener('click', function () {
                if (stop) { stop(); return; }
                btn.className = MIC_ON + top;
                btn.innerHTML = '<i data-lucide="mic-off" class="size-4"></i>';
                if (window.wigoIcons) wigoIcons();
                stop = listen({
                    onInterim: function (t) { el.setAttribute('placeholder', '🎙 ' + t); },
                    onResult: function (t) { apply(el, t); },
                    onEnd: function () {
                        stop = null;
                        btn.className = MIC_IDLE + top;
                        btn.innerHTML = '<i data-lucide="mic" class="size-4"></i>';
                        if (el.dataset.placeholder !== undefined) el.setAttribute('placeholder', el.dataset.placeholder);
                        if (window.wigoIcons) wigoIcons();
                    }
                });
            });
            el.dataset.placeholder = el.getAttribute('placeholder') || '';
            wrap.appendChild(btn);
        });
        if (window.wigoIcons) wigoIcons();
    }

    window.wigoVoice = {
        supported: !!Recognition,
        listen: listen,
        attach: attach,
        parseMoney: function (t) { return findAmount(t) || parseMoney(t); },
        parseDate: parseDate,
        parseTime: parseTime,
        parseSentence: parseSentence,
        money: money,
        normalize: norm
    };
    document.addEventListener('DOMContentLoaded', function () { attach(document); });
})();
