#!/usr/bin/env python3
"""Read OpenWinter logs from a player and list what went wrong, grouped, worst first, with the source file to look at.

Usage:  python tools/logcheck/logcheck.py [LOG|FOLDER|ZIP ...] [--repo DIR] [--md OUT.md] [--json OUT.json] [--all]
With no input it reads this computer's logs: Godot's user logs folder for OpenWinter and %APPDATA%/OpenWinter/perf.log.
A folder is read for *.log files (and perf.log); a zip is read the same way without unpacking it.

What it finds, worst first:
  crash      the engine or .NET died (Godot crash handler, "Unhandled exception", "Fatal error")
  exception  a C# exception (stack lines "at Type.Method"); the frames in our code are named with their file
  error      Godot ERROR / SCRIPT ERROR / USER ERROR
  script     the NWScript runner failed a script ([script error])
  missing    a resource the game asked for was not there ([ui] icon ... not found and the like)
  warning    Godot WARNING
  slow       perf.log ticks and frames over the limit (only a summary)
Repeats are counted once: numbers, object ids and timestamps are taken out before comparing.

Exit codes: 0 nothing worse than missing/warning/slow; 1 crash, exception, error or script; 2 nothing could be read.
"""
import argparse, collections, json, os, pathlib, re, sys, zipfile

KINDS = ['crash', 'exception', 'error', 'script', 'missing', 'warning', 'slow']
LABEL = {'crash': '崩潰', 'exception': '例外', 'error': '引擎錯誤', 'script': '腳本錯誤',
         'missing': '缺資源', 'warning': '警告', 'slow': '卡頓'}
SERIOUS = {'crash', 'exception', 'error', 'script'}

SEVERITY = re.compile(r'^(ERROR|SCRIPT ERROR|USER ERROR|WARNING|USER WARNING|SCRIPT WARNING): ?(.*)')
FRAME = re.compile(r'^\s+at (?!: )(?P<where>[\w.`<>+|\[\],]+?)(?:\((?P<args>[^)]*)\))?(?: in (?P<file>.+?):line (?P<line>\d+))?\s*$')
GODOT_AT = re.compile(r'^\s+at: (.*)')
CRASH = re.compile(r'CrashHandlerException|Program crashed with signal|^Unhandled exception\.|^Fatal error\.|'
                   r'Process terminated|StackOverflowException|OutOfMemoryException')
MISSING = re.compile(r'^\[[\w-]+\] .*\b(not found|missing|could not (?:be )?(?:found|load(?:ed)?)|no such)\b', re.I)
SCRIPT = re.compile(r'^\[script error\] ?(.*)')
OWN_ERROR = re.compile(r'^\[[\w-]+\] .*\b(FAIL|failed|error)\b', re.I)
PERF = re.compile(r'^\d\d:\d\d:\d\d\.\d+ \[(?P<what>[\w-]+)\] (?P<ms>\d+) ms(?: / (?P<detail>.*))?')
TIMESTAMP = re.compile(r'^\[log \d\d:\d\d:\d\d\] |^\d\d:\d\d:\d\d(\.\d+)? ')
OURS = ('OpenWinter.', 'Main', 'Client', 'Views.', 'UI.')
# Known causes: (pattern on the title, what it usually means). Add to it when a cause is found.
HINTS = [
    (r"Cannot instantiate C# script .*res://Main\.cs", '遊戲的程式組件沒載入：多半是發行包裡的 .dll 和 .pck 不是同一次建置，或 .NET 組件缺檔。先問玩家怎麼更新的。'),
    (r'\[ui\] icon \S+ not found', '介面圖沒找到：沒裝原版遊戲資料或沒設遊戲路徑時會出現；多數是沒有影響的提示。'),
    (r'NullReferenceException', '有東西是空的：看下面「看這裡」最上面那一行。'),
    (r'KeyNotFoundException|IndexOutOfRange|ArgumentOutOfRange', '表格或清單查不到：常見是 2DA 列號、編號超出範圍，對照玩家裝的 hak／拓展包。'),
    (r'Script error: (\S+)', '模組或 PRC 腳本跑到一半停了：先看是不是我們沒實作的 NWScript 函式。'),
]


def hint(title):
    return next((text for pattern, text in HINTS if re.search(pattern, title)), None)


