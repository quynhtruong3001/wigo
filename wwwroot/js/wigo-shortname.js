// Rút gọn tên file dài kiểu "phần đầu…phần cuối", giữ đuôi file. Cùng luật với Helpers/FileNames.cs.
window.wigoShortName = function (name, max) {
    name = name == null ? '' : String(name);
    max = max || 32;
    var c = Array.from(name);
    if (c.length <= max) return name;
    var keep = max - 1, dot = c.lastIndexOf('.');
    var ext = dot > 0 && c.length - dot <= 9 ? c.length - dot : 0;
    var head = Math.round(keep * 0.55);
    var tail = Math.max(keep - head, ext);
    head = Math.max(1, keep - tail);
    return c.slice(0, head).join('') + '…' + c.slice(c.length - tail).join('');
};
