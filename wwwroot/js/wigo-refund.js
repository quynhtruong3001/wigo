// Phần "Nguồn tiền chi" của form thành viên nộp chứng từ (/Expenses/Create, Views/Shared/_MemberRefund.cshtml) — 1w30.
// - Chọn chi bằng tiền quỹ hay tự ứng trước cần hoàn. Chỉ hiện và gửi thông tin nhận hoàn khi chọn "Tôi ứng trước, cần hoàn" và đang là khoản chi.
// - Điền sẵn ngân hàng / số tài khoản / tên chủ tài khoản từ ảnh mã QR (server đọc ở /Expenses/ReadRefundQr; không đọc được thì nhập tay).
// - Kiểm tra các ô khi cần hoàn TRƯỚC khi gửi (form bị tải lại nếu server từ chối, nên bắt lỗi sớm ở đây).
// Server vẫn kiểm lại mọi thứ; script này chỉ để dễ dùng.
(function () {
    'use strict';
    var box = document.getElementById('memberRefund');
    var form = document.getElementById('memberForm');
    if (!box || !form) return;
    var $ = function (id) { return document.getElementById(id); };
    var fields = $('refundFields'), err = $('refundError');
    var qr = $('refundQr'), bank = $('refundBank'), account = $('refundAccount'), holder = $('refundHolder');
    var status = $('refundQrStatus');
    var IDLE_TEXT = status ? status.textContent : '';

    function txTypeValue() {
        var t = $('txType');
        return (t && t.value) || 'chi';
    }
    function wantsRefund() {
        var checked = box.querySelector('input[name="NeedsRefund"]:checked');
        return !!checked && checked.value === 'true';
    }
    function sync() {
        var on = wantsRefund();
        if (fields) fields.classList.toggle('hidden', !on);
        if (!on && err) { err.textContent = ''; err.classList.add('hidden'); }
        [qr, bank, account, holder].forEach(function (el) { if (el) el.disabled = !on; });
    }
    window.wigoRefund = {
        // Nháp trên server: lưu / khôi phục lựa chọn hoàn tiền và tài khoản nhận (ảnh QR không lưu, chỉ cần các ô đã điền).
        get: function () {
            return { needsRefund: wantsRefund(), bank: bank ? bank.value : '', account: account ? account.value : '', holder: holder ? holder.value : '' };
        },
        set: function (v) {
            if (!v) return;
            var r = box.querySelector('input[name="NeedsRefund"][value="' + (v.needsRefund ? 'true' : 'false') + '"]');
            if (r && txTypeValue() !== 'thu') r.checked = true;
            sync();   // bật các ô trước khi gán giá trị
            if (bank && v.bank !== undefined) bank.value = v.bank || '';
            if (account && v.account !== undefined) account.value = v.account || '';
            if (holder && v.holder !== undefined) holder.value = v.holder || '';
        },
        onType: function (t) {
            box.classList.toggle('hidden', t === 'thu');
            if (t === 'thu') {
                var no = box.querySelector('input[name="NeedsRefund"][value="false"]');
                if (no) no.checked = true;
            }
            sync();
        }
    };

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
            var res = await fetch(box.dataset.qrUrl, { method: 'POST', body: body });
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

    // ---- kiểm tra trước khi gửi
    function validate() {
        if (!wantsRefund() || txTypeValue() === 'thu') return null;
        if (!bank.value) return ['Vui lòng chọn ngân hàng nhận hoàn tiền.', bank];
        if (!/^\d{6,19}$/.test(account.value.replace(/[\s.\-]/g, ''))) return ['Số tài khoản chỉ gồm chữ số, từ 6 đến 19 chữ số.', account];
        if (!normHolder(holder.value)) return ['Tên chủ tài khoản chỉ gồm chữ cái và khoảng trắng (viết hoa không dấu).', holder];
        return null;
    }
    function guard(e) {
        var bad = validate();
        showError(bad ? bad[0] : '');
        if (bad) { e.preventDefault(); e.stopImmediatePropagation(); bad[1].scrollIntoView({ block: 'center', behavior: 'smooth' }); bad[1].focus(); return false; }
        if (wantsRefund() && txTypeValue() !== 'thu') holder.value = normHolder(holder.value);
        return true;
    }
    box.querySelectorAll('input[name="NeedsRefund"]').forEach(function (r) { r.addEventListener('change', sync); });
    form.addEventListener('submit', guard, true);

    window.wigoRefund.onType(txTypeValue());
})();