def normal(text):
    """The text with what changes between repeats taken out."""
    text = TIMESTAMP.sub('', text)
    text = re.sub(r'0x[0-9a-fA-F]+|\b[0-9a-fA-F]{8}\b', '#', text)
    text = re.sub(r'\d+(\.\d+)?', '#', text)
    return text.strip()


class Problem:
    def __init__(self, kind, title, source, line):
        self.kind, self.title, self.count = kind, title, 1
        self.where = [f'{source}:{line}']
        self.detail = []      # the block's own lines, first occurrence
        self.frames = []      # (type.method, repo file or None, line or None)

    def key(self):
        top = next((f[0] for f in self.frames if f[1]), self.frames[0][0] if self.frames else '')
        return (self.kind, normal(self.title), top)

    def to_json(self):
        return {'kind': self.kind, 'title': self.title, 'count': self.count, 'where': self.where[:5],
                'detail': self.detail, 'frames': [{'at': a, 'file': f, 'line': n} for a, f, n in self.frames]}


class SourceIndex:
    """Type name -> repo file, so frames without line info still point somewhere."""

    def __init__(self, repo):
        self.repo, self.types = repo, {}
        if repo is None:
            return
        decl = re.compile(r'^\s*(?:(?:public|internal|private|protected|static|sealed|abstract|partial|readonly|file)\s+)*'
                          r'(?:class|struct|record|interface|enum)\s+(\w+)')
        for top in ('src', 'client'):
            for path in (repo / top).rglob('*.cs') if (repo / top).is_dir() else []:
                if any(p in ('bin', 'obj', '.godot') for p in path.parts):
                    continue
                try:
                    for row in path.read_text(encoding='utf-8', errors='replace').splitlines():
                        if m := decl.match(row):
                            self.types.setdefault(m.group(1), path.relative_to(repo).as_posix())
                except OSError:
                    pass

    def file_of(self, where, file, line):
        if file:
            norm = file.replace('\\', '/')
            for top in ('/src/', '/client/', '/tests/'):
                if top in norm:
                    return top.strip('/') + '/' + norm.split(top, 1)[1], int(line) if line else None
            return None, None
        parts = [p for p in re.split(r'[.+]', re.sub(r'<.*?>|`\d+|\[.*?\]', '', where)) if p]
        for name in reversed(parts[:-1]):        # the method is last; the nearest type before it wins
            if name in self.types:
                return self.types[name], None
        return None, None


def is_ours(where):
    return where.startswith(OURS) and not where.startswith(('Godot.', 'System.'))


def read_inputs(inputs):
    """Yields (name, text) for every log found."""
    for item in inputs:
        path = pathlib.Path(item)
        if path.is_dir():
            for f in sorted(path.rglob('*.log')):
                yield str(f), f.read_text(encoding='utf-8', errors='replace')
        elif path.suffix.lower() == '.zip':
            with zipfile.ZipFile(path) as z:
                for n in sorted(z.namelist()):
                    if n == '说明.txt':      # the report's readme for the player
                        continue
                    if n.lower().endswith(('.log', '.txt')) and not n.endswith('/'):
                        yield f'{path.name}/{n}', z.read(n).decode('utf-8', errors='replace')
        elif path.is_file():
            yield str(path), path.read_text(encoding='utf-8', errors='replace')
        else:
            raise FileNotFoundError(item)


def default_inputs():
    appdata = os.environ.get('APPDATA') or str(pathlib.Path.home() / '.local' / 'share')
    found = []
    logs = pathlib.Path(appdata) / 'Godot' / 'app_userdata' / 'OpenWinter' / 'logs'
    if logs.is_dir():
        found.append(str(logs))
    perf = pathlib.Path(appdata) / 'OpenWinter' / 'perf.log'
    if perf.is_file():
        found.append(str(perf))
    return found


