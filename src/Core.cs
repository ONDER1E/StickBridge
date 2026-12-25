// What a flight stick becomes for Roblox, and the virtual Xbox controllers that carry it there. No window and no Windows devices
// except the driver. Written for the C# compiler that is a part of every Windows, so no newer language than C# 5.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace StickBridge
{
    // One axis as the stick describes it to Windows. Page and Usage say what it is for: the HID usage tables.
    public class Axis
    {
        public ushort Page, Usage;
        public int Bits;
        public long Min, Max;

        // -1 to 1, from the number that came in.
        public double Share(uint raw)
        {
            long value = raw, max = Max;
            if (Min < 0 && Bits < 32 && (raw >> (Bits - 1)) != 0) value = raw - (1L << Bits);
            if (max <= Min) max = (1L << Bits) - 1; // some sticks write 65535 as -1
            return Math.Max(-1, Math.Min(1, 2.0 * (value - Min) / (max - Min) - 1));
        }
    }

    // What is held on a stick at one moment. Hat: 0 is forward, then clockwise in eighths of a turn, -1 is let go.
    public class State
    {
        public double[] Axes;
        public bool[] Buttons;
        public int Hat = -1;
    }

    // What an Xbox controller reports.
    public struct Pad
    {
        public ushort Buttons;
        public byte LT, RT;
        public short LX, LY, RX, RY;
    }

    // One place on the four virtual controllers: which of them, and what on it. Axes are 0 to 5: left stick across and up, right stick
    // across and up, left and right trigger. Buttons are the bits of an Xbox controller, and LT and RT for the triggers.
    public struct Place
    {
        public const int LT = -1, RT = -2;
        public int Pad, What;
        public Place(int pad, int what) { Pad = pad; What = what; }
        public override string ToString() { return Pad + "." + What; }
        public static Place Read(string text) { var p = text.Split('.'); return new Place(int.Parse(p[0]), int.Parse(p[1])); }
    }

    // What a device can do, which is all that its place on the controllers depends on.
    public class Device
    {
        public string Key = "", Name = "";
        public List<Axis> Axes = new List<Axis>();
        public int Buttons; // its hat counts as four more, after its own
        public bool Hat;
        public int AllButtons { get { return Buttons + (Hat ? 4 : 0); } }

        static readonly string[] NoStick = { "throttle", "quadrant", "q-eng", "pedal", "rudder", "lever", "panel" };
        // How much it looks like the stick itself. 0 is not at all.
        public int Likeness
        {
            get
            {
                if (!new Binding(Axes).IsStick) return 0;
                foreach (var word in NoStick) if (Name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return 1;
                return 2 + (Hat ? 4 : 0) + (new Binding(Axes).Twist >= 0 ? 2 : 0) + (Buttons > 0 ? 1 : 0);
            }
        }
    }

    // Finds out by itself which axis of a stick is which, so that nobody has to bind anything.
    public class Binding
    {
        const ushort Desktop = 1, Simulation = 2;
        public readonly int Roll, Pitch, Twist, Thrust; // places in the list of axes, or -1

        public Binding(IList<Axis> axes)
        {
            Roll = Find(axes, Desktop, 0x30);
            Pitch = Find(axes, Desktop, 0x31);
            Twist = First(Find(axes, Desktop, 0x35), Find(axes, Simulation, 0xBA)); // Rz, or a rudder
            Thrust = First(Find(axes, Simulation, 0xBB), Find(axes, Desktop, 0x36)); // a throttle, or a slider
            // Older sticks call their lever Z. Those without Rz may mean the twist by it, but then they have a slider for the lever.
            int z = Find(axes, Desktop, 0x32);
            if (Thrust < 0) Thrust = z;
            else if (Twist < 0) Twist = z;
        }

        public bool IsStick { get { return Roll >= 0 && Pitch >= 0; } }

        static int Find(IList<Axis> axes, ushort page, ushort usage)
        {
            for (int i = 0; i < axes.Count; i++) if (axes[i].Page == page && axes[i].Usage == usage) return i;
            return -1;
        }

        static int First(int one, int other) { return one >= 0 ? one : other; }
    }

    // Where every axis and button of every device goes. It is kept, so that a device always comes back in the same places, whatever else
    // is plugged in. The binds that the player has made in the game hang on that.
    public class Layout
    {
        const int Up = 0x1, Down = 0x2, Left = 0x4, Right = 0x8, L3 = 0x40, R3 = 0x80, LB = 0x100, RB = 0x200;
        const int A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000, LT = Place.LT, RT = Place.RT;
        // The main stick has the first two controllers. Their Back, Start and Guide stay empty, because Roblox keeps those for itself.
        // docs/for-game-makers.md has the same list, so that a game can say which button of the stick it was.
        static readonly Place[] Stick = {
            P(0, X), P(0, A), P(0, B), P(0, Y), P(0, LB), P(0, RB), P(0, LT), P(0, RT), P(1, A), P(1, B), P(0, L3), P(0, R3),
            P(1, X), P(1, Y), P(1, LB), P(1, RB), P(1, R3), P(1, L3), P(1, LT), P(1, RT), P(1, Up), P(1, Right),
        };
        static readonly Place[] Hat = { P(0, Up), P(0, Right), P(0, Down), P(0, Left) };
        public static readonly Place Back = P(1, Down), Forward = P(1, Left); // the mouse's side buttons
        static readonly Place[] MoreAxes = {
            P(1, 0), P(1, 1), P(1, 2), P(1, 3), P(2, 0), P(2, 1), P(2, 2), P(2, 3), P(3, 0), P(3, 1), P(3, 2), P(3, 3), P(3, 4), P(3, 5), P(2, 4), P(2, 5),
        };
        static readonly int[] MoreButtons = { X, A, B, Y, LB, RB, L3, R3, Up, Right, Down, Left };

        public class Entry
        {
            public string Key, Name;
            public bool IsStick, On, Hat; // On: the player has ticked it. Hat: its last four buttons are one
            public List<ushort> Uses = new List<ushort>(); // what the device calls each axis: its page times 256, and its usage
            public List<Place> Axes = new List<Place>(), Buttons = new List<Place>(); // Pad is -1 for one without a place
        }
        public readonly List<Entry> Entries = new List<Entry>();

        static Place P(int pad, int what) { return new Place(pad, what); }
        static readonly Place Nowhere = P(-1, 0);

        public Entry Of(string key) { return Entries.Find(e => e.Key == key); }

        // The places that a device has, or new ones. present: the keys of all that are plugged in now.
        public Entry Give(Device device, ICollection<string> present)
        {
            var entry = Of(device.Key);
            if (entry != null && entry.Axes.Count == device.Axes.Count && entry.Buttons.Count == device.AllButtons)
            {
                Describe(entry, device);
                return entry;
            }
            if (entry != null) Entries.Remove(entry);
            var stick = Entries.Find(e => e.IsStick);
            bool take = entry != null && entry.IsStick;
            if (!take && device.Likeness > 0)
            {
                take = stick == null ? device.Likeness > 1 : device.Likeness > 1 && !present.Contains(stick.Key);
                if (take && stick != null) Entries.Remove(stick); // another stick than last time, and that one is not here
            }
            entry = Fill(device, take);
            if (entry.Axes.Contains(Nowhere) || entry.Buttons.Contains(Nowhere))
            {
                Entries.RemoveAll(e => !present.Contains(e.Key) || !e.On); // make room
                entry = Fill(device, take);
            }
            entry.On = true;
            Entries.Add(entry);
            return entry;
        }

        // The player says which one is the stick.
        public void Choose(string key, IList<Device> devices)
        {
            var on = Entries.FindAll(e => e.On).ConvertAll(e => e.Key);
            on.Add(key);
            Entries.Clear();
            foreach (bool stick in new[] { true, false })
                foreach (var device in devices)
                {
                    if ((device.Key == key) != stick || !on.Contains(device.Key)) continue;
                    var entry = Fill(device, stick);
                    entry.On = true;
                    Entries.Add(entry);
                }
        }

        static void Describe(Entry entry, Device device)
        {
            entry.Name = device.Name;
            entry.Hat = device.Hat;
            entry.Uses.Clear();
            foreach (var axis in device.Axes) entry.Uses.Add((ushort)(axis.Page * 256 + (axis.Usage & 255)));
        }

        Entry Fill(Device device, bool stick)
        {
            var entry = new Entry { Key = device.Key, IsStick = stick };
            Describe(entry, device);
            var used = new HashSet<string>();
            foreach (var other in Entries)
            {
                foreach (var place in other.Axes) used.Add(Mark(place, true));
                foreach (var place in other.Buttons) used.Add(Mark(place, false));
            }
            var binding = new Binding(device.Axes);
            for (int i = 0; i < device.Axes.Count; i++)
            {
                int own = !stick ? -1 : i == binding.Roll ? 0 : i == binding.Pitch ? 1 : i == binding.Twist ? 2 : i == binding.Thrust ? 3 : -1;
                entry.Axes.Add(own >= 0 ? P(0, own) : Take(MoreAxes, used, true));
            }
            var free = new List<Place>();
            if (!stick)
            {
                foreach (int pad in new[] { 2, 3 }) foreach (int what in MoreButtons) free.Add(P(pad, what));
                free.AddRange(new[] { P(2, LT), P(2, RT), P(3, LT), P(3, RT) });
                for (int i = Stick.Length - 1; i >= 17; i--) free.Add(Stick[i]); // what the stick itself seldom has
            }
            for (int i = 0; i < device.AllButtons; i++)
            {
                if (!stick) entry.Buttons.Add(Take(free, used, false));
                else if (i >= device.Buttons) entry.Buttons.Add(Hat[i - device.Buttons]);
                else entry.Buttons.Add(i < Stick.Length && !used.Contains(Mark(Stick[i], false)) ? Stick[i] : Nowhere);
            }
            return entry;
        }

        // A trigger is an axis or a button, never both.
        static string Mark(Place place, bool axis)
        {
            if (axis && place.What == 4 || !axis && place.What == LT) return place.Pad + " LT";
            if (axis && place.What == 5 || !axis && place.What == RT) return place.Pad + " RT";
            return place.Pad + (axis ? " axis " : " button ") + place.What;
        }

        static Place Take(IEnumerable<Place> places, HashSet<string> used, bool axis)
        {
            foreach (var place in places) if (used.Add(Mark(place, axis))) return place;
            return Nowhere;
        }

        // How many controllers these devices need. Always two, for the mouse's side buttons.
        public int Pads(IEnumerable<string> present)
        {
            int most = 2;
            foreach (var key in present)
            {
                var entry = Of(key);
                if (entry == null || !entry.On) continue;
                foreach (var place in entry.Axes) most = Math.Max(most, place.Pad + 1);
                foreach (var place in entry.Buttons) most = Math.Max(most, place.Pad + 1);
            }
            return most;
        }

        static short Whole(double share) { return (short)Math.Round(Math.Max(-1, Math.Min(1, share)) * 32767); }
        static byte Pull(double share) { return (byte)Math.Round((Math.Max(-1, Math.Min(1, share)) + 1) / 2 * 255); }

        // Puts what is held on one device on the controllers.
        public static void Apply(Entry entry, State now, Pad[] pads)
        {
            for (int i = 0; i < entry.Axes.Count && i < now.Axes.Length; i++)
            {
                var place = entry.Axes[i];
                if (place.Pad < 0) continue;
                double value = now.Axes[i];
                switch (place.What)
                {
                    // A stick gives less when it is pushed, and so does a lever. A gamepad gives more.
                    case 0: pads[place.Pad].LX = Whole(value); break;
                    case 1: pads[place.Pad].LY = Whole(-value); break;
                    case 2: pads[place.Pad].RX = Whole(value); break;
                    case 3: pads[place.Pad].RY = Whole(-value); break;
                    case 4: pads[place.Pad].LT = Pull(value); break;
                    case 5: pads[place.Pad].RT = Pull(value); break;
                }
            }
            for (int i = 0; i < entry.Buttons.Count && i < now.Buttons.Length; i++) if (now.Buttons[i]) Press(entry.Buttons[i], pads);
            if (now.Hat < 0 || now.Buttons.Length + 4 > entry.Buttons.Count) return;
            for (int i = 0; i < 4; i++)
            {
                int off = (now.Hat - 2 * i + 12) % 8; // eighths of a turn from this way, plus 4
                if (off >= 3 && off <= 5) Press(entry.Buttons[now.Buttons.Length + i], pads);
            }
        }

        public static void Press(Place place, Pad[] pads)
        {
            if (place.Pad < 0) return;
            if (place.What == LT) pads[place.Pad].LT = 255;
            else if (place.What == RT) pads[place.Pad].RT = 255;
            else pads[place.Pad].Buttons |= (ushort)place.What;
        }

        public string Write()
        {
            var lines = new List<string>();
            foreach (var e in Entries)
                lines.Add(string.Join("|", new[] { e.Key, e.Name.Replace("|", " ").Replace("\n", " "), (e.IsStick ? "stick" : "") + (e.On ? "" : " off"), string.Join(" ", e.Axes), string.Join(" ", e.Buttons) }));
            return string.Join("\n", lines);
        }

        // Anything that makes no sense in it is left out, and its device simply gets new places.
        public static Layout Read(string text)
        {
            var layout = new Layout();
            foreach (var line in text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Trim('\r').Split('|');
                if (parts.Length != 5) continue;
                try
                {
                    var entry = new Entry { Key = parts[0], Name = parts[1], IsStick = parts[2].StartsWith("stick"), On = !parts[2].EndsWith("off") };
                    foreach (var one in parts[3].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) entry.Axes.Add(Known(Place.Read(one), true));
                    foreach (var one in parts[4].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) entry.Buttons.Add(Known(Place.Read(one), false));
                    layout.Entries.Add(entry);
                }
                catch (Exception e)
                {
                    if (!(e is FormatException || e is IndexOutOfRangeException || e is OverflowException)) throw;
                }
            }
            return layout;
        }

        static Place Known(Place place, bool axis)
        {
            if (place.Pad < -1 || place.Pad > 3 || axis && (place.What < 0 || place.What > 5) || place.What < RT || place.What > 0xFFFF) throw new FormatException();
            return place;
        }
    }

    // Tells the game which device is which, because Roblox only says "gamepad 1". While all four directions of the hat are pressed, which no
    // hand can do, the other buttons of every controller are eight bits, and its left trigger goes up or down with each new step. A game
    // that knows the code holds everything still meanwhile. docs/for-game-makers.md says how to read it.
    public static class Code
    {
        public const int StepMs = 80; // several pictures of the game, also at 30 a second
        const ushort Hat = 0xF;
        static readonly ushort[] Bits = { 0x4000, 0x1000, 0x2000, 0x8000, 0x100, 0x200, 0x40, 0x80 }; // X A B Y LB RB L3 R3
        static readonly int[] Codes = { 0x4000, 0x1000, 0x2000, 0x8000, 0x100, 0x200, 0x40, 0x80, 0x1, 0x8, 0x2, 0x4, Place.LT, Place.RT };
        const int Longest = 240;

        static byte Of(Place place, bool axis)
        {
            if (place.Pad < 0) return 255;
            return (byte)(place.Pad * 16 + (axis ? place.What : Array.IndexOf(Codes, place.What)));
        }

        public static byte[] Bytes(IList<Layout.Entry> entries)
        {
            var data = new List<byte> { 0, 0 };
            foreach (var entry in entries)
            {
                var own = new List<byte>();
                string name = "";
                foreach (char c in entry.Name) if (c >= ' ' && c < 127 && name.Length < 20) name += c;
                own.Add((byte)(name.Length + (entry.IsStick ? 128 : 0)));
                foreach (char c in name) own.Add((byte)c);
                own.Add((byte)entry.Axes.Count);
                for (int i = 0; i < entry.Axes.Count; i++)
                {
                    own.Add(Of(entry.Axes[i], true));
                    own.Add((byte)(i < entry.Uses.Count ? entry.Uses[i] & 255 : 0));
                }
                own.Add((byte)(entry.Buttons.Count + (entry.Hat ? 128 : 0)));
                foreach (var place in entry.Buttons) own.Add(Of(place, false));
                if (data.Count + own.Count > Longest) continue;
                data.AddRange(own);
                data[1]++;
            }
            data[0] = (byte)data.Count;
            int sum = 0;
            foreach (var one in data) sum = (sum * 31 + one) % 251;
            data.Add((byte)sum);
            return data.ToArray();
        }

        // What each controller shows, step by step. The first step says which of them it is, and how many there are.
        public static List<Pad[]> Steps(byte[] data, int pads)
        {
            var steps = new List<Pad[]>();
            for (int at = -pads; at < data.Length; at += pads)
            {
                var step = new Pad[pads];
                for (int i = 0; i < pads; i++)
                {
                    int value = at < 0 ? 0xA0 + i * 4 + pads - 1 : at + i < data.Length ? data[at + i] : 0;
                    step[i].Buttons = Hat;
                    for (int bit = 0; bit < 8; bit++) if ((value >> bit & 1) != 0) step[i].Buttons |= Bits[bit];
                    step[i].LT = (byte)(steps.Count % 2 == 0 ? 255 : 0);
                }
                steps.Add(step);
            }
            return steps;
        }
    }

    // The driver "ViGEmBus", which makes virtual controllers. Its interface is in ../NOTICE.txt. They go when this is closed.
    public sealed class Driver : IDisposable
    {
        const uint PlugIn = 0x2AA004, Unplug = 0x2AA008, CheckVersion = 0x2AA00C, WaitReady = 0x2AA010, Submit = 0x2AA808;
        static Guid Bus = new Guid("96E42B22-F5E9-42F8-B043-ED0F932F014F");
        readonly SafeFileHandle handle;
        readonly List<uint> serials = new List<uint>();

        Driver(SafeFileHandle handle) { this.handle = handle; }

        // Nil if it is not installed.
        public static Driver Open()
        {
            foreach (var path in Devices.Paths(Bus))
            {
                var handle = Devices.Open(path, true);
                if (handle.IsInvalid) continue;
                var driver = new Driver(handle);
                if (driver.Send(CheckVersion, 8, 1)) return driver;
                driver.Dispose();
            }
            return null;
        }

        bool Send(uint code, uint size, uint second, byte[] rest = null)
        {
            var data = new byte[size];
            BitConverter.GetBytes(size).CopyTo(data, 0);
            BitConverter.GetBytes(second).CopyTo(data, 4);
            if (rest != null) rest.CopyTo(data, 8);
            uint done;
            return DeviceIoControl(handle, code, data, size, IntPtr.Zero, 0, out done, IntPtr.Zero);
        }

        // Adds a controller, in the first place that is free.
        public bool Add()
        {
            for (uint serial = 1; serial <= 64; serial++)
            {
                // Its kind is 0, a wired Xbox 360 controller, with Microsoft's own numbers.
                if (!Send(PlugIn, 16, serial, new byte[] { 0, 0, 0, 0, 0x5E, 0x04, 0x8E, 0x02 })) continue;
                Send(WaitReady, 8, serial);
                serials.Add(serial);
                return true;
            }
            return false;
        }

        public int Count { get { return serials.Count; } }


        public bool Set(int which, Pad pad)
        {
            var rest = new byte[12];
            BitConverter.GetBytes(pad.Buttons).CopyTo(rest, 0);
            rest[2] = pad.LT;
            rest[3] = pad.RT;
            BitConverter.GetBytes(pad.LX).CopyTo(rest, 4);
            BitConverter.GetBytes(pad.LY).CopyTo(rest, 6);
            BitConverter.GetBytes(pad.RX).CopyTo(rest, 8);
            BitConverter.GetBytes(pad.RY).CopyTo(rest, 10);
            return Send(Submit, 20, serials[which], rest);
        }

        public void Dispose()
        {
            foreach (var serial in serials) Send(Unplug, 8, serial);
            serials.Clear();
            handle.Dispose();
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] data, uint size, IntPtr answer, uint answerSize, out uint done, IntPtr overlapped);
    }

    public static class Devices
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Interface { public int Size; public Guid Class; public int Flags; public IntPtr Reserved; }

        // Where the devices of a kind are that are plugged in now.
        public static List<string> Paths(Guid kind)
        {
            var paths = new List<string>();
            IntPtr set = SetupDiGetClassDevs(ref kind, IntPtr.Zero, IntPtr.Zero, 0x12);
            if (set == new IntPtr(-1)) return paths;
            try
            {
                var item = new Interface { Size = Marshal.SizeOf(typeof(Interface)) };
                for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref kind, i, ref item); i++)
                {
                    int size;
                    SetupDiGetDeviceInterfaceDetail(set, ref item, IntPtr.Zero, 0, out size, IntPtr.Zero);
                    IntPtr detail = Marshal.AllocHGlobal(Math.Max(size, 16));
                    Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                    if (SetupDiGetDeviceInterfaceDetail(set, ref item, detail, size, out size, IntPtr.Zero))
                        paths.Add(Marshal.PtrToStringUni(IntPtr.Add(detail, 4)));
                    Marshal.FreeHGlobal(detail);
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return paths;
        }

        public static SafeFileHandle Open(string path, bool write)
        {
            return CreateFile(path, write ? 0xC0000000 : 0x80000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid kind, IntPtr enumerator, IntPtr parent, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid kind, uint index, ref Interface item);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref Interface item, IntPtr detail, int size, out int needed, IntPtr info);
        [DllImport("setupapi.dll")]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    }
}
