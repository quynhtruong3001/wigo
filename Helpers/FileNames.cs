using System.Globalization;

namespace Wigo.Helpers;

/// <summary>Rút gọn tên file dài kiểu "phần đầu…phần cuối" (giữ đuôi file). Cùng luật với wigoShortName trong wwwroot/js/wigo-shortname.js.</summary>
public static class FileNames
{
    public static string ShortName(string? name, int max = 32)
    {
        if (string.IsNullOrEmpty(name)) return name ?? "";
        var elems = new List<string>();
        var e = StringInfo.GetTextElementEnumerator(name);
        while (e.MoveNext()) elems.Add((string)e.Current);
        if (elems.Count <= max) return name;
        var keep = max - 1;
        var dot = elems.LastIndexOf(".");
        var ext = dot > 0 && elems.Count - dot <= 9 ? elems.Count - dot : 0;
        var head = (int)Math.Round(keep * 0.55);
        var tail = Math.Max(keep - head, ext);
        head = Math.Max(1, keep - tail);
        return string.Concat(elems.Take(head)) + "…" + string.Concat(elems.Skip(elems.Count - tail));
    }
}