def scan(name, text, index, slow_ms):
    """Problems in one log, in the order they happened, plus a summary of slow spots and the header."""
    problems, slow, header = [], collections.defaultdict(list), []
    rows = text.splitlines()
    i = 0
    short = pathlib.Path(name).name
    while i < len(rows):
        row = rows[i]
        if i < 4 and row.startswith(('Godot Engine', 'Vulkan', 'OpenGL', 'D3D12')):
            header.append(row.strip())
        if m := PERF.match(row):
            ms = int(m.group('ms'))
            if ms >= slow_ms:
                slow[m.group('what')].append((ms, m.group('detail') or ''))
            i += 1
            continue
        start = i
        kind, title = None, None
        if CRASH.search(row):
            kind, title = 'crash', row.strip('= ').strip()
        elif m := SEVERITY.match(row):
            word, title = m.groups()
            kind = 'warning' if 'WARNING' in word else 'error'
            if re.match(r'[\w.]+Exception\b', title):
                kind = 'exception'
        elif m := SCRIPT.match(row):
            kind, title = 'script', m.group(1)
        elif MISSING.match(TIMESTAMP.sub('', row)):
            kind, title = 'missing', TIMESTAMP.sub('', row)
        elif re.match(r'^\s*(System\.|OpenWinter\.)[\w.]*Exception\b', row):
            kind, title = 'exception', row.strip()
        elif OWN_ERROR.match(TIMESTAMP.sub('', row)) and not row.startswith('[log '):
            kind, title = 'error', TIMESTAMP.sub('', row)
        if kind is None:
            i += 1
            continue
        p = Problem(kind, title, short, start + 1)
        p.detail.append(row.rstrip())
        i += 1
        # The block goes on while lines are indented, are stack frames, or (for a crash) until the closing rule.
        while i < len(rows):
            nxt = rows[i]
            if kind == 'crash':
                if i - start > 80:
                    break
            elif not (nxt.startswith((' ', '\t', '---')) or FRAME.match(nxt)):
                break
            if m := FRAME.match(nxt):
                f, n = index.file_of(m.group('where'), m.group('file'), m.group('line'))
                if is_ours(m.group('where')) or f:
                    p.frames.append((m.group('where'), f, n))
            elif GODOT_AT.match(nxt) or len(p.detail) < 12:
                p.detail.append(nxt.rstrip())
            i += 1
            if kind == 'crash' and nxt.startswith('=' * 20):
                break
        if p.frames and p.kind == 'error':
            p.kind = 'exception'
        problems.append(p)
    return problems, slow, header


def merge(all_problems):
    groups = {}
    for p in all_problems:
        k = p.key()
        if k in groups:
            g = groups[k]
            g.count += 1
            if len(g.where) < 5:
                g.where.extend(p.where)
        else:
            groups[k] = p
    return sorted(groups.values(), key=lambda g: (KINDS.index(g.kind), -g.count))


def report(problems, slow, headers, names, show_all):
    out = []
    counts = collections.Counter()
    for p in problems:
        counts[p.kind] += p.count
    out.append(f'讀了 {len(names)} 份記錄：' + '、'.join(pathlib.Path(n).name for n in names[:8]) + (' 等' if len(names) > 8 else ''))
    for h in dict.fromkeys(headers):
        out.append('  ' + h)
    summary = '，'.join(f'{LABEL[k]} {counts[k]}' for k in KINDS[:-1] if counts[k])
    out.append('結果：' + (summary or '沒有發現問題') + '（次數，重複的合併成一條）')
    for kind in KINDS[:-1]:
        group = [p for p in problems if p.kind == kind]
        if not group:
            continue
        out.append('')
        out.append(f'== {LABEL[kind]}（{len(group)} 種）')
        limit = None if show_all or kind in SERIOUS else 15
        for p in group[:limit]:
            out.append(f'- {p.title[:200]}' + (f'  ×{p.count}' if p.count > 1 else ''))
            out.append(f'  出現在：{", ".join(p.where)}' + (' …' if p.count > len(p.where) else ''))
            if h := hint(p.title):
                out.append(f'  可能原因：{h}')
            ours = [f for f in p.frames if f[1]]
            for at, f, n in ours[:4]:
                out.append(f'  看這裡：{f}{":" + str(n) if n else ""}  ({at})')
            if kind in SERIOUS and not ours:
                for d in p.detail[1:5]:
                    out.append('  | ' + d.strip()[:200])
        if limit and len(group) > limit:
            out.append(f'  …還有 {len(group) - limit} 種（加 --all 全列）')
    if slow:
        out.append('')
        out.append('== 卡頓（perf.log，只列最慢的）')
        for what, hits in sorted(slow.items(), key=lambda kv: -len(kv[1]))[:8]:
            worst = max(hits)
            detail = f'，最慢那次：{worst[1]}' if worst[1] else ''
            out.append(f'- [{what}] {len(hits)} 次超過門檻，最慢 {worst[0]} ms{detail}')
    return '\n'.join(out)


