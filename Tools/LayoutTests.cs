// Standalone tests, run from the project root in PowerShell. No Unity import required.
// $mono = 'C:\Program Files\Unity\Hub\Editor\6000.6.9f1\Editor\Data\MonoBleedingEdge'
// $out = Join-Path $env:TEMP 'DeskPlannerLayoutTests.exe'
// & "$mono\bin\mono.exe" "$mono\lib\mono\4.5\mcs.exe" -codepage:utf8 "-out:$out" Assets/DeskPlanner/Runtime/Layout.cs Tools/LayoutTests.cs
// if ($LASTEXITCODE -eq 0) { & "$mono\bin\mono.exe" $out }

using System;
using DeskPlanner;

static class LayoutTests
{
    static int passed, failed;

    static void Test(string name, Action<Layout> check)
    {
        try
        {
            check(new Layout());
            passed++;
            Console.WriteLine("PASS  " + name);
        }
        catch (Exception ex)
        {
            failed++;
            Console.Error.WriteLine("FAIL  " + name + " - " + ex.Message);
        }
    }

    static void Expect(bool condition, string reason)
    {
        if (!condition) throw new Exception(reason);
    }

    static void Verify(Layout l, int mask, bool outside, string text = null)
    {
        Result r = l.Check();
        Expect(r.mask == mask, "mask was " + r.mask + ", expected " + mask);
        Expect(r.outside == outside, "outside was " + r.outside);
        Expect(r.ok == (mask == 0) && r.ok == l.IsValid(), "wrong validity");
        Expect(!String.IsNullOrEmpty(r.message), "missing message");
        if (text != null) Expect(r.message.Contains(text), r.message);
    }

    static void Gap(Layout l, float expected)
    {
        float actual = l.Check().gap;
        Expect(Math.Abs(actual - expected) < .0001f, "gap was " + actual + ", expected " + expected);
    }

    static int Main()
    {
        Test("initial layout, local axes and decimal comma", l => {
            Expect(l.items[0].z > 0 && l.items[2].z < 0 && l.items[3].z < 0, "wrong Z axis");
            Verify(l, 0, false, "До корпуса ПК 7,5 см");
            Gap(l, 7.5f);
        });
        Test("27 and 32 inch screens, then 4 cm to the left", l => {
            l.size = 27;
            Verify(l, 0, false, "До корпуса ПК 4 см");
            Gap(l, 4f);
            l.size = 32;
            Verify(l, 3, false, "1,5 см");
            Gap(l, -1.5f);
            l.items[0].x -= .04f;
            Verify(l, 0, false, "2,5 см");
            Gap(l, 2.5f);
        });
        Test("touching is legal, 0.1 mm of overlap is detected", l => {
            l.size = 32;
            l.items[0].x = -.015f;
            Verify(l, 0, false);
            Gap(l, 0);
            l.items[0].x += .0001f;
            Verify(l, 3, false);
            Gap(l, -.01f);
        });
        Test("copy is deep and independent", l => {
            l.finish = 2;
            l.yaw = -75f;
            l.size = 27;
            l.items[0].angle = 5f;
            Layout c = l.Copy();
            Expect(c.finish == 2 && c.yaw == -75f && c.size == 27 && c.items[0].angle == 5f,
                   "lost properties");
            c.items[0].angle = 90f;
            c.items[3] = null;
            Expect(l.items[0].angle == 5f && l.items[3] != null && l.IsValid(), "shared poses");
        });
        Test("desk rotation and finish preserve clearance", l => {
            l.finish = 1;
            l.yaw = 83f;
            Verify(l, 0, false);
            Gap(l, 7.5f);
        });
        Test("display overhang vs support overhang", l => {
            l.items[0].x = -.48f;
            Verify(l, 0, false);
            l.items[0].x -= .01f;
            Verify(l, 1, true, "1 см");
        });
        Test("support depth depends on screen size", l => {
            l.items[0].z = .21f;
            Verify(l, 0, false);
            l.size = 27;
            Verify(l, 1, true, "2 см");
            l.size = 32;
            l.items[0].x = -.04f;
            Verify(l, 1, true, "3 см");
        });
        Test("rotated keyboard overhang and base collision", l => {
            l.items[2].angle = 90f;
            Verify(l, 5, true, "8 см");
        });
        Test("keyboard may fit underneath a rotated screen", l => {
            l.items[0].angle = 90f;
            Verify(l, 0, false);
            l.items[1] = new ItemPose(0f, -.25f, 90f);
            Gap(l, -1.5f);
            Expect((l.Check().mask & 3) == 3, "missing screen collision");
        });
        Test("diagonal SAT, positive Y rotation sends local Z toward X", l => {
            l.items[0] = new ItemPose(-.18f, .09f, -45f);
            Action<float> place = d => {
                float t = d / (float)Math.Sqrt(2);
                l.items[2] = new ItemPose(-.18f + t, .09f - t, -45f);
            };
            place(.175f);
            Verify(l, 0, false);
            place(.155f);
            Verify(l, 5, false, "1 см");
        });
        Test("mouse travel zone crosses edge but body fits", l => {
            l.items[3].z = -.21f;
            Verify(l, 8, true, "Зона мыши");
            Verify(l, 8, true, "1 см");
        });
        Test("mouse travel zone blocked by either neighbour", l => {
            l.items[3].x = .26f;
            Verify(l, 10, false, "1 см");
            l.items[3].x = .23f;
            Verify(l, 12, false, "1 см");
            l.items[3].x = .24f;
            l.items[3].angle = 45f;
            Verify(l, 0, false);
        });
        Test("all conflicts contribute to the bit mask", l => {
            l.size = 32;
            l.items[2].x = -.06f;
            l.items[3].z = -.21f;
            Verify(l, 15, true);
            Gap(l, -1.5f);
        });
        Test("invalid saved data cannot be restored", l => {
            Action<Layout>[] edits = {
                x => x.size = 0, x => x.size = 29, x => x.finish = -1, x => x.finish = 3,
                x => x.yaw = float.PositiveInfinity, x => x.items = null,
                x => x.items = new ItemPose[3], x => x.items = new ItemPose[5],
                x => x.items[1] = null, x => x.items[2].x = float.NaN,
                x => x.items[0].z = float.NegativeInfinity, x => x.items[3].angle = float.NaN
            };
            foreach (Action<Layout> edit in edits)
            {
                Layout bad = l.Copy();
                edit(bad);
                Expect(!bad.IsValid() && !bad.Copy().Check().ok, "accepted damaged layout");
            }
        });
        Console.WriteLine("{0} passed, {1} failed", passed, failed);
        return failed == 0 ? 0 : 1;
    }
}
