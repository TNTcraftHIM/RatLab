# Handoff tool: probe_scenes.py <repo root>. Copies the scenes into .artifacts/probe so they report every failure instead of stopping at the first.
import re, os, sys
root = sys.argv[1]
out = root + '/.artifacts/probe'; os.makedirs(out, exist_ok=True)
s = open(root + '/tests/RatLab.Smoke/Scenarios.cs', encoding='utf-8').read()
s = s.replace('''        if (!ok)
            throw new InvalidOperationException($"{name} at t={Time.time}");''', '''        if (!ok)
        {
            var frames = new System.Diagnostics.StackTrace(true).GetFrames().Where(f => f.GetFileLineNumber() > 0).Skip(1).Take(3)
                .Select(f => System.IO.Path.GetFileName(f.GetFileName()) + ":" + f.GetFileLineNumber());
            Console.WriteLine($"FAIL {string.Join(" < ", frames)} | {name} | t={Time.time}");
            return;
        }''')
a, b = s.index('public static int Main'), s.index('private static void Require(')
main = re.sub(r'^(\s+)(Check\w+)\(\);', r'\1Guard(\2);', s[a:b], flags=re.M)
main += '''private static void Guard(Action check)
    {
        try { check(); }
        catch (Exception error)
        {
            Console.WriteLine($"THROW {check.Method.Name} | {error.GetType().Name} {error.Message} | " + string.Join(" < ",
                error.StackTrace.Split('\\n').Select(l => l.Trim()).Where(l => l.Contains(".cs")).Take(3).Select(l => l.Substring(Math.Max(0, l.LastIndexOf('\\\\'))))));
        }
    }

    '''
s = '#line 1 "Scenarios.cs"\n' + s[:a] + main + s[b:]
open(out + '/Scenarios.cs', 'w', encoding='utf-8').write(s)
p = open(root + '/eng/smoke.ps1', encoding='utf-8').read()
p = p.replace("$root = Split-Path $PSScriptRoot", f"$root = '{root}'").replace("'.artifacts/smoke'", "'.artifacts/probe/out'")
p = p.replace('"$fixture/Scenarios.cs"', f'"{out}/Scenarios.cs"').replace("Compile-Fixture /out:RatLab.Smoke.exe /target:exe", "Compile-Fixture /out:RatLab.Smoke.exe /target:exe /debug:full")
i = p.index('    foreach ($mask in 0..7) {'); j = p.index('} finally {', i)
p = p[:i] + p[j:]
open(out + '/smoke.ps1', 'w', encoding='utf-8').write(p)
