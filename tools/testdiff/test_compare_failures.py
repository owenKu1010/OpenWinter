"""Run with: python -m unittest discover -s tools/testdiff"""
import contextlib, io, pathlib, tempfile, unittest

import compare_failures as cf

XML = ('<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results>{}</Results>'
       '<ResultSummary><RunInfos>{}</RunInfos></ResultSummary></TestRun>')


class CompareTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.dir = pathlib.Path(tmp.name)

    def file(self, name, text):
        (self.dir / name).write_text(text, encoding='utf-8')
        return str(self.dir / name)

    def trx(self, name, info='', **outcomes):
        rows = ''.join(f'<UnitTestResult testName="{n.replace("__", ".")}" outcome="{o}"/>' for n, o in outcomes.items())
        return self.file(name, XML.format(rows, info))

    def run_main(self, *args):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = cf.main(list(args))
        return code, out.getvalue()

    def test_same_count_but_a_different_test_is_a_new_failure(self):
        code, out = self.run_main(self.trx('a.trx', A__x='Failed', A__y='Passed'), self.trx('b.trx', A__x='Passed', A__y='Failed'))
        self.assertEqual(code, 1)
        self.assertIn('new failures: 1\n  A.y', out)
        self.assertIn('no longer failing: 1\n  A.x', out)

    def test_theory_arguments_are_dropped(self):
        rows = ('<UnitTestResult testName="A.t(n: 1, s: &quot;(x&quot;)" outcome="Failed"/>'
                '<UnitTestResult testName="A.t(n: 2)" outcome="Failed"/>')
        self.assertEqual(cf.read(self.file('a.trx', XML.format(rows, ''))).failed, {'A.t'})

    def test_name_list_baseline_with_bom_and_crlf(self):
        base = self.dir / 'b.names'
        base.write_bytes(b'\xef\xbb\xbfA.x\r\nA.z\r\n')
        self.assertEqual(self.run_main(str(base), self.trx('a.trx', A__x='Failed', A__y='Passed'))[0], 0)

    def test_crash_empty_truncated_and_shorter_runs_are_not_judged(self):
        base = self.trx('base.trx', A__x='Failed', A__y='Passed')
        crash = '<RunInfo outcome="Error"><Text>Test host process crashed</Text></RunInfo>'
        for run in (self.trx('1.trx', crash, A__x='Failed', A__y='Passed'), self.trx('2.trx'), self.file('3.trx', '<TestRun'),
                    self.trx('4.trx', A__x='Failed'), str(self.dir / 'missing.trx'), self.file('5.names', 'Failed! - 3 of 4')):
            self.assertEqual(self.run_main(base, run)[0], 2, run)
        self.assertEqual(self.run_main(base, str(self.dir / '4.trx'), '--allow-fewer')[0], 0)

    def test_timeouts_count_and_skips_do_not(self):
        self.assertEqual(cf.read(self.trx('a.trx', A__x='Timeout', A__y='NotExecuted')).failed, {'A.x'})

    def test_save_does_not_overwrite(self):
        run, out = self.trx('a.trx', B__b='Failed', A__a='Failed'), str(self.dir / 'n.names')
        self.assertEqual(self.run_main(run, '--save', out)[0], 0)
        self.assertEqual(pathlib.Path(out).read_text(encoding='utf-8'), 'A.a\nB.b\n')
        self.assertEqual(self.run_main(run, '--save', out)[0], 2)


if __name__ == '__main__':
    unittest.main()