def markdown(problems, slow, names):
    md = ['# 玩家記錄檢查', '', '讀了：' + '、'.join(f'`{pathlib.Path(n).name}`' for n in names), '']
    for p in [p for p in problems if p.kind in SERIOUS]:
        md.append(f'## {LABEL[p.kind]}：{p.title[:160]}' + (f'（×{p.count}）' if p.count > 1 else ''))
        md.append('')
        md.append('出現在：' + '、'.join(f'`{w}`' for w in p.where))
        if h := hint(p.title):
            md.append('')
            md.append(f'可能原因：{h}')
            md.append('')
        for at, f, n in [f for f in p.frames if f[1]][:6]:
            md.append(f'- `{f}{":" + str(n) if n else ""}` — `{at}`')
        md.append('')
        md.append('```')
        md.extend(d[:300] for d in p.detail[:15])
        md.append('```')
        md.append('')
    rest = [p for p in problems if p.kind not in SERIOUS]
    if rest:
        md.append('## 其他')
        md.append('')
        md.extend(f'- {LABEL[p.kind]}：{p.title[:200]}' + (f'（×{p.count}）' if p.count > 1 else '') for p in rest)
    if slow:
        md.append('')
        md.append('## 卡頓')
        md.append('')
        md.extend(f'- `[{w}]` {len(h)} 次，最慢 {max(h)[0]} ms' for w, h in sorted(slow.items(), key=lambda kv: -len(kv[1])))
    return '\n'.join(md) + '\n'


def find_repo(start):
    for d in [start, *start.parents]:
        if (d / 'src').is_dir() and (d / 'client').is_dir():
            return d
    return None


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split('\n\n')[0])
    ap.add_argument('inputs', nargs='*', help='記錄檔、資料夾或回報 zip；不給就讀這台電腦的記錄')
    ap.add_argument('--repo', help='原始碼倉庫（預設：這支程式所在的倉庫）')
    ap.add_argument('--md', help='另存一份 Markdown 報告（交給修 bug 的線）')
    ap.add_argument('--json', help='另存一份 JSON')
    ap.add_argument('--all', action='store_true', help='缺資源、警告也全部列出')
    ap.add_argument('--slow-ms', type=int, default=200, help='perf.log 多少毫秒算卡頓（預設 200）')
    a = ap.parse_args(argv)
    if hasattr(sys.stdout, 'reconfigure'):
        sys.stdout.reconfigure(encoding='utf-8')

    inputs = a.inputs or default_inputs()
    if not inputs:
        print('找不到記錄：這台電腦沒有 OpenWinter 的 Godot 記錄資料夾，請直接給檔案。')
        return 2
    repo = pathlib.Path(a.repo) if a.repo else find_repo(pathlib.Path(__file__).resolve().parent)
    index = SourceIndex(repo)
    all_problems, slow, headers, names = [], collections.defaultdict(list), [], []
    try:
        for name, text in read_inputs(inputs):
            if name.endswith('/info.txt'):     # a problem report's facts: version, system, installed haks
                print(f'== {name}')
                print(text.strip())
                print()
                continue
            names.append(name)
            p, s, h = scan(name, text, index, a.slow_ms)
            all_problems.extend(p)
            headers.extend(h)
            for k, v in s.items():
                slow[k].extend(v)
    except (OSError, zipfile.BadZipFile) as e:
        print(f'讀不了：{e}')
        return 2
    if not names:
        print('給的地方沒有任何 .log。')
        return 2
    problems = merge(all_problems)
    print(report(problems, slow, headers, names, a.all))
    if a.md:
        pathlib.Path(a.md).write_text(markdown(problems, slow, names), encoding='utf-8')
        print(f'\nMarkdown 報告：{a.md}')
    if a.json:
        pathlib.Path(a.json).write_text(json.dumps({'logs': names, 'problems': [p.to_json() for p in problems],
                                                    'slow': {k: len(v) for k, v in slow.items()}},
                                                   ensure_ascii=False, indent=1), encoding='utf-8')
    return 1 if any(p.kind in SERIOUS for p in problems) else 0


if __name__ == '__main__':
    sys.exit(main())
