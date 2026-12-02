#!/usr/bin/env python3
"""Compare the failing tests of a run with a baseline, by name (the count alone hides a swap).

Usage:  python tools/testdiff/compare_failures.py BASELINE RUN [--allow-fewer]
        python tools/testdiff/compare_failures.py RUN --save NAMES
BASELINE and RUN are .trx files (dotnet test --logger "trx;LogFileName=run.trx") or name lists, one test per line.
Theory arguments are dropped, so a theory counts once. Read the new failures before calling them flaky.

Exit codes: 0 no new failure; 1 new failures; 2 the run cannot be judged (unreadable, crashed, empty, or with fewer
tests than a .trx baseline; --allow-fewer accepts the last).
"""
import argparse, collections, pathlib, re, sys
import xml.etree.ElementTree as ET

NS = {'t': 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'}
BROKEN = re.compile(r'crash|abort|崩潰|崩溃|損毀|中止', re.I)
Run = collections.namedtuple('Run', 'failed outcomes total problem')


class Unusable(Exception):
    pass


def bare(name):
    return re.sub(r'\(.*', '', name, flags=re.S).strip()


def read(path):
    path = pathlib.Path(path)
    if path.suffix.lower() == '.trx':
        return read_trx(path)
    names = {bare(line) for line in path.read_text(encoding='utf-8-sig').splitlines() if line.strip()}
    odd = sorted(n for n in names if not re.fullmatch(r'[\w.+`<>,]+', n))
    if odd:
        raise Unusable(f'{path} is not a list of test names, e.g. {odd[0]!r}')
    return Run(names, None, None, None)


def read_trx(path):
    try:
        root = ET.parse(path).getroot()
    except ET.ParseError as e:
        raise Unusable(f'{path}: {e} (was the run cut short?)')
    results = root.findall('.//t:UnitTestResult', NS)
    if not results:
        raise Unusable(f'{path} has no test results')
    outcomes = collections.Counter(r.get('outcome') for r in results)
    failed = {bare(r.get('testName')) for r in results if r.get('outcome') not in ('Passed', 'NotExecuted')}
    infos = [' '.join(i.findtext('t:Text', '', NS).split()) for i in root.findall('.//t:RunInfo', NS) if i.get('outcome') == 'Error']
    broken = [i for i in infos if BROKEN.search(i)]
    return Run(failed, outcomes, len(results), broken[0] if broken else None)


def show(label, run):
    counts = '' if run.outcomes is None else f', {run.total} results: ' + ', '.join(f'{k} {v}' for k, v in run.outcomes.most_common())
    print(f'{label}: {len(run.failed)} failing names{counts}')


def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('files', nargs='+')
    p.add_argument('--save', metavar='NAMES', help="write the run's failing names to a new file")
    p.add_argument('--allow-fewer', action='store_true')
    a = p.parse_args(argv)
    if len(a.files) > 2 or (len(a.files) == 1 and not a.save):
        p.error('give BASELINE and RUN, or RUN with --save')
    try:
        run = read(a.files[-1])
        base = read(a.files[0]) if len(a.files) == 2 else None
    except (Unusable, OSError, UnicodeDecodeError) as e:
        print(f'cannot judge: {e}')
        return 2
    if base:
        show('baseline', base)
    show('run', run)
    if run.problem or (base and base.problem):
        print(f'cannot judge: {run.problem or "baseline: " + base.problem}')
        return 2
    if base and base.total and run.total and run.total < base.total and not a.allow_fewer:
        print(f'cannot judge: {base.total - run.total} fewer results than the baseline (--allow-fewer if that is intended)')
        return 2
    if a.save:
        try:
            with open(a.save, 'x', encoding='utf-8', newline='\n') as f:
                f.writelines(n + '\n' for n in sorted(run.failed))
        except FileExistsError:
            print(f'{a.save} exists already; not overwritten')
            return 2
        print(f'saved {a.save}')
    if not base:
        return 0
    new, gone = sorted(run.failed - base.failed), sorted(base.failed - run.failed)
    for title, names in (('new failures', new), ('no longer failing', gone)):
        print(f'{title}: {len(names)}', *names, sep='\n  ')
    return 1 if new else 0


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    sys.exit(main())
