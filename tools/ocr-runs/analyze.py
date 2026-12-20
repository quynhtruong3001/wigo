#!/usr/bin/env python3
"""Phân tích kết quả một (hoặc hai) lần chạy /OcrLab, xuất Markdown ra stdout.

Chỉ dùng thư viện chuẩn. Trên Windows chạy với PYTHONIOENCODING=utf-8.

Dùng:
  python analyze.py --results run1-results.csv --samples run1-samples.csv
  python analyze.py --results run1-results.csv --samples run1-samples.csv \
                    --results2 run2-results.csv --samples2 run2-samples.csv
  Thêm --label1 "Lần #1" --label2 "Lần #2" để đổi tên; --no-details bỏ danh sách từng lỗi.

Cờ *Correct trong CSV là ảnh chụp tại thời điểm chạy (do app chấm), script không chấm lại.
Dòng có ErrorKind khác rỗng (lời gọi lỗi) được tách riêng, không tính vào bảng từng trường.
"""
import argparse
import collections
import csv
import json
import sys

# (tên hiển thị, cột cờ đúng, cột đáp án ở samples, cột giá trị model trả ở results)
FIELDS = [
    ("Amount", "AmountCorrect", "ExpectedAmount", "Amount"),
    ("Date", "DateCorrect", "ExpectedDate", "TransactionDate"),
    ("Merchant", "MerchantCorrect", "ExpectedMerchant", "Merchant"),
    ("Invoice", "InvoiceCorrect", "ExpectedInvoiceNumber", "InvoiceNumber"),
    ("Discount", "DiscountCorrect", "ExpectedDiscount", "DiscountAmount"),
    ("Subtotal", "SubtotalCorrect", "ExpectedSubtotal", "Subtotal"),
    ("Adjustments", "AdjustmentsCorrect", "ExpectedAdjustmentsJson", "AdjustmentsJson"),
    ("Items", "ItemsCorrect", "ExpectedItemsJson", "ItemsJson"),
]


def read_csv(path):
    with open(path, encoding="utf-8-sig", newline="") as f:
        return list(csv.DictReader(f))


def num(v):
    try:
        return float(v)
    except (TypeError, ValueError):
        return None


def pct(sorted_vals, p):
    if not sorted_vals:
        return None
    k = (len(sorted_vals) - 1) * p
    lo = int(k)
    hi = min(lo + 1, len(sorted_vals) - 1)
    return sorted_vals[lo] + (sorted_vals[hi] - sorted_vals[lo]) * (k - lo)


def secs(ms):
    return "-" if ms is None else f"{ms / 1000:.1f}"


def esc(s):
    return (s or "").replace("|", "\\|").replace("\n", " ")


def short_json(s, limit=160):
    """Rút gọn JSON thành chuỗi ngắn để đọc: bỏ khoảng trắng, cắt độ dài."""
    if not s:
        return ""
    try:
        s = json.dumps(json.loads(s), ensure_ascii=False, separators=(",", ":"))
    except ValueError:
        pass
    return s if len(s) <= limit else s[: limit - 1] + "…"


def is_err(r):
    return bool((r.get("ErrorKind") or "").strip())


def wrong_fields(r):
    """Danh sách tên trường bị chấm sai (cờ == 'False') của một dòng không lỗi."""
    return [n for n, flag, _, _ in FIELDS if (r.get(flag) or "").strip() == "False"]


def model_order(rows):
    seen = []
    for r in rows:
        if r["ModelKey"] not in seen:
            seen.append(r["ModelKey"])
    return seen


def fmt_expected(field, s):
    if field in ("Adjustments", "Items"):
        return short_json(s)
    return s or ""


def fmt_actual(field, r, col):
    v = r.get(col) or ""
    if field in ("Adjustments", "Items"):
        return short_json(v)
    if field == "Date":
        return v
    return v


def norm_expected_date(s):
    """ExpectedDate xuất từ SQL Server dạng 'M/D/YYYY h:mm:ss AM'; rút về YYYY-MM-DD để dễ so."""
    s = (s or "").strip()
    if not s:
        return ""
    d = s.split(" ")[0]
    parts = d.split("/")
    if len(parts) == 3 and all(p.isdigit() for p in parts):
        return f"{int(parts[2]):04d}-{int(parts[0]):02d}-{int(parts[1]):02d}"
    return s


def expected_value(field, sample, col):
    v = sample.get(col, "")
    if field == "Date":
        return norm_expected_date(v)
    return v


