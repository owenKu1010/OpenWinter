"""繁体转简体（Windows 内建 LCMapStringEx，逐字）。merge_ds.py 末尾对 merged 的中文栏位套用。"""
import ctypes

_SIMPLIFIED = 0x02000000
_KEEP = ('乾坤', '神祇')   # 逐字转换会错的词


def t2s(text):
    if not text:
        return text
    keep = {}
    for i, w in enumerate(_KEEP):
        mark = chr(0xE000 + i)
        if w in text:
            text = text.replace(w, mark)
            keep[mark] = w
    n = len(text.encode('utf-16-le')) // 2
    buf = ctypes.create_unicode_buffer(n * 2 + 1)
    got = ctypes.windll.kernel32.LCMapStringEx('zh-CN', _SIMPLIFIED, text, n, buf, n * 2, None, None, 0)
    assert got > 0, 'LCMapStringEx failed'
    out = buf[:got]
    for mark, w in keep.items():
        out = out.replace(mark, w)
    return out
