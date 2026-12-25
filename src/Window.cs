// The window: a list of flight controls to tick, and what is missing.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("StickBridge")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace StickBridge
{
    public class Window : Form
    {
        const string DriverPage = "https://github.com/nefarius/ViGEmBus/releases/latest";
        readonly Label words = new Label { Dock = DockStyle.Top, Height = 92, Font = new Font("Segoe UI", 11) };
        readonly CheckedListBox list = new CheckedListBox { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 10), IntegralHeight = false, CheckOnClick = true };
        readonly Button tell = new Button { Dock = DockStyle.Bottom, Height = 36, Text = "Send the names to the game again" };
        readonly Button choose = new Button { Dock = DockStyle.Bottom, Height = 36, Text = "Set as main stick (the others keep working)", Enabled = false };
        readonly Button get = new Button { Dock = DockStyle.Bottom, Height = 40, Text = "Get the driver (opens its page)", Visible = false };
        volatile bool stopping;
        volatile string say = "Looking for your flight controls...";
        volatile bool needsDriver;
        volatile string[] keys = new string[0], names = new string[0];
        volatile bool[] ticked = new bool[0];
        string shown = "";
        bool filling;
        volatile Bridge bridge;

        public Window()
        {
            Text = "StickBridge";
            ClientSize = new Size(520, 380);
            Padding = new Padding(14);
            MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            StartPosition = FormStartPosition.CenterScreen;
            Controls.Add(list);
            Controls.Add(words);
            Controls.Add(choose);
            Controls.Add(tell);
            Controls.Add(get);
            get.Click += delegate { Process.Start(DriverPage); };
            choose.Click += delegate
            {
                var now = bridge;
                if (now != null && list.SelectedIndex >= 0 && list.SelectedIndex < keys.Length) now.Wish = keys[list.SelectedIndex];
            };
            tell.Click += delegate { var now = bridge; if (now != null) now.Tell = true; };
            list.ItemCheck += (sender, e) =>
            {
                var now = bridge;
                if (filling || now == null || e.Index >= keys.Length) return;
                lock (now.Ticks) now.Ticks.Enqueue(new System.Collections.Generic.KeyValuePair<string, bool>(keys[e.Index], e.NewValue == CheckState.Checked));
            };
            list.SelectedIndexChanged += delegate { choose.Enabled = list.SelectedIndex >= 0; };
            var timer = new System.Windows.Forms.Timer { Interval = 250, Enabled = true };
            timer.Tick += delegate { Show_(); };
            var work = new Thread(Work);
            work.Start();
            FormClosing += delegate { stopping = true; work.Join(3000); };
        }

        void Show_()
        {
            words.Text = say;
            get.Visible = needsDriver;
            var now = names;
            var on = ticked;
            string all = string.Join("\n", now) + string.Join(",", on);
            if (all == shown || on.Length != now.Length) return;
            shown = all;
            filling = true;
            int at = list.SelectedIndex;
            list.Items.Clear();
            for (int i = 0; i < now.Length; i++) list.Items.Add(now[i], on[i]);
            filling = false;
            list.SelectedIndex = at < now.Length ? at : -1;
            choose.Enabled = list.SelectedIndex >= 0;
        }

        static string PlacesFile
        {
            get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StickBridge", "devices.txt"); }
        }

        void Work()
        {
            timeBeginPeriod(1);
            while (!stopping)
            {
                if (Process.GetProcessesByName("x360ce").Length > 0)
                {
                    // Both at once would give the game every movement twice.
                    say = "Close x360ce first. This program does the same by itself.";
                    needsDriver = false;
                    Thread.Sleep(1000);
                    continue;
                }
                using (var now = new Bridge(PlacesFile))
                {
                    bridge = now;
                    for (int i = 1; !stopping; i++)
                    {
                        now.Step();
                        if (i % 50 == 1) Tell(now);
                        if (i % 1000 == 0 && Process.GetProcessesByName("x360ce").Length > 0) break;
                        Thread.Sleep(now.Working ? 4 : 20);
                    }
                    bridge = null;
                }
            }
            timeEndPeriod(1);
        }

        void Tell(Bridge now)
        {
            needsDriver = !now.HasDriver;
            var k = new System.Collections.Generic.List<string>();
            var n = new System.Collections.Generic.List<string>();
            var t = new System.Collections.Generic.List<bool>();
            foreach (var reader in now.Readers)
            {
                var entry = now.Layout.Of(reader.Device.Key);
                k.Add(reader.Device.Key);
                t.Add(entry != null && entry.On);
                n.Add(reader.Device.Name + "   " + reader.Device.Axes.Count + " axes, " + reader.Device.Buttons + " buttons" + (entry != null && entry.IsStick ? "   (main stick)" : ""));
            }
            keys = k.ToArray();
            names = n.ToArray();
            ticked = t.ToArray();
            if (needsDriver) { say = "One thing is missing: a free driver called ViGEmBus.\nInstall it once. This window goes on by itself."; return; }
            if (!now.Working) { say = "Move the stick once."; return; }
            say = (k.Count == 0 ? "No flight controls are plugged in. Your mouse's side buttons work in Roblox now." : "Tick everything you want to use in Roblox: all of it works at the same time. Leave this window open.\nChoose in the game's own settings what everything does.")
                + (now.Tell ? "\nThe game hears which is which as soon as it is in front." : "")
                + (now.NoPlace > 0 ? "\n" + now.NoPlace + " axes or buttons did not fit." : "");
        }

        [System.Runtime.InteropServices.DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [System.Runtime.InteropServices.DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

        [STAThread]
        static void Main()
        {
            bool first;
            using (new Mutex(true, "StickBridge", out first))
            {
                if (!first) return; // it is open already
                Application.EnableVisualStyles();
                Application.Run(new Window());
            }
        }
    }
}