def model_table(rows, models, label):
    out = [f"### Bảng theo model — {label}", ""]
    header = ["Chỉ số"] + models
    out.append("| " + " | ".join(header) + " |")
    out.append("|" + "---|" * len(header))
    by = {m: [r for r in rows if r["ModelKey"] == m] for m in models}

    def row(name, fn):
        out.append("| " + " | ".join([name] + [fn(by[m]) for m in models]) + " |")

    row("Số lời gọi", lambda rs: str(len(rs)))
    kinds = sorted({(r.get("ErrorKind") or "").strip() for r in rows if is_err(r)})
    for k in kinds:
        row(f"Lỗi `{k}`", lambda rs, k=k: str(sum(1 for r in rs if (r.get("ErrorKind") or "").strip() == k)))
    row("Lỗi (tổng)", lambda rs: str(sum(1 for r in rs if is_err(r))))
    for name, flag, _, _ in FIELDS:
        def f(rs, flag=flag):
            ok = [r for r in rs if not is_err(r) and (r.get(flag) or "").strip() != ""]
            good = sum(1 for r in ok if r[flag].strip() == "True")
            return f"{good}/{len(ok)}"
        row(f"{name} đúng/chấm", f)

    def full(rs):
        good = sum(1 for r in rs if not is_err(r) and not wrong_fields(r))
        return f"**{good}**/{len(rs)}"
    row("Mẫu đúng toàn bộ", full)

    def lat(rs, p):
        v = sorted(num(r["ElapsedMs"]) for r in rs if num(r.get("ElapsedMs")) is not None)
        return secs(pct(v, p))
    row("Độ trễ p50 (s)", lambda rs: lat(rs, 0.5))
    row("Độ trễ p90 (s)", lambda rs: lat(rs, 0.9))
    row("Độ trễ lớn nhất (s)", lambda rs: lat(rs, 1.0))
    row("Token vào (tổng)", lambda rs: f"{int(sum(num(r['InputTokens']) or 0 for r in rs)):,}")
    row("Token ra (tổng)", lambda rs: f"{int(sum(num(r['OutputTokens']) or 0 for r in rs)):,}")
    row("Chi phí (USD)", lambda rs: f"{sum(num(r['CostUsd']) or 0 for r in rs):.4f}")
    tot = sum(num(r["CostUsd"]) or 0 for r in rows)
    out += ["", f"Tổng chi phí cả lần chạy: **{tot:.4f} USD** ({len(rows)} lời gọi).", ""]
    return out


def error_list(rows, samples, label):
    out = [f"### Lời gọi lỗi — {label}", ""]
    errs = [r for r in rows if is_err(r)]
    if not errs:
        out += ["Không có lời gọi lỗi.", ""]
        return out
    out.append("| Mẫu | Model | ErrorKind | Thời gian (s) | Token ra |")
    out.append("|---|---|---|---|---|")
    for r in sorted(errs, key=lambda r: (int(r["SampleId"]), r["ModelKey"])):
        out.append(f"| #{r['SampleId']} | {r['ModelKey']} | {r['ErrorKind']} | {secs(num(r['ElapsedMs']))} | {r['OutputTokens'] or '-'} |")
    out.append("")
    return out


def wrong_list(rows, samples, label):
    out = [f"### Từng trường sai — {label}", ""]
    wrong = []
    for r in rows:
        if is_err(r):
            continue
        for name, flag, ecol, acol in FIELDS:
            if (r.get(flag) or "").strip() == "False":
                wrong.append((int(r["SampleId"]), name, r["ModelKey"], r, ecol, acol))
    if not wrong:
        out += ["Không có trường nào sai.", ""]
        return out
    out.append("| Mẫu | Trường | Model | Đáp án | Model trả |")
    out.append("|---|---|---|---|---|")
    for sid, name, m, r, ecol, acol in sorted(wrong, key=lambda x: (x[0], x[1], x[2])):
        s = samples.get(r["SampleId"], {})
        exp = expected_value(name, s, ecol)
        exp = fmt_expected(name, exp)
        act = fmt_actual(name, r, acol)
        extra = ""
        if name in ("Items", "Adjustments"):
            extra = f" (khớp {r.get(name + 'Matched') or '?'}/{r.get(name + 'Expected') or '?'}, thừa {r.get(name + 'Extra') or '0'})"
        out.append(f"| #{sid} | {name} | {m} | `{esc(exp) or '(trống)'}` | `{esc(act) or '(trống)'}`{extra} |")
    out.append("")
    return out


def common_failures(rows, samples, label, nmodels):
    """Mẫu + trường mà từ 2 model trở lên cùng sai: nghi đáp án / chấm / prompt."""
    out = [f"### Mẫu nhiều model cùng sai một trường — {label}", ""]
    by = collections.defaultdict(list)
    for r in rows:
        if is_err(r):
            continue
        for name, flag, ecol, acol in FIELDS:
            if (r.get(flag) or "").strip() == "False":
                by[(int(r["SampleId"]), name)].append(r)
    hits = {k: v for k, v in by.items() if len(v) >= 2}
    if not hits:
        out += ["Không có mẫu nào mà từ 2 model trở lên cùng sai một trường.", ""]
        return out
    out.append("Từ 2 model trở lên cùng sai một trường trên một mẫu → **nghi đáp án / cách chấm / prompt** hơn là lỗi model. "
               "Cột cuối cho biết các model có trả cùng một giá trị hay không.")
    out.append("")
    out.append("| Mẫu | Trường | Số model sai | Model | Đáp án | Giá trị model trả |")
    out.append("|---|---|---|---|---|---|")
    for (sid, name), rs in sorted(hits.items()):
        ecol, acol = next((e, a) for n, _, e, a in FIELDS if n == name)
        s = samples.get(str(sid), {})
        exp = fmt_expected(name, expected_value(name, s, ecol))
        vals = [fmt_actual(name, r, acol) for r in rs]
        same = "cùng giá trị" if len(set(vals)) == 1 else "khác nhau"
        outv = "; ".join(f"{r['ModelKey']}=`{esc(v) or '(trống)'}`" for r, v in zip(rs, vals))
        out.append(f"| #{sid} | {name} | {len(rs)}/{nmodels} | {', '.join(r['ModelKey'] for r in rs)} | `{esc(exp) or '(trống)'}` | {same}: {outv} |")
    out.append("")
    return out


