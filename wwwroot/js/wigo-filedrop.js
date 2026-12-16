// Ô chọn file đẹp cho mọi input[type=file][data-wigo-file].
// Input thật vẫn nằm trong form (sr-only) nên required, POST và bàn phím giữ nguyên.
// Thuộc tính: data-hint (dòng gợi ý), data-label (tiêu đề ô, mặc định "Chọn file hoặc kéo thả vào đây").
(function () {
    'use strict';

    var ICON_UPLOAD = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" class="h-5 w-5"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="17 8 12 3 7 8"/><line x1="12" y1="3" x2="12" y2="15"/></svg>';

    function formatSize(bytes) {
        if (bytes >= 1048576) return (bytes / 1048576).toFixed(1).replace('.', ',') + ' MB';
        return Math.max(1, Math.round(bytes / 1024)) + ' KB';
    }

    // Kiểm tra file theo thuộc tính accept (đuôi .pdf, MIME đầy đủ, hoặc image/*).
    function accepts(accept, file) {
        if (!accept) return true;
        var name = (file.name || '').toLowerCase(), type = (file.type || '').toLowerCase();
        return accept.split(',').some(function (raw) {
            var rule = raw.trim().toLowerCase();
            if (!rule) return false;
            if (rule.charAt(0) === '.') return name.endsWith(rule);
            if (rule.slice(-2) === '/*') return type.indexOf(rule.slice(0, -1)) === 0;
            return type === rule;
        });
    }

    function enhance(input) {
        if (input.dataset.wigoFileReady) return;
        input.dataset.wigoFileReady = '1';
        input.classList.add('sr-only');
        input.multiple = false;
        var compact = input.hasAttribute('data-compact');
        function short(n) { return window.wigoShortName ? window.wigoShortName(n, compact ? 22 : 32) : n; }

        var box = document.createElement('div');
        box.className = 'group relative flex w-full cursor-pointer rounded-2xl border border-dashed border-primary/20 bg-white/60 p-4 transition-all hover:border-primary/50 hover:bg-secondary/30 ' + (compact ? 'min-h-36 flex-1 flex-col items-center justify-center gap-2 text-center' : 'min-h-28 items-center gap-3 text-left');
        if (compact && input.parentElement) input.parentElement.classList.add('flex', 'flex-col');
        input.insertAdjacentElement('afterend', box);

        var message = document.createElement('p');
        message.className = 'mt-1 hidden min-w-0 text-xs font-medium text-destructive [overflow-wrap:anywhere]';
        message.setAttribute('role', 'alert');
        box.insertAdjacentElement('afterend', message);

        function setFocusRing(on) {
            ['border-primary', 'ring-3', 'ring-ring/15'].forEach(function (c) { box.classList.toggle(c, on); });
        }
        function setDrag(on) {
            ['border-primary', 'bg-secondary/50'].forEach(function (c) { box.classList.toggle(c, on); });
        }
        function showError(text) {
            message.textContent = text;
            message.classList.toggle('hidden', !text);
        }
        function button(text, onClick) {
            var b = document.createElement('button');
            b.type = 'button';
            b.className = 'btn btn-outline btn-sm';
            b.textContent = text;
            b.addEventListener('click', function (e) { e.stopPropagation(); onClick(); });
            return b;
        }

        var objectUrl = null;
        function releaseUrl() { if (objectUrl) { URL.revokeObjectURL(objectUrl); objectUrl = null; } }

        function renderEmpty() {
            releaseUrl();
            box.replaceChildren();
            var icon = document.createElement('span');
            icon.className = 'grid h-11 w-11 shrink-0 place-items-center rounded-2xl border border-primary/10 bg-secondary text-primary shadow-sm';
            icon.innerHTML = ICON_UPLOAD;
            var text = document.createElement('span');
            if (compact) text.className = 'block max-w-full';
            var title = document.createElement('strong');
            title.className = 'block text-sm text-brand-ink';
            title.textContent = input.dataset.label || (compact ? 'Chọn hoặc kéo thả file' : 'Chọn file hoặc kéo thả vào đây');
            text.appendChild(title);
            if (input.dataset.hint) {
                var hint = document.createElement('span');
                hint.className = 'mt-1 block text-[11px] text-muted-foreground' + (compact ? ' truncate' : '');
                hint.textContent = input.dataset.hint;
                text.appendChild(hint);
            }
            box.append(icon, text);
        }

        function renderFile(file) {
            releaseUrl();
            box.replaceChildren();
            var thumb;
            if (file.type && file.type.indexOf('image/') === 0) {
                objectUrl = URL.createObjectURL(file);
                thumb = document.createElement('img');
                thumb.src = objectUrl;
                thumb.alt = 'Xem trước';
                thumb.className = 'h-14 w-14 shrink-0 rounded-xl border border-primary/10 object-cover';
            } else {
                thumb = document.createElement('span');
                var isPdf = file.type === 'application/pdf' || /\.pdf$/i.test(file.name);
                thumb.className = 'grid h-14 w-14 shrink-0 place-items-center rounded-xl border border-primary/10 bg-secondary text-xs font-semibold text-primary';
                thumb.textContent = isPdf ? 'PDF' : 'FILE';
            }
            var info = document.createElement('span');
            info.className = compact ? 'block w-full min-w-0' : 'min-w-0 flex-1';
            var name = document.createElement('strong');
            name.className = 'block min-w-0 max-w-full text-sm text-brand-ink [overflow-wrap:anywhere]';
            name.textContent = short(file.name);
            name.title = file.name;
            var size = document.createElement('span');
            size.className = 'mt-0.5 block text-[11px] text-muted-foreground';
            size.textContent = formatSize(file.size);
            info.append(name, size);
            var actions = document.createElement('span');
            actions.className = 'flex shrink-0 gap-2' + (compact ? ' flex-wrap justify-center' : '');
            actions.append(
                button('Đổi file', function () { input.click(); }),
                button('Bỏ chọn', function () { input.value = ''; render(); showError(''); })
            );
            box.append(thumb, info, actions);
        }

        function render() {
            var file = input.files && input.files[0];
            if (file) renderFile(file); else renderEmpty();
        }

        input.addEventListener('change', function () { showError(''); render(); });
        input.addEventListener('focus', function () { setFocusRing(true); });
        input.addEventListener('blur', function () { setFocusRing(false); });
        if (input.form) input.form.addEventListener('reset', function () { showError(''); setTimeout(render, 0); });

        box.addEventListener('click', function () { input.click(); });
        ['dragenter', 'dragover'].forEach(function (type) {
            box.addEventListener(type, function (e) { e.preventDefault(); setDrag(true); });
        });
        ['dragleave', 'dragend'].forEach(function (type) {
            box.addEventListener(type, function () { setDrag(false); });
        });
        box.addEventListener('drop', function (e) {
            e.preventDefault();
            setDrag(false);
            var files = e.dataTransfer && e.dataTransfer.files;
            if (!files || !files.length) return;
            var file = files[0];
            if (!accepts(input.getAttribute('accept'), file)) {
                showError('File "' + short(file.name) + '" không đúng định dạng.' + (input.dataset.hint ? ' ' + input.dataset.hint + '.' : ''));
                return;
            }
            var transfer = new DataTransfer();
            transfer.items.add(file);
            input.files = transfer.files;
            input.dispatchEvent(new Event('change', { bubbles: true }));
        });

        render();
    }

    function init() { document.querySelectorAll('input[type=file][data-wigo-file]').forEach(enhance); }
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init); else init();
    window.wigoFileDrop = { init: init };
})();
