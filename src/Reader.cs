// Reads flight sticks from Windows, with what each of them says about its own axes.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace StickBridge
{
    public sealed class Reader : IDisposable
    {
        const int Ok = 0x00110000, Input = 0;
        public readonly Device Device = new Device();
        public string Path;
        public volatile bool Gone;
        public volatile State Now; // nil until it has said something

        readonly SafeFileHandle handle;
        IntPtr about; // what Windows knows of its reports
        int length;
        long hatMin, hatMax;

        Reader(SafeFileHandle handle) { this.handle = handle; }

        // Every flight device that is plugged in, without those that are open already. Gamepads do not count: Roblox reads those by itself.
        public static List<Reader> Find(ICollection<string> open)
        {
            var found = new List<Reader>();
            Guid kind;
            HidD_GetHidGuid(out kind);
            foreach (var path in Devices.Paths(kind))
            {
                if (open.Contains(path)) continue;
                if (path.IndexOf("ig_", StringComparison.OrdinalIgnoreCase) >= 0) continue; // an Xbox controller, real or ours
                var handle = Devices.Open(path, false);
                if (handle.IsInvalid) continue;
                var reader = new Reader(handle) { Path = path };
                if (reader.Learn()) found.Add(reader);
                else reader.Dispose();
            }
            return found;
        }

        bool Learn()
        {
            if (!HidD_GetPreparsedData(handle, out about)) return false;
            var caps = new ushort[32];
            if (HidP_GetCaps(about, caps) != Ok ) return false;
            // A joystick, something else with several axes, or a flight simulator's own kind of thing. 5 would be a gamepad.
            if (!(caps[1] == 1 && (caps[0] == 4 || caps[0] == 8) || caps[1] == 2)) return false;
            length = caps[2];
            ushort count = caps[24];
            var list = new byte[72 * Math.Max((int)count, 1)];
            if (count > 0 && HidP_GetValueCaps(Input, list, ref count, about) == Ok)
            {
                for (int i = 0; i < count; i++)
                {
                    int at = i * 72;
                    ushort page = BitConverter.ToUInt16(list, at), from = BitConverter.ToUInt16(list, at + 56);
                    ushort to = list[at + 12] != 0 ? BitConverter.ToUInt16(list, at + 58) : from;
                    long min = BitConverter.ToInt32(list, at + 40), max = BitConverter.ToInt32(list, at + 44);
                    for (int usage = from; usage <= to; usage++)
                    {
                        if (page == 1 && usage == 0x39) { Device.Hat = true; hatMin = min; hatMax = max; }
                        else if (page == 1 && usage >= 0x30 && usage <= 0x38 || page == 2 && usage >= 0xB0) Device.Axes.Add(new Axis { Page = page, Usage = (ushort)usage, Bits = BitConverter.ToUInt16(list, at + 18), Min = min, Max = max });
                    }
                }
            }
            count = caps[23];
            list = new byte[72 * Math.Max((int)count, 1)];
            if (count > 0 && HidP_GetButtonCaps(Input, list, ref count, about) == Ok)
                for (int i = 0; i < count; i++)
                    if (BitConverter.ToUInt16(list, i * 72) == 9)
                        Device.Buttons = Math.Max(Device.Buttons, BitConverter.ToUInt16(list, i * 72 + (list[i * 72 + 12] != 0 ? 58 : 56)));
            if (Device.Axes.Count == 0) return false;
            var numbers = new ushort[6];
            numbers[0] = 12;
            HidD_GetAttributes(handle, numbers);
            Device.Key = numbers[2].ToString("X4") + ":" + numbers[3].ToString("X4"); // its maker and model
            var name = new StringBuilder(127);
            Device.Name = HidD_GetProductString(handle, name, name.Capacity * 2) && name.Length > 0 ? name.ToString().Trim() : "Flight controls";
            return true;
        }

        public void Start()
        {
            new Thread(Run) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
        }

        void Run()
        {
            var report = new byte[length];
            uint got;
            var last = new State { Axes = new double[Device.Axes.Count], Buttons = new bool[Device.Buttons] };
            while (ReadFile(handle, report, (uint)length, out got, IntPtr.Zero) && got > 0)
            {
                var next = Parse(report, last);
                if (next != null) Now = last = next;
            }
            Gone = true;
        }

        // Nil if this report has nothing for us. What it does not mention stays as it was.
        State Parse(byte[] report, State last)
        {
            var next = new State { Axes = (double[])last.Axes.Clone(), Buttons = last.Buttons, Hat = last.Hat };
            bool any = false;
            uint raw;
            for (int i = 0; i < Device.Axes.Count; i++)
            {
                if (HidP_GetUsageValue(Input, Device.Axes[i].Page, 0, Device.Axes[i].Usage, out raw, about, report, (uint)length) != Ok) continue;
                next.Axes[i] = Device.Axes[i].Share(raw);
                any = true;
            }
            if (Device.Hat && HidP_GetUsageValue(Input, 1, 0, 0x39, out raw, about, report, (uint)length) == Ok)
            {
                // Four or eight directions, and anything else is let go.
                next.Hat = raw < hatMin || raw > hatMax ? -1 : (int)((raw - hatMin) * 8 / (hatMax - hatMin + 1));
                any = true;
            }
            var pressed = new ushort[Device.Buttons];
            uint count = (uint)Device.Buttons;
            if (Device.Buttons > 0 && HidP_GetUsages(Input, 9, 0, pressed, ref count, about, report, (uint)length) == Ok)
            {
                next.Buttons = new bool[Device.Buttons];
                for (int i = 0; i < count; i++) if (pressed[i] >= 1 && pressed[i] <= Device.Buttons) next.Buttons[pressed[i] - 1] = true;
                any = true;
            }
            return any ? next : null;
        }

        public void Dispose()
        {
            Gone = true;
            CancelIoEx(handle, IntPtr.Zero); // or closing waits for the stick to move
            handle.Dispose();
        }

        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid kind);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle device, out IntPtr about);
        [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle device, [In, Out] ushort[] numbers);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)] static extern bool HidD_GetProductString(SafeFileHandle device, StringBuilder name, int bytes);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr about, [Out] ushort[] caps);
        [DllImport("hid.dll")] static extern int HidP_GetValueCaps(int kind, [Out] byte[] list, ref ushort count, IntPtr about);
        [DllImport("hid.dll")] static extern int HidP_GetButtonCaps(int kind, [Out] byte[] list, ref ushort count, IntPtr about);
        [DllImport("hid.dll")] static extern int HidP_GetUsageValue(int kind, ushort page, ushort link, ushort usage, out uint value, IntPtr about, byte[] report, uint length);
        [DllImport("hid.dll")] static extern int HidP_GetUsages(int kind, ushort page, ushort link, [Out] ushort[] list, ref uint count, IntPtr about, byte[] report, uint length);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle file, byte[] data, uint size, out uint got, IntPtr overlapped);
        [DllImport("kernel32.dll")] static extern bool CancelIoEx(SafeFileHandle file, IntPtr overlapped);
    }

    // Keeps all flight devices and the controllers together. Call Step often, from one thread.
    public sealed class Bridge : IDisposable
    {
        const int Most = 4; // controllers that Windows has room for
        const int StickSec = 2; // how long it waits for a stick to say where it stands
        public readonly List<Reader> Readers = new List<Reader>();
        public Layout Layout;
        public bool HasDriver;
        public int NoPlace; // axes and buttons that did not fit
        public volatile string Wish; // the key of the device that the player has just chosen as the stick
        public readonly Queue<KeyValuePair<string, bool>> Ticks = new Queue<KeyValuePair<string, bool>>(); // devices just ticked or not. Lock it
        public volatile bool Tell = true; // the game has to hear which device is which, as soon as it is in front
        readonly string file;
        readonly Pad[] pads = new Pad[Most];
        Driver driver;
        int nextLook, waitUntil, nextFront, frontSince, codeFrom;
        bool front;
        List<Pad[]> code;

        // file: where the places of the devices are kept, or nil.
        public Bridge(string file)
        {
            this.file = file;
            Layout = new Layout();
            try { if (file != null && File.Exists(file)) Layout = Layout.Read(File.ReadAllText(file)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static bool Past(int when) { return unchecked(Environment.TickCount - when) >= 0; }

        public List<string> Present { get { return Readers.ConvertAll(r => r.Device.Key); } }

        public bool Working { get { return driver != null && driver.Count > 0; } }

        public void Step()
        {
            foreach (var gone in Readers.FindAll(r => r.Gone))
            {
                // A stick is let go. A lever or pedal stays where it was, or the engines would jump.
                var entry = Layout.Of(gone.Device.Key);
                if (entry != null && entry.IsStick) { pads[0].LX = pads[0].LY = pads[0].RX = 0; }
                gone.Dispose();
                Readers.Remove(gone);
            }
            if (Past(nextLook))
            {
                nextLook = unchecked(Environment.TickCount + 1500);
                Look();
            }
            if (Wish != null)
            {
                Layout.Choose(Wish, Readers.ConvertAll(r => r.Device));
                Wish = null;
                Changed();
            }
            lock (Ticks)
                while (Ticks.Count > 0)
                {
                    var tick = Ticks.Dequeue();
                    var reader = Readers.Find(r => r.Device.Key == tick.Key);
                    var entry = reader == null ? null : tick.Value ? Layout.Give(reader.Device, Present) : Layout.Of(tick.Key);
                    if (entry != null) entry.On = tick.Value;
                    Changed();
                }
            HasDriver = driver != null;
            if (driver == null) return;
            if (driver.Count == 0 && !Past(waitUntil) && Readers.Exists(r => r.Now == null)) return;
            int wanted = Math.Min(Layout.Pads(Present), Most);
            while (driver.Count < wanted && driver.Add()) { }
            for (int i = 0; i < Most; i++) { pads[i].Buttons = 0; }
            var out_ = (Pad[])pads.Clone();
            foreach (var reader in Readers)
            {
                var now = reader.Now;
                var entry = Layout.Of(reader.Device.Key);
                if (now == null || entry == null || !entry.On) continue;
                // Triggers that are buttons have to go up again, those that are axes stay.
                foreach (var place in entry.Buttons)
                {
                    if (place.Pad >= 0 && place.What == Place.LT) out_[place.Pad].LT = 0;
                    if (place.Pad >= 0 && place.What == Place.RT) out_[place.Pad].RT = 0;
                }
                Layout.Apply(entry, now, out_);
            }
            if (Held(5)) Layout.Press(Layout.Back, out_);
            if (Held(6)) Layout.Press(Layout.Forward, out_);
            out_.CopyTo(pads, 0);
            var telling = Telling();
            for (int i = 0; i < driver.Count && i < Most; i++) driver.Set(i, telling != null && i < telling.Length ? telling[i] : out_[i]);
        }

        // One step of the code, or nil if there is nothing to tell now.
        Pad[] Telling()
        {
            if (Past(nextFront))
            {
                nextFront = unchecked(Environment.TickCount + 200);
                bool now = InFront();
                if (now && !front) frontSince = Environment.TickCount;
                front = now;
            }
            if (code == null && Tell && front && Past(frontSince + 700))
            {
                Tell = false;
                var entries = new List<Layout.Entry>();
                foreach (var key in Present) { var entry = Layout.Of(key); if (entry != null && entry.On) entries.Add(entry); }
                code = Code.Steps(Code.Bytes(entries), driver.Count);
                codeFrom = Environment.TickCount;
            }
            if (code == null) return null;
            int step = unchecked(Environment.TickCount - codeFrom) / Code.StepMs;
            if (step < code.Count && front) return code[step];
            if (step < code.Count) Tell = true; // the player went away in the middle of it
            code = null;
            return null;
        }

        static bool InFront()
        {
            uint id;
            GetWindowThreadProcessId(GetForegroundWindow(), out id);
            try { using (var process = System.Diagnostics.Process.GetProcessById((int)id)) return process.ProcessName.StartsWith("Roblox", StringComparison.OrdinalIgnoreCase); }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        void Changed()
        {
            Array.Clear(pads, 0, pads.Length);
            Tell = true;
            Keep();
        }

        // Whether one of the mouse's side buttons is down, which Roblox itself does not tell games.
        static bool Held(int button) { return (GetAsyncKeyState(button) & 0x8000) != 0; }

        void Look()
        {
            if (driver == null) driver = Driver.Open();
            var found = Reader.Find(Readers.ConvertAll(r => r.Path));
            if (found.Count > 0) waitUntil = unchecked(Environment.TickCount + StickSec * 1000);
            foreach (var reader in found)
            {
                // Two of the same kind are told apart by their order.
                string key = reader.Device.Key;
                for (int i = 2; Readers.Exists(r => r.Device.Key == reader.Device.Key); i++) reader.Device.Key = key + "#" + i;
                Readers.Add(reader);
                reader.Start();
            }
            if (found.Count == 0) return;
            // The one that looks most like a stick first, so that it gets the stick's places.
            var order = new List<Reader>(found);
            order.Sort((a, b) => b.Device.Likeness.CompareTo(a.Device.Likeness));
            // Only a stick starts by itself. The player ticks the rest, and what was ticked once stays so.
            foreach (var reader in order)
            {
                var known = Layout.Of(reader.Device.Key);
                bool on = known != null ? known.On : reader.Device.Likeness > 1 && !Layout.Entries.Exists(e => e.IsStick && Present.Contains(e.Key));
                if (known == null && !on) continue;
                Layout.Give(reader.Device, Present).On = on;
            }
            Tell = true;
            Keep();
        }

        void Keep()
        {
            NoPlace = 0;
            foreach (var key in Present)
            {
                var entry = Layout.Of(key);
                if (entry != null && entry.On) NoPlace += entry.Axes.FindAll(p => p.Pad < 0).Count + entry.Buttons.FindAll(p => p.Pad < 0).Count;
            }
            if (file == null) return;
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));
                File.WriteAllText(file, Layout.Write());
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public Pad[] Pads { get { return (Pad[])pads.Clone(); } }

        public void Dispose()
        {
            foreach (var reader in Readers) reader.Dispose();
            Readers.Clear();
            if (driver != null) driver.Dispose();
            driver = null;
            HasDriver = false;
        }

        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    }
}