def compare(rows1, rows2, models, l1, l2):
    out = [f"### So sánh {l1} → {l2}", ""]
    idx1 = {(r["SampleId"], r["ModelKey"]): r for r in rows1}
    idx2 = {(r["SampleId"], r["ModelKey"]): r for r in rows2}
    out.append("| Model | Đúng toàn bộ " + l1 + " | Đúng toàn bộ " + l2 + " | Lỗi gọi " + l1 + " → " + l2 + " | Trường cải thiện | Trường tụt (hồi quy) |")
    out.append("|---|---|---|---|---|---|")
    detail = []
    for m in models:
        imp = reg = 0
        f1 = f2 = e1 = e2 = 0
        sids = sorted({k[0] for k in idx1 if k[1] == m} | {k[0] for k in idx2 if k[1] == m}, key=int)
        for sid in sids:
            a, b = idx1.get((sid, m)), idx2.get((sid, m))
            if a and is_err(a):
                e1 += 1
            if b and is_err(b):
                e2 += 1
            if a and not is_err(a) and not wrong_fields(a):
                f1 += 1
            if b and not is_err(b) and not wrong_fields(b):
                f2 += 1
            if not a or not b or is_err(a) or is_err(b):
                continue  # lời gọi lỗi chỉ đếm ở cột "Lỗi gọi", không so từng trường
            for name, flag, _, _ in FIELDS:
                va = (a.get(flag) or "").strip()
                vb = (b.get(flag) or "").strip()
                if va == vb or "" in (va, vb):
                    continue
                if va == "False" and vb == "True":
                    imp += 1
                    detail.append((m, int(sid), name, "cải thiện", va, vb))
                elif va == "True" and vb == "False":
                    reg += 1
                    detail.append((m, int(sid), name, "tụt", va, vb))
        n = len(sids)
        out.append(f"| {m} | {f1}/{n} | {f2}/{n} | {e1} → {e2} | {imp} | {reg} |")
    out.append("")
    out.append("Lời gọi lỗi (timeout, JSON hỏng...) không có giá trị để so từng trường nên chỉ đếm ở cột Lỗi gọi. Lưu ý: mỗi lần chạy chỉ là một mẫu ngẫu nhiên của model (không xác định), nên một trường đổi trạng thái giữa hai lần có thể do ngẫu nhiên chứ không chỉ do thay đổi prompt/code.")
    out.append("")
    if detail:
        out.append("| Model | Mẫu | Trường | Thay đổi | " + l1 + " | " + l2 + " |")
        out.append("|---|---|---|---|---|---|")
        names = {"True": "đúng", "False": "sai"}
        for m, sid, name, kind, va, vb in sorted(detail, key=lambda d: (d[0], d[1], d[2])):
            out.append(f"| {m} | #{sid} | {name} | {kind} | {names.get(va, va)} | {names.get(vb, vb)} |")
        out.append("")
    return out


def section(rows, samples, label, details):
    models = model_order(rows)
    out = [f"## {label}", ""]
    out += model_table(rows, models, label)
    out += error_list(rows, samples, label)
    out += common_failures(rows, samples, label, len(models))
    if details:
        out += wrong_list(rows, samples, label)
    return out, models


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--results", required=True)
    ap.add_argument("--samples", required=True)
    ap.add_argument("--results2")
    ap.add_argument("--samples2")
    ap.add_argument("--label1", default="Lần #1")
    ap.add_argument("--label2", default="Lần #2")
    ap.add_argument("--no-details", action="store_true")
    a = ap.parse_args()
    if bool(a.results2) != bool(a.samples2):
        ap.error("--results2 và --samples2 phải đi cùng nhau")

    rows1 = read_csv(a.results)
    samples1 = {s["Id"]: s for s in read_csv(a.samples)}
    out, models = section(rows1, samples1, a.label1, not a.no_details)
    if a.results2:
        rows2 = read_csv(a.results2)
        samples2 = {s["Id"]: s for s in read_csv(a.samples2)}
        o2, models2 = section(rows2, samples2, a.label2, not a.no_details)
        out += o2
        out += ["## So sánh hai lần chạy", ""]
        out += compare(rows1, rows2, [m for m in models if m in models2], a.label1, a.label2)
    sys.stdout.write("\n".join(out) + "\n")


if __name__ == "__main__":
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    main()
