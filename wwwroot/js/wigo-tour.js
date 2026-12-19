/*
 * 1w39 — Engine tour hướng dẫn tương tác. Kịch bản (dữ liệu) ở wigo-tours.js; khoanh vùng + popover bằng driver.js (CDN, bản ghim trong Views/Shared/_Tour.cshtml);
 * file này thêm: con trỏ chuột giả lướt tới phần tử, tour nhiều trang (trạng thái trong sessionStorage), xử lý phần tử thiếu, đánh dấu "đã xem tour chào mừng".
 *
 * API: WigoTour.init(cfg) · WigoTour.start(tourId, { projectId, guestToken, ctx }) · WigoTour.eligibility(tour, ctx, preferredProjectId) · WigoTour.stop()
 * Tour không bao giờ bấm nút hay gửi form: chỉ chuyển trang (location.href) và khoanh vùng. Người dùng không tương tác được với phần tử đang khoanh (disableActiveInteraction).
 */
(function () {
    'use strict';

    var SK = 'wigo.tour.state';      // { id, i, sys, vars, navFor, startPath, auth }
    var PK = 'wigo.tour.cursor';     // vị trí con trỏ lần trước (để lướt liên tục qua các trang)
    var AK = 'wigo.tour.auto';       // đã thử tự mở tour chào mừng trong phiên này (theo uid)
    var cfg = { authenticated: false, uid: '', autoStart: null, seenUrl: '', contextUrl: '', guideUrl: '/Guide' };
    var state = null, tour = null, steps = [], drv = null, cursorEl = null, cur = null, token = 0;
    var reduce = !!(window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches);

    /* ------------------------------------------------------------------ tiện ích */
    function sget(k) { try { return window.sessionStorage.getItem(k); } catch (e) { return null; } }
    function sset(k, v) { try { window.sessionStorage.setItem(k, v); } catch (e) { /* storage bị chặn: tour một trang vẫn chạy */ } }
    function sdel(k) { try { window.sessionStorage.removeItem(k); } catch (e) { } }
    function load() { try { return JSON.parse(sget(SK)); } catch (e) { return null; } }
    function save() { if (state) sset(SK, JSON.stringify(state)); }
    function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
    function has(list, v) { return !!list && list.indexOf(v) >= 0; }
    function anyIn(need, have) { return !!need && need.some(function (r) { return has(have, r); }); }
    function toast(msg) {
        if (window.wigoToast) window.wigoToast('Hướng dẫn', msg, 'warning'); else window.alert(msg);
    }
    function findTour(id) {
        var all = (window.WigoTours && window.WigoTours.tours) || [];
        for (var i = 0; i < all.length; i++) if (all[i].id === id) return all[i];
        return null;
    }

    /* ------------------------------------------------------------------ điều kiện chạy + biến mẫu */
    function guestTokenFromUrl() {
        var m = /^\/g\/([^\/?#]+)/i.exec(window.location.pathname);
        return m && m[1] !== 'done' ? decodeURIComponent(m[1]) : null;
    }

    /** Kết quả { ok, vars, project, reason } cho một tour với ngữ cảnh người dùng (ctx = { systemRoles, projects[] }). */
    function eligibility(t, ctx, preferredId, extra) {
        var req = t.requires || {};
        var sys = (ctx && ctx.systemRoles) || [];
        var projects = (ctx && ctx.projects) || [];
        extra = extra || {};
        if (t.guest) {
            var tokenGuest = extra.guestToken || guestTokenFromUrl();
            var proj = null;
            if (!tokenGuest) {
                for (var i = 0; i < projects.length; i++) if (projects[i].guestToken && (!preferredId || projects[i].id === preferredId)) { proj = projects[i]; break; }
                if (!proj) for (var j = 0; j < projects.length; j++) if (projects[j].guestToken) { proj = projects[j]; break; }
                tokenGuest = proj && proj.guestToken;
            }
            return tokenGuest ? { ok: true, vars: { guestToken: tokenGuest }, project: proj } : { ok: false, reason: req.text || 'Chưa có link nộp cho người ngoài.' };
        }
        if (req.sys && !anyIn(req.sys, sys)) return { ok: false, reason: req.text || 'Vai trò của bạn không dùng tính năng này.' };
        var cand = projects.filter(function (p) { return !req.proj || has(req.proj, p.role); });
        if (req.proj && !cand.length) return { ok: false, reason: req.text || 'Bạn chưa có vai trò phù hợp ở dự án nào.' };
        if (t.prefer) {
            var pref = cand.filter(function (p) { return has(t.prefer, p.role); });
            if (pref.length) cand = pref;
        }
        var chosen = null;
        for (var k = 0; k < cand.length; k++) if (preferredId && cand[k].id === preferredId) chosen = cand[k];
        chosen = chosen || cand[0] || null;
        var vars = chosen ? { projectId: chosen.id, expenseId: chosen.expenseId, refundExpenseId: chosen.refundExpenseId, guestToken: chosen.guestToken } : {};
        return { ok: true, vars: vars, project: chosen };
    }

    function fill(tpl, vars) {
        var missing = false;
        var out = tpl.replace(/\{(\w+)\}/g, function (_, k) {
            var v = vars[k];
            if (v == null || v === '') { missing = true; return ''; }
            return encodeURIComponent(v);
        });
        return missing ? null : out;
    }

    /** Bước thô → bước cụ thể: điền mẫu URL, bỏ bước thiếu giá trị (trừ khi có fallbackPage), lọc theo vai trò hệ thống. */
    function resolve(t, st) {
        var out = [], prev = t.startPage ? fill(t.startPage, st.vars) : st.startPath, skipping = false;
        t.steps.forEach(function (s) {
            if (s.onlySys && !anyIn(s.onlySys, st.sys)) return;
            var url = prev;
            if (s.page) {
                url = fill(s.page, st.vars);
                if (url == null && s.fallbackPage) url = fill(s.fallbackPage, st.vars);
                if (url == null) { skipping = true; return; }
                skipping = false; prev = url;
            } else if (skipping) { return; }
            out.push({ url: url, el: s.el, elMobile: s.elMobile, missingNote: s.missingNote, title: s.title, text: s.text, side: s.side, align: s.align });
        });
        return out;
    }

    function norm(p) { return (p || '').replace(/\/+$/, '').toLowerCase() || '/'; }
    function samePage(url) {
        var a = document.createElement('a');
        a.href = url;
        if (norm(a.pathname) !== norm(window.location.pathname)) return false;
        if (!a.search) return true;
        var want = new URLSearchParams(a.search), have = new URLSearchParams(window.location.search), ok = true;
        want.forEach(function (v, k) { if ((have.get(k) || '').toLowerCase() !== v.toLowerCase()) ok = false; });
        return ok;
    }
    function onBlockedPage() { return /^\/account\/(login|memberlogin|accessdenied)/i.test(window.location.pathname); }

    /* ------------------------------------------------------------------ phần tử đích */
    function visible(el) {
        var r = el.getBoundingClientRect();
        if (r.width < 2 || r.height < 2) return false;
        var cs = window.getComputedStyle(el);
        return cs.visibility !== 'hidden' && cs.display !== 'none';
    }
    /** Phần tử nhìn thấy đầu tiên khớp bộ chọn (menu bên trái có hai bản: desktop và hộp thoại di động). */
    function findEl(sel) {
        if (!sel) return null;
        var list;
        try { list = document.querySelectorAll(sel); } catch (e) { return null; }
        for (var i = 0; i < list.length; i++) if (visible(list[i])) return list[i];
        return null;
    }

    /* ------------------------------------------------------------------ con trỏ chuột giả */
    var ARROW = '<svg viewBox="0 0 28 28" width="28" height="28" xmlns="http://www.w3.org/2000/svg"><path d="M3 2.2l18.4 9.2c.9.5.8 1.8-.2 2.1l-7.2 2.2-3.2 7c-.4.9-1.7.9-2.1 0L3 2.2z" fill="#5b2daa" stroke="#fff" stroke-width="1.6" stroke-linejoin="round"/></svg><span class="wt-ripple"></span>';
    function ensureCursor() {
        if (cursorEl) return;
        cursorEl = document.createElement('div');
        cursorEl.id = 'wigoTourCursor';
        cursorEl.setAttribute('aria-hidden', 'true');
        cursorEl.innerHTML = ARROW;
        document.body.appendChild(cursorEl);
        var p = null;
        try { p = JSON.parse(sget(PK)); } catch (e) { }
        place(p && typeof p.x === 'number' ? p.x : window.innerWidth - 90, p && typeof p.y === 'number' ? p.y : window.innerHeight - 90, true);
    }
    function place(x, y, instant) {
        cursorEl.style.transition = instant || reduce ? 'none' : 'transform 600ms cubic-bezier(.22,.8,.3,1)';
        cursorEl.style.transform = 'translate(' + Math.round(x) + 'px,' + Math.round(y) + 'px)';
        cur = { x: x, y: y };
        sset(PK, JSON.stringify(cur));
    }
    /** Lướt tới giữa phần tử (hoặc giữa màn hình khi không có), ~600 ms; chế độ giảm chuyển động thì nhảy thẳng. */
    function glide(el, done) {
        ensureCursor();
        var x = window.innerWidth / 2, y = window.innerHeight / 2;
        if (el) {
            var r = el.getBoundingClientRect();
            x = r.left + r.width / 2; y = r.top + r.height / 2;
        }
        x = Math.max(12, Math.min(window.innerWidth - 24, x));
        y = Math.max(12, Math.min(window.innerHeight - 24, y));
        document.body.classList.add('wt-moving');
        place(x, y, false);
        window.setTimeout(function () {
            cursorEl.classList.remove('wt-click');
            void cursorEl.offsetWidth;
            if (el && !reduce) cursorEl.classList.add('wt-click');
            done();
        }, reduce ? 0 : 640);
    }

    /* ------------------------------------------------------------------ vòng đời */
    function destroyDriver() {
        if (drv) { try { drv.destroy(); } catch (e) { } drv = null; }
    }
    function teardown() {
        token++;
        destroyDriver();
        if (cursorEl) { cursorEl.remove(); cursorEl = null; }
        document.body.classList.remove('wt-moving');
        sdel(SK);
        state = null; tour = null; steps = [];
    }
    function markSeen() {
        if (!cfg.authenticated || !cfg.seenUrl) return;
        var input = document.querySelector('#wigoTourToken input[name="__RequestVerificationToken"]');
        if (!input) return;
        var body = new URLSearchParams();
        body.set('__RequestVerificationToken', input.value);
        try { fetch(cfg.seenUrl, { method: 'POST', credentials: 'same-origin', headers: { 'X-Requested-With': 'fetch' }, body: body }); } catch (e) { }
    }
    function finish() {
        var welcome = tour && tour.welcome;
        teardown();
        if (welcome) markSeen();
    }
    function abort(msg) { teardown(); toast(msg); }
    function skip() { finish(); }

    function next() { if (!state) return; if (state.i + 1 >= steps.length) finish(); else show(state.i + 1); }
    function prev() { if (!state || state.i <= 0) return; show(state.i - 1); }

    function show(i) {
        if (!state) return;
        state.i = i; save();
        var s = steps[i];
        if (onBlockedPage()) return abort('Hướng dẫn dừng lại: bạn cần đăng nhập hoặc chưa đủ quyền mở trang này.');
        if (!samePage(s.url)) {
            if (state.navFor === i) return abort('Hướng dẫn dừng lại: không mở được trang này (có thể bạn chưa đủ quyền hoặc dữ liệu đã thay đổi).');
            state.navFor = i; save();
            window.location.href = s.url;
            return;
        }
        state.navFor = null; save();
        var my = ++token;
        var go = function () { if (my === token) present(i); };
        if (document.readyState === 'complete') window.setTimeout(go, 150);
        else window.addEventListener('load', function () { window.setTimeout(go, 250); }, { once: true });
    }

    function present(i) {
        var s = steps[i], el = null, tries = 0, my = token;
        (function pick() {
            el = findEl(s.el) || findEl(s.elMobile);   // elMobile: phần tử thay thế khi đích nằm trong ngăn kéo menu đóng
            // Trang vừa tải xong: icon / bố cục có thể chưa ổn định, thử lại ngắn trước khi coi là thiếu.
            if (!el && s.el && tries++ < 4) { window.setTimeout(function () { if (my === token) pick(); }, 150); return; }
            if (el) { try { el.scrollIntoView({ block: 'center', inline: 'nearest', behavior: 'instant' }); } catch (e) { el.scrollIntoView(); } }
            glide(el, function () { if (my === token && state && state.i === i) drive(i, s, el); });
        })();
    }

    function drive(i, s, el) {
        var last = i === steps.length - 1;
        var note = !el && s.el ? '<p class="wt-note">' + esc(s.missingNote || '(Mục này chưa có dữ liệu trong dự án)') + '</p>' : '';
        var html = '<div class="wt-body">' + esc(s.text) + '</div>' + note +
            '<div class="wt-meta"><span class="wt-count">Bước ' + (i + 1) + ' / ' + steps.length + '</span><button type="button" class="wt-skip" data-wt-skip>Bỏ qua</button></div>';
        var popover = {
            title: esc(s.title), description: html, side: s.side || 'bottom', align: s.align || 'center',
            showButtons: i === 0 ? ['next', 'close'] : ['previous', 'next', 'close'],
            nextBtnText: last ? 'Hoàn tất' : 'Tiếp', prevBtnText: 'Quay lại',
            onNextClick: next, onPrevClick: prev, onCloseClick: skip
        };
        if (!drv) {
            drv = window.driver.js.driver({
                allowClose: false, disableActiveInteraction: true, animate: !reduce, smoothScroll: false,
                overlayColor: '#1c1330', overlayOpacity: 0.62, stagePadding: 8, stageRadius: 12, popoverClass: 'wigo-tour-popover'
            });
        }
        document.body.classList.remove('wt-moving');
        drv.highlight(el ? { element: el, popover: popover } : { popover: popover });
    }

    /* ------------------------------------------------------------------ vào / ra */
    function withContext(t, opts, cb) {
        if (opts.ctx) return cb(opts.ctx);
        if (t.guest && !cfg.authenticated) return cb({ systemRoles: [], projects: [] });
        if (!cfg.authenticated || !cfg.contextUrl) return cb({ systemRoles: [], projects: [] });
        fetch(cfg.contextUrl, { credentials: 'same-origin', headers: { 'Accept': 'application/json' } })
            .then(function (r) { if (!r.ok) throw new Error(r.status); return r.json(); })
            .then(cb)
            .catch(function () { toast('Không tải được dữ liệu để chạy hướng dẫn. Hãy thử lại sau.'); });
    }

    function start(id, opts) {
        opts = opts || {};
        var t = findTour(id);
        if (!t) return;
        if (!window.driver || !window.driver.js) { toast('Không tải được thư viện hướng dẫn (driver.js). Kiểm tra kết nối mạng rồi thử lại.'); return; }
        teardown();
        withContext(t, opts, function (ctx) {
            var el = eligibility(t, ctx, opts.projectId, opts);
            if (!el.ok) { toast(el.reason); return; }
            state = { id: id, i: 0, sys: ctx.systemRoles || [], vars: el.vars, navFor: null, startPath: window.location.pathname + window.location.search, auth: cfg.authenticated };
            tour = t;
            steps = resolve(t, state);
            if (!steps.length) { teardown(); toast('Hướng dẫn này chưa có bước nào chạy được với dữ liệu hiện tại.'); return; }
            save();
            show(0);
        });
    }

    function resume() {
        var s = load();
        if (!s) return false;
        var t = findTour(s.id);
        if (!t || !!s.auth !== !!cfg.authenticated || !window.driver) { sdel(SK); return false; }
        state = s; tour = t; steps = resolve(t, s);
        if (!steps.length || s.i >= steps.length) { teardown(); return false; }
        show(s.i);
        return true;
    }

    function init(c) {
        cfg = Object.assign(cfg, c || {});
        document.addEventListener('click', function (e) {
            if (e.target.closest && e.target.closest('[data-wt-skip]')) { e.preventDefault(); skip(); }
        });
        document.addEventListener('keydown', function (e) { if (e.key === 'Escape' && state) skip(); });
        window.addEventListener('resize', function () { if (state && drv) { try { drv.refresh(); } catch (er) { } } });
        if (resume()) return;
        if (cfg.autoStart && sget(AK) !== cfg.uid) { sset(AK, cfg.uid); start(cfg.autoStart, { auto: true }); }
    }

    window.WigoTour = { init: init, start: start, stop: skip, eligibility: eligibility };
})();
