// Tests of the sums. "live 5" instead reads the real stick for 5 seconds, sends it on, and prints what goes out.
using System;
using System.Collections.Generic;
using System.Threading;

namespace StickBridge
{
    static class Test
    {
        static int failed, passed;
        static void Equal(object got, object wanted, string what)
        {
            if (Equals(got, wanted)) { passed++; return; }
            failed++;
            Console.WriteLine("FAIL " + what + ": " + got + " is not " + wanted);
        }
        static Axis Of(int page, int usage, long min = 0, long max = 65535, int bits = 16)
        {
            return new Axis { Page = (ushort)page, Usage = (ushort)usage, Min = min, Max = max, Bits = bits };
        }
        static string Plan(params Axis[] axes)
        {
            var b = new Binding(axes);
            return b.Roll + " " + b.Pitch + " " + b.Twist + " " + b.Thrust;
        }

        static string Source([System.Runtime.CompilerServices.CallerFilePath] string path = "") { return path; }

        static int Main(string[] args)
        {
            string source = Source();
            if (args.Length == 2 && args[0] == "live") return Live(double.Parse(args[1]));
            Axis x = Of(1, 0x30), y = Of(1, 0x31), z = Of(1, 0x32), rz = Of(1, 0x35), slider = Of(1, 0x36);
            Equal(Plan(x, y, rz, slider), "0 1 2 3", "twist and slider");
            Equal(Plan(slider, rz, y, x), "3 2 1 0", "in any order");
            Equal(Plan(x, y, z, rz), "0 1 3 2", "a lever called Z");
            Equal(Plan(x, y, z, slider), "0 1 2 3", "a twist called Z");
            Equal(Plan(x, y, Of(2, 0xBA), Of(2, 0xBB)), "0 1 2 3", "a rudder and a throttle");
            Equal(Plan(x, y), "0 1 -1 -1", "only a stick");
            Equal(new Binding(new[] { z, rz }).IsStick, false, "a thing without a stick");

            Equal(x.Share(0) + " " + x.Share(65535), "-1 1", "the ends");
            Equal(Of(1, 0x30, 0, -1).Share(65535), 1.0, "65535 written as -1");
            Equal(Of(1, 0x30, -512, 511, 10).Share(0x200) + " " + Of(1, 0x30, -512, 511, 10).Share(511), "-1 1", "numbers below 0");

            var stick = new Device { Key = "S", Name = "T.A320 Pilot", Buttons = 17, Hat = true };
            stick.Axes.AddRange(new[] { x, y, rz, slider });
            var levers = new Device { Key = "Q", Name = "TCA Q-Eng 1&2", Buttons = 31 };
            levers.Axes.AddRange(new[] { x, y, z, rz });
            var pedals = new Device { Key = "P", Name = "Rudder pedals" };
            pedals.Axes.AddRange(new[] { x, y, rz });
            var all = new[] { "S", "Q", "P" };

            var layout = new Layout();
            var entry = layout.Give(stick, all);
            Equal(entry.IsStick, true, "the stick");
            var pads = new Pad[4];
            Layout.Apply(entry, new State { Axes = new double[] { 1, 1, -1, 1 }, Buttons = new bool[17] }, pads);
            Equal(pads[0].LX + " " + pads[0].LY + " " + pads[0].RX + " " + pads[0].RY, "32767 -32767 -32767 -32767", "right, pulled, twisted left, lever back");
            int[] hats = { 1, 9, 8, 10, 2, 6, 4, 5 };
            for (int i = 0; i < 8; i++)
            {
                pads = new Pad[4];
                Layout.Apply(entry, new State { Axes = new double[4], Buttons = new bool[17], Hat = i }, pads);
                Equal((int)pads[0].Buttons, hats[i], "hat " + i);
            }
            Equal(layout.Pads(new[] { "S" }), 2, "two controllers for a stick alone");

            // The whole family, and nothing of it in the same place as anything else.
            layout.Give(levers, all);
            layout.Give(pedals, all);
            Equal(layout.Of("Q").IsStick || layout.Of("P").IsStick, false, "only one stick");
            Equal(layout.Pads(all), 4, "four controllers for all of it");
            var seen = new HashSet<string>();
            foreach (var device in new[] { stick, levers, pedals })
            {
                var own = layout.Of(device.Key);
                for (int i = 0; i < device.Axes.Count + device.Buttons; i++)
                {
                    pads = new Pad[4];
                    var state = new State { Axes = new double[device.Axes.Count], Buttons = new bool[device.Buttons] };
                    for (int k = 0; k < device.Axes.Count; k++) state.Axes[k] = own.Axes[k].What >= 4 ? -1 : 0;
                    if (i < device.Axes.Count) state.Axes[i] = 1; else state.Buttons[i - device.Axes.Count] = true;
                    Layout.Apply(own, state, pads);
                    string what = "";
                    foreach (var p in pads)
                    {
                        what += p.Buttons + " " + p.LT + " " + p.RT + " " + p.LX + " " + p.LY + " " + p.RX + " " + p.RY + ",";
                        Equal(p.Buttons & 0x430, 0, "not one that Roblox keeps");
                    }
                    Equal(what.Trim('0', ' ', ',') != "" && seen.Add(what), true, device.Name + " " + i + " has a place of its own");
                }
            }
            string before = layout.Write();
            Equal(Layout.Read(before).Write(), before, "kept and read again");
            var again = Layout.Read(before);
            again.Give(pedals, new[] { "P" });
            again.Give(stick, new[] { "P", "S" });
            Equal(again.Write(), before, "in any order, and with some missing, all have the same places");
            Equal(Layout.Read("x|y\nS|a|stick|9.9|1\nS|a||zz|\n").Entries.Count, 0, "nonsense is left out");
            string expected = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(source), "code.txt");
            var text = new System.Text.StringBuilder();
            foreach (var step in Code.Steps(Code.Bytes(layout.Entries), 4))
            {
                foreach (var p in step) text.Append(p.Buttons.ToString("X4") + (p.LT > 0 ? "+" : "-"));
                text.Append("\n");
            }
            if (args.Length == 1 && args[0] == "write") System.IO.File.WriteAllText(expected, text.ToString());
            Equal(System.IO.File.Exists(expected) ? System.IO.File.ReadAllText(expected).Replace("\r", "") : "", text.ToString(), "the code in code.txt, which games test with");
            var off = Layout.Read(before);
            off.Of("P").On = false;
            Equal(Layout.Read(off.Write()).Of("P").On + " " + Layout.Read(off.Write()).Of("Q").On, "False True", "ticks are kept");
            layout.Choose("Q", new[] { stick, levers, pedals });
            Equal(layout.Of("Q").IsStick + " " + layout.Of("S").IsStick + " " + layout.Of("Q").Axes[0], "True False 0.0", "the player knows better");
            var other = new Device { Key = "S2", Name = "Another", Buttons = 4, Hat = true };
            other.Axes.AddRange(new[] { x, y, rz });
            var next = Layout.Read(before);
            Equal(next.Give(other, new[] { "S2" }).IsStick, true, "another stick, with the first one gone");
            Console.WriteLine(passed + " passed, " + failed + " failed");
            return failed == 0 ? 0 : 1;
        }

        static int Live(double seconds)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            string last = "";
            using (var bridge = new Bridge(null))
                while (clock.Elapsed.TotalSeconds < seconds)
                {
                    bridge.Step();
                    string line = (bridge.Working ? "working" : bridge.HasDriver ? "waiting" : "no driver") ;
                    foreach (var r in bridge.Readers) line += "  [" + r.Device.Key + " " + r.Device.Name + ", " + r.Device.Axes.Count + " axes, " + r.Device.Buttons + " buttons, likeness " + r.Device.Likeness + "]";
                    var p = bridge.Pads;
                    line += string.Format("  LX {0} LY {1} RX {2} RY {3} b {4} | b {5}", p[0].LX, p[0].LY, p[0].RX, p[0].RY, p[0].Buttons, p[1].Buttons);
                    if (line != last) Console.WriteLine(clock.Elapsed.TotalSeconds.ToString("0.0") + " s  " + line);
                    last = line;
                    Thread.Sleep(10);
                }
            return 0;
        }
    }
}
