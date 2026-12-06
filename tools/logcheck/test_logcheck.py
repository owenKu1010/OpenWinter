"""Run with: python -m unittest discover -s tools/logcheck"""
import contextlib, io, json, pathlib, tempfile, unittest, zipfile

import logcheck as lc

EXCEPTION = """Godot Engine v4.7.2.stable.mono.official - https://godotengine.org
[log 09:33:38] prc_onaquire fired for: NW_IT_CREWPSP015
ERROR: System.NullReferenceException: Object reference not set to an instance of an object.
   at OpenWinter.Game.Combat.AttackRoll.Resolve(Creature attacker) in D:\\build\\src\\OpenWinter.Game\\Combat\\AttackRoll.cs:line 42
   at OpenWinter.Game.World.Tick(Double dt)
   at Godot.Node.InvokeGodotClassMethod(godot_string_name& method)
   at: void Godot.NativeInterop.ExceptionUtils.LogException(System.Exception) (:0)
[client] area loaded at 7860 ms
"""

CRASH = """[server] module loaded
================================================================
CrashHandlerException: Program crashed with signal 11
Engine version: Godot Engine v4.7.2
[1] error(-1): no debug info in PE/COFF executable
[2] error(-1): no debug info in PE/COFF executable
-- END OF BACKTRACE --
================================================================
"""


class LogcheckTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.dir = pathlib.Path(tmp.name)
        # A tiny repo, so frames without line info can be pointed at a file.
        (self.dir / 'repo' / 'src' / 'OpenWinter.Game').mkdir(parents=True)
        (self.dir / 'repo' / 'client').mkdir()
        (self.dir / 'repo' / 'src' / 'OpenWinter.Game' / 'World.cs').write_text('public sealed partial class World\n{\n}\n')

    def file(self, name, text):
        (self.dir / name).write_text(text, encoding='utf-8')
        return str(self.dir / name)

    def run_main(self, *args):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = lc.main([*args, '--repo', str(self.dir / 'repo')])
        return code, out.getvalue()

    def test_exception_points_at_our_files_with_and_without_line_info(self):
        code, out = self.run_main(self.file('a.log', EXCEPTION))
        self.assertEqual(code, 1)
        self.assertIn('== 例外（1 種）', out)
        self.assertIn('看這裡：src/OpenWinter.Game/Combat/AttackRoll.cs:42', out)
        self.assertIn('看這裡：src/OpenWinter.Game/World.cs  (OpenWinter.Game.World.Tick)', out)
        self.assertNotIn('Godot.Node', out)
        self.assertIn('可能原因：有東西是空的', out)
        self.assertIn('Godot Engine v4.7.2', out)

    def test_repeats_differing_only_in_numbers_are_one_problem(self):
        text = ('[script error] Script error: prc_onhit OID: 8000001a, Tag: GOBLIN, ERROR: TOO MANY INSTRUCTIONS\n'
                '[script error] Script error: prc_onhit OID: 8000002b, Tag: GOBLIN, ERROR: TOO MANY INSTRUCTIONS\n'
                '[script error] Script error: x2_def_ondeath OID: 80000003, Tag: ORC, ERROR: divide by zero\n')
        code, out = self.run_main(self.file('b.log', text))
        self.assertEqual(code, 1)
        self.assertIn('== 腳本錯誤（2 種）', out)
        self.assertIn('×2', out)
        self.assertIn('b.log:1, b.log:2', out)

    def test_crash_block_is_one_problem_and_worst_first(self):
        code, out = self.run_main(self.file('c.log', '[ui] icon playerbg not found\n' + CRASH))
        self.assertEqual(code, 1)
        self.assertLess(out.index('== 崩潰'), out.index('== 缺資源'))
        self.assertIn('== 崩潰（1 種）', out)

    def test_only_missing_resources_is_not_serious(self):
        code, out = self.run_main(self.file('d.log', '[ui] icon minimapring not found\nWARNING: ObjectDB leaked\n'))
        self.assertEqual(code, 0)
        self.assertIn('缺資源 1', out)
        self.assertIn('警告 1', out)

    def test_zip_report_and_perf_and_markdown(self):
        z = self.dir / 'report.zip'
        with zipfile.ZipFile(z, 'w') as f:
            f.writestr('logs/godot.log', EXCEPTION)
            f.writestr('info.txt', '版本: v0.2.0-zh.7\n')
            f.writestr('说明.txt', 'ERROR: not a log\n')
            f.writestr('perf.log', '15:27:08.045 [tick] 203 ms\n15:27:08.136 [tick] 50 ms\n15:27:08.198 [inventory] 470 ms / LocString\n')
        md, js = self.dir / 'r.md', self.dir / 'r.json'
        code, out = self.run_main(str(z), '--md', str(md), '--json', str(js))
        self.assertEqual(code, 1)
        self.assertIn('[tick] 1 次超過門檻，最慢 203 ms', out)
        self.assertIn('[inventory] 1 次', out)
        self.assertIn('版本: v0.2.0-zh.7', out)
        self.assertNotIn('not a log', out)
        self.assertIn('讀了 2 份記錄', out)
        self.assertIn('`src/OpenWinter.Game/Combat/AttackRoll.cs:42`', md.read_text(encoding='utf-8'))
        data = json.loads(js.read_text(encoding='utf-8'))
        self.assertEqual(data['problems'][0]['kind'], 'exception')

    def test_nothing_readable(self):
        code, out = self.run_main(str(self.dir / 'repo' / 'client'))
        self.assertEqual(code, 2)


if __name__ == '__main__':
    unittest.main()
