// Phần người ngoài của form nộp chứng từ (/g/{token}, Views/Shared/_GuestRefund.cshtml) — 1w1 đợt E.
// - Điền sẵn ngân hàng / số tài khoản / tên chủ tài khoản từ ảnh mã QR (server đọc ở /g/{token}/qr; không đọc được thì nhập tay).
// - Kiểm tra các ô bắt buộc TRƯỚC khi chạy bước kiểm tra chứng từ và trước khi gửi (form bị tải lại nếu server từ chối, nên bắt lỗi sớm ở đây).
// - Đồng bộ họ tên sang SubmitterName / PayerName (hai ô ẩn mà form chung dùng).
// Server vẫn kiểm lại mọi thứ; script này chỉ để dễ dùng.
(function () {
    'use strict';
    var cfg = window.WIGO_GUEST || {};
    var form = document.getElementById('memberForm');
    if (!form) return;
    var $ = function (id) { return document.getElementById(id); };
    var name = $('guestName'), phone = $('guestPhone'), bank = $('guestBank'), account = $('guestAccount'), holder = $('guestHolder'), qr = $('guestQr');
    var status = $('guestQrStatus'), err = $('guestError');
    var IDLE_TEXT = status ? status.textContent : '';

    function digits(v) { return (v || '').replace(/\D/g, ''); }
    function normPhone(v) {
        var d = digits(v);
        if (d.indexOf('84') === 0 && d.length === 11) d = '0' + d.slice(2);
        else if (d.length === 9) d = '0' + d;
        return /^0[35789]\d{8}$/.test(d) ? d : null;
    }
    function normHolder(v) {
        var s = (v || '').replace(/đ/g, 'd').replace(/Đ/g, 'D').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toUpperCase().replace(/\s+/g, ' ').trim();
        return /^[A-Z ]{2,50}$/.test(s) ? s : null;
    }
    function setStatus(text, bad) {
        if (!status) return;
        status.textContent = text;
        status.classList.toggle('text-destructive', !!bad);
        status.classList.toggle('text-muted-foreground', !bad);
    }
    function showError(text) {
        if (!err) return;
        err.textContent = text || '';
        err.classList.toggle('hidden', !text);
        if (text && err.scrollIntoView) err.scrollIntoView({ block: 'center', behavior: 'smooth' });
    }

    function syncNames() {
        var v = name.value.trim();
        ['SubmitterName', 'PayerName'].forEach(function (n) { if (form.elements[n]) form.elements[n].value = v; });
    }
    name.addEventListener('input', syncNames);

    // ---- tải ảnh QR → server đọc → điền sẵn (vẫn sửa được)
    var csrf = function () { return form.querySelector('input[name="__RequestVerificationToken"]').value; };
    qr.addEventListener('change', async function () {
        var file = qr.files && qr.files[0];
        if (!file) { setStatus(IDLE_TEXT, false); return; }
        setStatus('Đang đọc mã QR…', false);
        try {
            var body = new FormData();
            body.append('file', file);
            body.append('__RequestVerificationToken', csrf());
            var res = await fetch(cfg.qrUrl, { method: 'POST', body: body });
            var data = null;
            try { data = await res.json(); } catch (e) { data = null; }
            if (res.status === 429) { setStatus('Bạn thao tác quá nhanh, hãy thử lại sau một phút hoặc nhập số tài khoản.', true); return; }
            if (!res.ok || !data || !data.success) { setStatus((data && data.message) || 'Không đọc được mã QR, hãy nhập số tài khoản.', true); return; }
            if (data.bankKnown) bank.value = data.bin;
            else { setStatus('Đọc được mã QR nhưng ngân hàng (BIN ' + data.bin + ') chưa có trong danh sách, hãy chọn ngân hàng bằng tay.', true); bank.value = ''; }
            account.value = data.accountNumber;
            if (data.accountName) holder.value = data.accountName;
            if (data.bankKnown) setStatus('Đã đọc mã QR: ' + data.bankName + ' · ' + data.accountNumber + '. Hãy kiểm tra lại các ô bên dưới.' + (data.warning ? ' ' + data.warning : ''), !!data.warning);
        } catch (e) { setStatus('Lỗi kết nối khi đọc mã QR, hãy nhập số tài khoản.', true); }
    });

    // ---- kiểm tra trước khi đi tiếp
    function validate() {
        if (name.value.trim().length < 2) return ['Vui lòng nhập họ và tên.', name];
        if (!normPhone(phone.value)) return ['Số điện thoại không hợp lệ (số di động Việt Nam, ví dụ 0901 234 567).', phone];
        if (!bank.value) return ['Vui lòng chọn ngân hàng nhận hoàn tiền.', bank];
        if (!/^\d{6,19}$/.test(account.value.replace(/[\s.\-]/g, ''))) return ['Số tài khoản chỉ gồm chữ số, từ 6 đến 19 chữ số.', account];
        if (!normHolder(holder.value)) return ['Tên chủ tài khoản chỉ gồm chữ cái và khoảng trắng (viết hoa không dấu).', holder];
        return null;
    }
    function guard(e) {
        syncNames();
        var bad = validate();
        showError(bad ? bad[0] : '');
        if (bad) { e.preventDefault(); e.stopImmediatePropagation(); bad[1].focus(); return false; }
        holder.value = normHolder(holder.value);
        return true;
    }
    // Pha capture ở document: chạy trước onclick="wigoMember.read()" / "wigoMember.manual()" của hai nút bước 1.
    document.addEventListener('click', function (e) {
        var t = e.target && e.target.closest ? e.target.closest('#readBtn, #noEvidenceBtn, #voiceBig') : null;
        if (t) guard(e);
    }, true);
    form.addEventListener('submit', function (e) { guard(e); }, true);
    syncNames();
})();
