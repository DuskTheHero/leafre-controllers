// Leafre Controllers: the small Windows app that reads GameCube and Switch controllers for the
// platform fighter (Battle Square) on leafre.gg.
//
// What it is for: Firefox gives a web page no way to reach a USB device, so the fighter's page
// can't read a GameCube controller adapter (Nintendo's Wii U / Switch one, USB 057e:0337) or a
// wired Switch / Switch 2 Pro Controller by itself there. This app reads them and hands what they
// say to the page, over a connection that never leaves this computer (127.0.0.1, port 28337).
//
// How it works for the player:
//   - a real window with the site's logo, and an icon by the clock (closing the window hides it
//     there; "Quit" stops it);
//   - the page can start it: it registers the link kind "leafre-controllers:" for this Windows
//     account (HKCU, no administrator needed), so a "Start it" button on the page opens it;
//   - "Start with Windows", if the player ticks it (never by itself);
//   - it only touches the controllers while a Battle Square page is listening, and lets go of them
//     a few seconds after the last one closes, so Steam, Dolphin and other games have them the
//     rest of the time.
//
// What it does, and all it does:
//   - finds the adapter (with Windows' own driver, or with the WinUSB driver Zadig puts on it for
//     Dolphin / Slippi), asks it to start sending, and reads its packets;
//   - Switch Pro Controllers by cable (USB 057e:2009): greets each and reads it;
//   - Switch 2 Pro Controllers by cable (USB 057e:2069): wakes each on its second USB door (the
//     messages SDL sends, 2026-12) and reads it;
//   - passes each packet on to the fighter's page, and only to pages of leafre.gg or of this
//     computer; nothing is sent anywhere else, nothing is saved but its own few settings;
//   - looks whether Steam is running (its process, by name; nothing else of it is read) and says
//     so when Steam seems to hold a controller.
// What it writes on the computer (all under this Windows account, all removed by "Remove from
// this computer"): the link kind (HKCU\Software\Classes\leafre-controllers), the site it was last
// used from (HKCU\Software\Leafre\Controllers), and, only if ticked, its line under Windows' Run.
//
// Built with build.cmd: one call of the C# compiler that comes with Windows (csc.exe of the .NET
// Framework 4, C# 5), with the icon, the manifest and the logo inside. leafre.gg hands out the
// same build as LeafreControllers.exe.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

[assembly: AssemblyTitle("Leafre Controllers")]
[assembly: AssemblyDescription("Reads GameCube and Switch controllers for Battle Square on leafre.gg")]
[assembly: AssemblyCompany("leafre.gg")]
[assembly: AssemblyProduct("Leafre Controllers")]
[assembly: AssemblyCopyright("leafre.gg, an unofficial fan site")]
[assembly: AssemblyVersion("5.0.0.0")]
[assembly: AssemblyFileVersion("5.0.0.0")]

public static class LeafreGc
{
    /** The page's door. (LEAFRE_CONTROLLERS_PORT: another one, for trying it out beside a running one.) */
    public static int PORT = 28337;
    /** Trying it out: nothing is written to the registry. */
    public static bool TEST;
    const string ADAPTER = "vid_057e&pid_0337";
    public const string VERSION = "5";
    const string SWITCH1 = "vid_057e&pid_2009";
    const string SWITCH2 = "vid_057e&pid_2069";
    static readonly Guid HID_GUID = new Guid("4d1e55b2-f16f-11cf-88cb-001111000030");

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool ReadFile(SafeFileHandle h, byte[] buf, uint len, out uint done, IntPtr overlapped);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool WriteFile(SafeFileHandle h, byte[] buf, uint len, out uint done, IntPtr overlapped);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CancelIoEx(SafeFileHandle h, IntPtr overlapped);
    [DllImport("winusb.dll", SetLastError = true)]
    static extern bool WinUsb_Initialize(SafeFileHandle device, out IntPtr handle);
    [DllImport("winusb.dll", SetLastError = true)]
    static extern bool WinUsb_Free(IntPtr handle);
    [DllImport("winusb.dll", SetLastError = true)]
    static extern bool WinUsb_WritePipe(IntPtr handle, byte pipe, byte[] buf, uint len, out uint done, IntPtr overlapped);
    [DllImport("winusb.dll", SetLastError = true)]
    static extern bool WinUsb_ReadPipe(IntPtr handle, byte pipe, byte[] buf, uint len, out uint done, IntPtr overlapped);
    [DllImport("winusb.dll", SetLastError = true)]
    static extern bool WinUsb_SetPipePolicy(IntPtr handle, byte pipe, uint policy, uint len, ref uint value);
    [DllImport("winusb.dll", SetLastError = true)]
    static extern bool WinUsb_QueryInterfaceSettings(IntPtr handle, byte alt, out UsbInterface desc);
    [DllImport("winusb.dll", SetLastError = true)]
    static extern bool WinUsb_QueryPipe(IntPtr handle, byte alt, byte index, out UsbPipe pipe);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_List_Size(out uint len, ref Guid guid, string deviceId, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_List(ref Guid guid, string deviceId, char[] buf, uint len, uint flags);
    [DllImport("hid.dll")]
    static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
    [DllImport("hid.dll")]
    static extern bool HidD_FreePreparsedData(IntPtr data);
    [DllImport("hid.dll")]
    static extern int HidP_GetCaps(IntPtr data, out HidCaps caps);

    [StructLayout(LayoutKind.Sequential)]
    struct HidCaps
    {
        public ushort Usage, UsagePage, InputLen, OutputLen, FeatureLen;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        public ushort[] Reserved;
        public ushort A, B, C, D, E, F, G, H, I, J;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct UsbInterface
    {
        public byte Length, Type, Number, Alternate, Endpoints, Class, SubClass, Protocol, Name;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct UsbPipe
    {
        public int Kind;
        public byte Id;
        public ushort MaxPacket;
        public byte Interval;
    }

    // ---- What happened, for the window's "Details". ----

    static readonly List<string> logLines = new List<string>();

    static void Log(string line)
    {
        if (line == null || line.Trim() == "") return;
        lock (logLines)
        {
            logLines.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + line.Trim());
            if (logLines.Count > 300) logLines.RemoveAt(0);
        }
    }

    public static string LogText()
    {
        lock (logLines) return string.Join("\r\n", logLines.ToArray());
    }

    // ---- The page's side: a tiny WebSocket server on this computer only. ----

    static readonly List<TcpClient> clients = new List<TcpClient>();
    static string status = "";
    static readonly Stopwatch clock = Stopwatch.StartNew();
    /** When the last listening page went (the controllers are kept a few seconds longer: a reload). */
    static long goneAt = -100000;
    /** The site the last page that listened came from (its origin), for "Open Battle Square". */
    public static volatile string site = "";

    /** Only the fighter's own pages may listen: leafre.gg and its sub-sites, and this computer. */
    public static bool OriginAllowed(string origin)
    {
        Uri u;
        if (!Uri.TryCreate(origin, UriKind.Absolute, out u)) return false;
        if (u.Scheme != "http" && u.Scheme != "https") return false;
        string h = u.Host.ToLowerInvariant();
        return h == "leafre.gg" || h.EndsWith(".leafre.gg") || h == "localhost" || h.EndsWith(".localhost") || h == "127.0.0.1";
    }

    /** How many pages are listening now. */
    public static int Listening()
    {
        lock (clients) return clients.Count;
    }

    /**
     * Whether the controllers should be read now: a page is listening, or one was a moment ago.
     * The rest of the time nothing is opened, so other programs (Steam, Dolphin) have them.
     */
    public static bool Wanted()
    {
        lock (clients)
        {
            if (clients.Count > 0) return true;
            return clock.ElapsedMilliseconds - goneAt < 4000;
        }
    }

    /** A page went away (it closed, or couldn't be sent to). */
    static void Drop(TcpClient c)
    {
        bool had;
        lock (clients)
        {
            had = clients.Remove(c);
            if (had) goneAt = clock.ElapsedMilliseconds;
        }
        try { c.Close(); } catch { }
        if (had) Log("A Battle Square page stopped listening.");
    }

    /** Wait for a page to close its side (it never sends anything else that matters). */
    static void Drain(TcpClient c)
    {
        byte[] buf = new byte[256];
        try
        {
            NetworkStream s = c.GetStream();
            while (true)
            {
                int n = s.Read(buf, 0, buf.Length);
                // (Nothing more, or the WebSocket's own "close" message.)
                if (n <= 0 || (buf[0] & 0x0F) == 8) break;
            }
        }
        catch { }
        Drop(c);
    }

    static void Serve(TcpListener listener)
    {
        while (true)
        {
            TcpClient c = null;
            try
            {
                c = listener.AcceptTcpClient();
                c.NoDelay = true;
                c.SendTimeout = 500;
                c.ReceiveTimeout = 2000;
                NetworkStream s = c.GetStream();
                // (The request: read up to the empty line that ends it.)
                StringBuilder head = new StringBuilder();
                byte[] one = new byte[1];
                while (head.Length < 8192 && !head.ToString().EndsWith("\r\n\r\n"))
                {
                    if (s.Read(one, 0, 1) != 1) break;
                    head.Append((char)one[0]);
                }
                string key = null, origin = null;
                foreach (string line in head.ToString().Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int at = line.IndexOf(':');
                    if (at < 0) continue;
                    string name = line.Substring(0, at).Trim().ToLowerInvariant();
                    string value = line.Substring(at + 1).Trim();
                    if (name == "sec-websocket-key") key = value;
                    if (name == "origin") origin = value;
                }
                if (key == null || origin == null || !OriginAllowed(origin))
                {
                    byte[] no = Encoding.ASCII.GetBytes("HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    s.Write(no, 0, no.Length);
                    c.Close();
                    continue;
                }
                string accept;
                using (SHA1 sha = SHA1.Create())
                    accept = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                byte[] yes = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
                s.Write(yes, 0, yes.Length);
                c.ReceiveTimeout = 0;
                lock (clients)
                {
                    clients.Add(c);
                    if (status != "") SendTo(c, 0x81, Encoding.UTF8.GetBytes(status), Encoding.UTF8.GetByteCount(status));
                }
                Uri from = new Uri(origin);
                string o = from.GetLeftPart(UriPartial.Authority);
                if (o != site)
                {
                    site = o;
                    Settings.SaveSite(o);
                }
                Log("A Battle Square page is listening (" + from.Host + ").");
                TcpClient mine = c;
                Thread t = new Thread(delegate() { Drain(mine); });
                t.IsBackground = true;
                t.Start();
            }
            catch
            {
                if (c != null) try { c.Close(); } catch { }
            }
        }
    }

    static bool SendTo(TcpClient c, byte kind, byte[] data, int len)
    {
        try
        {
            byte[] frame;
            if (len < 126)
            {
                frame = new byte[2 + len];
                frame[1] = (byte)len;
                Buffer.BlockCopy(data, 0, frame, 2, len);
            }
            else
            {
                frame = new byte[4 + len];
                frame[1] = 126;
                frame[2] = (byte)(len >> 8);
                frame[3] = (byte)len;
                Buffer.BlockCopy(data, 0, frame, 4, len);
            }
            frame[0] = kind;
            c.GetStream().Write(frame, 0, frame.Length);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /** kind 0x82: a packet from a controller; 0x81: a line of text (the app's state). */
    static void Broadcast(byte kind, byte[] data, int len)
    {
        List<TcpClient> dead = null;
        lock (clients)
        {
            for (int i = clients.Count - 1; i >= 0; i--)
                if (!SendTo(clients[i], kind, data, len))
                {
                    if (dead == null) dead = new List<TcpClient>();
                    dead.Add(clients[i]);
                }
        }
        if (dead != null)
            foreach (TcpClient c in dead) Drop(c);
    }

    /** Tell the page (and the window, when it changes) how the adapter stands. */
    static void Say(bool adapter, string note)
    {
        bool changed;
        lock (clients)
        {
            changed = note != lastNote || adapter != lastAdapter;
            lastAdapter = adapter;
            lastNote = note;
        }
        if (changed) Log(note);
        Push();
    }

    static bool lastAdapter;
    static string lastNote = "";
    /** How each Switch controller plugged in stands (by its door's path), for the page. */
    static readonly Dictionary<string, string> switchLines = new Dictionary<string, string>();

    static string Quote(string s)
    {
        return "\"" + s.Replace("\\", "\\\\").Replace("\"", "'") + "\"";
    }

    /** Send the page the whole state: { helper, adapter, note, switches, steam }. */
    static void Push()
    {
        string json;
        lock (clients)
        {
            string sw = "";
            lock (switchLines)
                foreach (string line in switchLines.Values) sw += (sw == "" ? "" : " ") + line;
            json = "{\"helper\":" + VERSION + ",\"adapter\":" + (lastAdapter ? "true" : "false") + ",\"note\":" + Quote(lastNote) + ",\"switches\":" + Quote(sw) + ",\"steam\":" + Quote(steamLine) + "}";
            status = json;
        }
        byte[] b = Encoding.UTF8.GetBytes(json);
        Broadcast(0x81, b, b.Length);
    }

    /** How one Switch controller stands now (null: it is gone). Said to the page when it changes. */
    static void SwitchSay(string path, string line)
    {
        if (line == null) Unblocked(path);
        lock (switchLines)
        {
            string was;
            switchLines.TryGetValue(path, out was);
            if (was == line) return;
            if (line == null) switchLines.Remove(path);
            else switchLines[path] = line;
        }
        if (line != null) Log(line);
        Push();
    }

    // ---- Letting go. ----
    // Doors being read now. When no page listens any more, their reads are called off, so each
    // reader ends and closes its door (IdleWatch): a silent controller would otherwise be waited
    // on for ever.

    static readonly List<SafeFileHandle> live = new List<SafeFileHandle>();

    static void Hold(SafeFileHandle h)
    {
        lock (live) live.Add(h);
    }

    static void LetGo(SafeFileHandle h)
    {
        lock (live) live.Remove(h);
    }

    static void IdleWatch()
    {
        while (true)
        {
            Thread.Sleep(300);
            if (Wanted()) continue;
            lock (live)
                foreach (SafeFileHandle h in live)
                    try { if (!h.IsInvalid && !h.IsClosed) CancelIoEx(h, IntPtr.Zero); } catch { }
        }
    }

    // ---- Steam. ----
    // Steam's controller support (Steam Input) often takes a GameCube adapter or a Switch Pro
    // Controller for itself: then it can't be opened here (Windows says "access denied" or "in use"),
    // or it opens but stays silent (Steam's own greeting fights ours). When that happens while Steam
    // is running, it is said at once, in the window and on the page ({ steam }), with what to do.

    static volatile bool steamOn;
    static volatile string steamLine = "";
    /** What can't be read now (a key: "adapter" or a Switch controller's door) and its name. */
    static readonly Dictionary<string, string> blocked = new Dictionary<string, string>();

    /** Whether Steam is running now (its process, by name). */
    static bool SteamRunning()
    {
        try
        {
            Process[] list = Process.GetProcessesByName("steam");
            bool on = list.Length > 0;
            foreach (Process p in list) p.Dispose();
            return on;
        }
        catch { return false; }
    }

    /** Windows' answers that mean another program has the device: access denied, in use, busy. */
    static bool InUse(int err)
    {
        return err == 5 || err == 32 || err == 170;
    }

    static void Blocked(string key, string name)
    {
        lock (blocked)
        {
            string was;
            if (blocked.TryGetValue(key, out was) && was == name) return;
            blocked[key] = name;
        }
        SteamCheck();
    }

    static void Unblocked(string key)
    {
        bool had;
        lock (blocked) had = blocked.Remove(key);
        if (had) SteamCheck();
    }

    /** Say (or stop saying) that Steam keeps a controller from being read. */
    static void SteamCheck()
    {
        List<string> names = new List<string>();
        lock (blocked)
            foreach (string n in blocked.Values)
                if (!names.Contains(n)) names.Add(n);
        string line = "";
        if (steamOn && names.Count > 0)
            line = "Steam is running and seems to be holding your " + string.Join(" and ", names.ToArray()) +
                ", so it can't be read for Battle Square. Quit Steam (right-click its icon by the clock, then Exit), or in Steam open Settings > Controller and turn off Steam Input for Switch and GameCube controllers. Then unplug the controller and plug it back in.";
        if (line == steamLine) return;
        steamLine = line;
        Log(line != "" ? "! " + line : "Steam isn't in the way any more.");
        Push();
    }

    /** Every two seconds: whether Steam is running (it may be started, or quit, while this runs). */
    static void WatchSteam()
    {
        while (true)
        {
            bool on = SteamRunning();
            if (on != steamOn)
            {
                steamOn = on;
                SteamCheck();
            }
            Thread.Sleep(2000);
        }
    }

    // ---- The adapter's side. ----

    static List<string> Paths(Guid guid)
    {
        return Paths(guid, ADAPTER);
    }

    /** The doors (device paths) of this kind whose name holds `match` (a device's vid_...&pid_...). */
    static List<string> Paths(Guid guid, string match)
    {
        List<string> found = new List<string>();
        uint len;
        if (CM_Get_Device_Interface_List_Size(out len, ref guid, null, 0) != 0 || len < 2) return found;
        char[] buf = new char[len];
        if (CM_Get_Device_Interface_List(ref guid, null, buf, len, 0) != 0) return found;
        foreach (string p in new string(buf).Split(new char[] { '\0' }, StringSplitOptions.RemoveEmptyEntries))
            if (p.ToLowerInvariant().Contains(match)) found.Add(p);
        return found;
    }

    /** The names (GUIDs) the WinUSB driver gives the adapter's door, from the registry. */
    static List<Guid> WinUsbGuids()
    {
        return WinUsbGuids("VID_057E&PID_0337");
    }

    /** The names (GUIDs) the WinUSB driver gives a device's door (`device`: its USB key, like VID_057E&PID_0337). */
    static List<Guid> WinUsbGuids(string device)
    {
        List<Guid> found = new List<Guid>();
        try
        {
            using (RegistryKey dev = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Enum\\USB\\" + device))
            {
                if (dev == null) return found;
                foreach (string inst in dev.GetSubKeyNames())
                    using (RegistryKey p = dev.OpenSubKey(inst + "\\Device Parameters"))
                    {
                        if (p == null) continue;
                        foreach (string name in new string[] { "DeviceInterfaceGUIDs", "DeviceInterfaceGUID" })
                        {
                            object v = p.GetValue(name);
                            string[] all = v as string[];
                            if (all == null && v is string) all = new string[] { (string)v };
                            if (all == null) continue;
                            foreach (string g in all)
                            {
                                Guid guid;
                                if (Guid.TryParse(g, out guid) && !found.Contains(guid)) found.Add(guid);
                            }
                        }
                    }
            }
        }
        catch { }
        return found;
    }

    static int reports;
    /** This round, the adapter was there but Windows said another program has it (InUse). */
    static volatile bool adapterBusy;

    /** Read it through the WinUSB driver (Zadig's, for Dolphin). True if it was read for a while. */
    static bool ReadWinUsb(ref string why)
    {
        foreach (Guid guid in WinUsbGuids())
            foreach (string path in Paths(guid))
            {
                SafeFileHandle file = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (file.IsInvalid)
                {
                    if (InUse(Marshal.GetLastWin32Error())) adapterBusy = true;
                    why = "The adapter is plugged in, but another program is using it (Steam, Dolphin, Slippi?). Close that program; this keeps trying.";
                    continue;
                }
                IntPtr usb;
                if (!WinUsb_Initialize(file, out usb))
                {
                    why = "The adapter is plugged in but didn't open (Windows error " + Marshal.GetLastWin32Error() + ").";
                    file.Dispose();
                    continue;
                }
                try
                {
                    uint done, timeout = 1000;
                    WinUsb_SetPipePolicy(usb, 0x81, 3, 4, ref timeout);
                    WinUsb_SetPipePolicy(usb, 0x02, 3, 4, ref timeout);
                    if (!WinUsb_WritePipe(usb, 0x02, new byte[] { 0x13 }, 1, out done, IntPtr.Zero))
                    {
                        why = "The adapter didn't take the start message (Windows error " + Marshal.GetLastWin32Error() + ").";
                        continue;
                    }
                    Unblocked("adapter");
                    Say(true, "GameCube adapter connected. Go and play!");
                    byte[] buf = new byte[64];
                    int quiet = 0;
                    // (Each read waits a second at most, so "no page listens any more" is seen soon.)
                    while (Wanted())
                    {
                        if (WinUsb_ReadPipe(usb, 0x81, buf, 37, out done, IntPtr.Zero))
                        {
                            quiet = 0;
                            if (done >= 37 && buf[0] == 0x21) { reports++; Broadcast(0x82, buf, 37); }
                        }
                        else
                        {
                            // (121: a second went by with nothing, which can happen; anything else: unplugged.)
                            int err = Marshal.GetLastWin32Error();
                            if (err != 121 || ++quiet > 3) break;
                        }
                    }
                    Say(false, Wanted() ? "The adapter was unplugged, or stopped answering. Waiting for it..." : "");
                    return true;
                }
                finally
                {
                    WinUsb_Free(usb);
                    file.Dispose();
                }
            }
        return false;
    }

    static int hidReaders;

    /** Read it through Windows' own driver (an adapter nothing was ever installed for). */
    static bool ReadHid(ref string why)
    {
        List<string> paths = Paths(HID_GUID);
        if (paths.Count == 0) return false;
        hidReaders = 0;
        int opened = 0;
        foreach (string path in paths)
        {
            SafeFileHandle file = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (file.IsInvalid)
            {
                if (InUse(Marshal.GetLastWin32Error())) adapterBusy = true;
                why = "The adapter is plugged in, but another program is using it (Steam?). Close that program; this keeps trying.";
                continue;
            }
            int inLen = 37, outLen = 0;
            IntPtr pre;
            if (HidD_GetPreparsedData(file, out pre))
            {
                HidCaps caps;
                HidP_GetCaps(pre, out caps);
                HidD_FreePreparsedData(pre);
                inLen = caps.InputLen;
                outLen = caps.OutputLen;
            }
            uint done;
            // (Ask it to start sending: the message is 0x13, padded to the length this door takes.)
            if (outLen > 0)
            {
                byte[] start = new byte[outLen];
                start[0] = 0x13;
                WriteFile(file, start, (uint)outLen, out done, IntPtr.Zero);
            }
            if (inLen < 37) { file.Dispose(); continue; }
            opened++;
            Interlocked.Increment(ref hidReaders);
            SafeFileHandle mine = file;
            int len = inLen;
            Hold(mine);
            Thread t = new Thread(delegate()
            {
                byte[] buf = new byte[len];
                uint got;
                while (Wanted() && ReadFile(mine, buf, (uint)len, out got, IntPtr.Zero))
                    if (got >= 37 && buf[0] == 0x21) { reports++; Broadcast(0x82, buf, 37); }
                LetGo(mine);
                mine.Dispose();
                Interlocked.Decrement(ref hidReaders);
            });
            t.IsBackground = true;
            t.Start();
        }
        if (opened == 0)
        {
            if (why == "") why = "The adapter is plugged in, but Windows shows nothing to read from it.";
            return false;
        }
        Say(true, "GameCube adapter connected. Go and play!");
        int before = reports, waited = 0;
        while (Thread.VolatileRead(ref hidReaders) > 0)
        {
            Thread.Sleep(500);
            if (reports == before && ++waited == 6)
            {
                // (Silent while Steam runs: most likely Steam has it.)
                Blocked("adapter", "GameCube adapter");
                Say(true, "The adapter is open but silent. Unplug it and plug it back in (the black plug); if it stays silent, tell the site's owner.");
            }
            if (reports != before && waited >= 6)
            {
                waited = 0;
                Unblocked("adapter");
            }
        }
        Unblocked("adapter");
        Say(false, Wanted() ? "The adapter was unplugged. Waiting for it..." : "");
        return true;
    }

    // ---- Switch and Switch 2 Pro Controllers, by cable. ----
    // Each is sent to the page as [0x5C, its number 0-3, the report as it came (its number first)].
    // The messages are the same ones the page sends itself in browsers that can reach the controller.

    static readonly byte[][] HELLO = new byte[][] {
        new byte[] { 0x80, 0x02 },
        new byte[] { 0x80, 0x03 },
        new byte[] { 0x80, 0x02 },
        new byte[] { 0x80, 0x04 },
        new byte[] { 0x01, 0x00, 0x00, 0x01, 0x40, 0x40, 0x00, 0x01, 0x40, 0x40, 0x03, 0x30 },
    };
    static readonly byte[][] WAKE = new byte[][] {
        new byte[] { 0x07, 0x91, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00 },
        new byte[] { 0x0c, 0x91, 0x00, 0x02, 0x00, 0x04, 0x00, 0x00, 0x27, 0x00, 0x00, 0x00 },
        new byte[] { 0x11, 0x91, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00 },
        new byte[] { 0x0a, 0x91, 0x00, 0x08, 0x00, 0x14, 0x00, 0x00, 0x01, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0x35, 0x00, 0x46, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 },
        new byte[] { 0x0c, 0x91, 0x00, 0x04, 0x00, 0x04, 0x00, 0x00, 0x27, 0x00, 0x00, 0x00 },
        new byte[] { 0x01, 0x91, 0x00, 0x0c, 0x00, 0x00, 0x00, 0x00 },
        new byte[] { 0x01, 0x91, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00 },
        new byte[] { 0x08, 0x91, 0x00, 0x02, 0x00, 0x04, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00 },
        new byte[] { 0x03, 0x91, 0x00, 0x0a, 0x00, 0x04, 0x00, 0x00, 0x09, 0x00, 0x00, 0x00 },
        new byte[] { 0x03, 0x91, 0x00, 0x0d, 0x00, 0x08, 0x00, 0x00, 0x01, 0x00, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff },
        new byte[] { 0x09, 0x91, 0x00, 0x07, 0x00, 0x08, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 },
    };

    /** Controllers being read: their HID door's path, and their number (0-3). */
    static readonly Dictionary<string, int> switches = new Dictionary<string, int>();

    /** A controller that can't be read (yet): said to the page while it lasts. */
    static void Tell(string path, string line)
    {
        SwitchSay(path, line);
    }

    /**
     * Wake a Switch 2 Pro Controller through its second USB door (interface 1; Windows gives it the
     * WinUSB driver). The door is kept open (usb, file) until the controller is let go of. "" if
     * woken, else why not.
     */
    static string WakeSwitch2(out IntPtr usb, out SafeFileHandle file)
    {
        usb = IntPtr.Zero;
        file = null;
        string why = "Windows shows no door to wake it through (its second USB part has no WinUSB driver). Unplug it and plug it back in; if this stays, tell the site's owner.";
        foreach (Guid guid in WinUsbGuids("VID_057E&PID_2069&MI_01"))
            foreach (string path in Paths(guid, "vid_057e&pid_2069&mi_01"))
            {
                SafeFileHandle f = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (f.IsInvalid)
                {
                    // (Only "in use" counts as another program's doing: ReadSwitch tells Steam's from it.)
                    int err = Marshal.GetLastWin32Error();
                    if (InUse(err)) why = "Another program is using it (Steam?). Close that program; this keeps trying.";
                    else why = "It didn't open (Windows error " + err + ").";
                    continue;
                }
                IntPtr u;
                if (!WinUsb_Initialize(f, out u))
                {
                    why = "It didn't open (Windows error " + Marshal.GetLastWin32Error() + ").";
                    f.Dispose();
                    continue;
                }
                byte outPipe = 0, inPipe = 0;
                UsbInterface face;
                if (WinUsb_QueryInterfaceSettings(u, 0, out face))
                    for (byte i = 0; i < face.Endpoints; i++)
                    {
                        UsbPipe pipe;
                        if (!WinUsb_QueryPipe(u, 0, i, out pipe) || pipe.Kind != 2) continue;
                        if ((pipe.Id & 0x80) != 0) inPipe = pipe.Id;
                        else outPipe = pipe.Id;
                    }
                bool ok = outPipe != 0;
                if (!ok) why = "Its USB door takes no messages.";
                uint done, timeout = 200;
                WinUsb_SetPipePolicy(u, outPipe, 3, 4, ref timeout);
                if (inPipe != 0) WinUsb_SetPipePolicy(u, inPipe, 3, 4, ref timeout);
                byte[] reply = new byte[64];
                if (ok)
                    foreach (byte[] m in WAKE)
                    {
                        if (!WinUsb_WritePipe(u, outPipe, m, (uint)m.Length, out done, IntPtr.Zero))
                        {
                            why = "It didn't take the wake-up messages (Windows error " + Marshal.GetLastWin32Error() + ").";
                            ok = false;
                            break;
                        }
                        // (Each is answered; read it and drop it, without waiting long.)
                        if (inPipe != 0) WinUsb_ReadPipe(u, inPipe, reply, 64, out done, IntPtr.Zero);
                    }
                if (ok)
                {
                    usb = u;
                    file = f;
                    return "";
                }
                WinUsb_Free(u);
                f.Dispose();
            }
        return why;
    }

    /** Greet (or wake) one controller and pass its reports on until it is unplugged, or no page listens. */
    static void ReadSwitch(string path, bool two, int slot)
    {
        string name = two ? "Switch 2 Pro Controller" : "Switch Pro Controller";
        IntPtr usb = IntPtr.Zero;
        SafeFileHandle door = null;
        SafeFileHandle file = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (file.IsInvalid)
        {
            if (InUse(Marshal.GetLastWin32Error())) Blocked(path, name);
            Tell(path, name + " plugged in, but another program is using it (Steam?). Close that program; this keeps trying.");
            return;
        }
        Hold(file);
        try
        {
            int inLen = 64, outLen = 64;
            IntPtr pre;
            if (HidD_GetPreparsedData(file, out pre))
            {
                HidCaps caps;
                HidP_GetCaps(pre, out caps);
                HidD_FreePreparsedData(pre);
                if (caps.InputLen > 0) inLen = caps.InputLen;
                if (caps.OutputLen > 0) outLen = caps.OutputLen;
            }
            if (inLen < 12) return;
            uint done;
            if (two)
            {
                string why = WakeSwitch2(out usb, out door);
                if (why != "")
                {
                    if (why.StartsWith("Another program")) Blocked(path, name);
                    Tell(path, name + " plugged in, but it couldn't be woken: " + why);
                    return;
                }
            }
            else
                foreach (byte[] m in HELLO)
                {
                    byte[] o = new byte[outLen];
                    Buffer.BlockCopy(m, 0, o, 0, Math.Min(m.Length, outLen));
                    WriteFile(file, o, (uint)outLen, out done, IntPtr.Zero);
                    Thread.Sleep(50);
                }
            string reading = name + " connected (by cable): reading it as Switch controller " + (slot + 1) + ".";
            SwitchSay(path, (two ? "Woke the " : "Greeted the ") + name + "; waiting for it to answer...");
            // (Woken or greeted, yet nothing comes: say so after three seconds, until something does.)
            int[] seen = new int[] { 0 };
            Thread quiet = new Thread(delegate()
            {
                Thread.Sleep(3000);
                if (Thread.VolatileRead(ref seen[0]) == 0 && Wanted())
                {
                    // (Silent while Steam runs: most likely Steam's own greeting won. SteamCheck)
                    Blocked(path, name);
                    if (Thread.VolatileRead(ref seen[0]) != 0) Unblocked(path);
                    else SwitchSay(path, name + " is plugged in and was " + (two ? "woken" : "greeted") + ", but sends nothing. Unplug it and plug it back in; if it stays silent, tell the site's owner.");
                }
            });
            quiet.IsBackground = true;
            quiet.Start();
            byte[] buf = new byte[inLen];
            byte[] msg = new byte[inLen + 2];
            msg[0] = 0x5C;
            msg[1] = (byte)slot;
            uint got;
            while (Wanted() && ReadFile(file, buf, (uint)inLen, out got, IntPtr.Zero))
            {
                if (got < 12 || (buf[0] != 0x30 && buf[0] != 0x09)) continue;
                if (seen[0] == 0)
                {
                    Thread.VolatileWrite(ref seen[0], 1);
                    Unblocked(path);
                    SwitchSay(path, reading);
                }
                Buffer.BlockCopy(buf, 0, msg, 2, (int)got);
                Broadcast(0x82, msg, (int)got + 2);
            }
            Thread.VolatileWrite(ref seen[0], 2);
            SwitchSay(path, null);
            if (Wanted()) Log(name + " " + (slot + 1) + " was unplugged.");
        }
        finally
        {
            LetGo(file);
            if (usb != IntPtr.Zero) WinUsb_Free(usb);
            if (door != null) door.Dispose();
            file.Dispose();
        }
    }

    /** What is plugged in, whether or not it is being read (looked up every two seconds; nothing is opened for it). */
    public static volatile bool adapterThere;
    public static volatile int switchesThere;

    /** Look for Switch controllers by cable every two seconds; each found is read by its own thread. */
    static void WatchSwitches()
    {
        while (true)
        {
            try
            {
                List<string> there = Paths(HID_GUID, SWITCH1);
                there.AddRange(Paths(HID_GUID, SWITCH2));
                switchesThere = there.Count;
                bool gc = Paths(HID_GUID).Count > 0;
                if (!gc)
                    foreach (Guid guid in WinUsbGuids())
                        if (Paths(guid).Count > 0) gc = true;
                adapterThere = gc;
                bool wanted = Wanted();
                // (A controller pulled out while it couldn't be read, or no page listening: its line goes.)
                List<string> gone = new List<string>();
                lock (switchLines)
                    foreach (string k in switchLines.Keys)
                        if (!wanted || !there.Contains(k)) gone.Add(k);
                foreach (string k in gone) SwitchSay(k, null);
                if (wanted)
                    foreach (bool two in new bool[] { false, true })
                        foreach (string path in Paths(HID_GUID, two ? SWITCH2 : SWITCH1))
                        {
                            int slot = 0;
                            lock (switches)
                            {
                                if (switches.ContainsKey(path)) continue;
                                while (switches.ContainsValue(slot)) slot++;
                                if (slot > 3) continue;
                                switches[path] = slot;
                            }
                            string p = path;
                            bool t2 = two;
                            int n = slot;
                            Thread t = new Thread(delegate()
                            {
                                try { ReadSwitch(p, t2, n); }
                                catch (Exception e) { Tell(p, "Something went wrong reading a Switch controller: " + e.Message); }
                                // (Let a moment pass before the same door is tried again.)
                                Thread.Sleep(Wanted() ? 3000 : 500);
                                lock (switches) switches.Remove(p);
                            });
                            t.IsBackground = true;
                            t.Start();
                        }
            }
            catch { }
            Thread.Sleep(2000);
        }
    }

    /** The adapter: tried once a second while a page listens; left alone the rest of the time. */
    static void WatchAdapter()
    {
        while (true)
        {
            if (!Wanted())
            {
                Unblocked("adapter");
                Say(false, "");
                Thread.Sleep(300);
                continue;
            }
            string why = "";
            bool read = false;
            adapterBusy = false;
            try
            {
                read = ReadWinUsb(ref why) || ReadHid(ref why);
            }
            catch (Exception e)
            {
                why = "Something went wrong reading the adapter: " + e.Message;
            }
            // (Plugged in but another program has it: Steam's doing, if Steam runs. SteamCheck)
            if (!read && adapterBusy) Blocked("adapter", "GameCube adapter");
            else if (!read) Unblocked("adapter");
            if (!read) Say(false, why != "" ? why : "No GameCube adapter found. Plug in its black USB plug; this keeps looking.");
            Thread.Sleep(1000);
        }
    }

    static Thread Background(ThreadStart what)
    {
        Thread t = new Thread(what);
        t.IsBackground = true;
        t.Start();
        return t;
    }

    /** Open the page's door and start watching. False: the door is taken (another helper is running). */
    public static bool Start()
    {
        TcpListener listener = new TcpListener(IPAddress.Loopback, PORT);
        try
        {
            listener.Start();
        }
        catch (SocketException)
        {
            return false;
        }
        Log("Leafre Controllers " + VERSION + " started.");
        Background(delegate() { Serve(listener); });
        // (Steam first, so a controller it holds is said to be its doing from the very first try.)
        steamOn = SteamRunning();
        if (steamOn) Log("Steam is running. If it holds a controller, this says so (and the page does too).");
        Background(WatchSteam);
        Background(IdleWatch);
        Background(WatchSwitches);
        Background(WatchAdapter);
        return true;
    }

    // ---- For the window. ----

    /** One line of the window: its heading, what it says, and its light (0 grey, 1 green, 2 amber, 3 blue). */
    public struct Row
    {
        public string Title, Text;
        public int Light;
        public Row(string title, string text, int light) { Title = title; Text = text; Light = light; }
    }

    public static Row[] Rows()
    {
        int pages = Listening();
        bool wanted = Wanted();
        bool adapter;
        string note;
        lock (clients)
        {
            adapter = lastAdapter;
            note = lastNote;
        }
        List<string> sw = new List<string>();
        lock (switchLines) sw.AddRange(switchLines.Values);
        Row browser = pages > 0
            ? new Row("Battle Square", "Connected to Battle Square in your browser.", 1)
            : new Row("Battle Square", "Open Battle Square in your browser. It finds this app by itself.", 0);
        Row gc;
        if (!wanted) gc = adapterThere ? new Row("GameCube adapter", "Plugged in. Ready for when Battle Square is open.", 3) : new Row("GameCube adapter", "Not plugged in.", 0);
        else if (adapter) gc = new Row("GameCube adapter", note, note.StartsWith("GameCube adapter connected") ? 1 : 2);
        else gc = new Row("GameCube adapter", adapterThere ? note : "Not plugged in. Plug in its black USB plug; this keeps looking.", adapterThere ? 2 : 0);
        Row pro;
        if (!wanted) pro = switchesThere > 0 ? new Row("Switch controllers", "Plugged in. Ready for when Battle Square is open.", 3) : new Row("Switch controllers", "None plugged in by cable.", 0);
        else if (sw.Count == 0) pro = new Row("Switch controllers", "None plugged in by cable. (Over Bluetooth they need no app.)", 0);
        else
        {
            bool good = true;
            foreach (string line in sw)
                if (line.IndexOf("reading it as") < 0) good = false;
            pro = new Row("Switch controllers", string.Join("\n", sw.ToArray()), good ? 1 : 2);
        }
        return new Row[] { browser, gc, pro };
    }

    public static string Steam()
    {
        return steamLine;
    }

    /** Made-up lines, for a picture of the window (--picture ... demo). */
    public static void Demo()
    {
        lastAdapter = true;
        lastNote = "GameCube adapter connected. Go and play!";
        adapterThere = true;
        goneAt = clock.ElapsedMilliseconds + 100000;
        switchLines["a"] = "Switch Pro Controller plugged in, but another program is using it (Steam?). Close that program; this keeps trying.";
        steamLine = "Steam is running and seems to be holding your Switch Pro Controller, so it can't be read for Battle Square. Quit Steam (right-click its icon by the clock, then Exit), or in Steam open Settings > Controller and turn off Steam Input for Switch and GameCube controllers. Then unplug the controller and plug it back in.";
        site = "https://qa.leafre.gg";
    }
}

/** The few things kept on the computer, all under this Windows account (HKCU). */
public static class Settings
{
    const string OWN = "Software\\Leafre\\Controllers";
    const string RUN = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
    const string RUN_NAME = "LeafreControllers";
    public const string LINK = "leafre-controllers";

    static string Exe()
    {
        return Application.ExecutablePath;
    }

    public static void SaveSite(string origin)
    {
        if (LeafreGc.TEST) return;
        try
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(OWN)) k.SetValue("Site", origin);
        }
        catch { }
    }

    public static string LoadSite()
    {
        if (LeafreGc.TEST) return "";
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(OWN))
            {
                string s = k == null ? null : k.GetValue("Site") as string;
                return s != null && LeafreGc.OriginAllowed(s) ? s : "";
            }
        }
        catch { return ""; }
    }

    /** Whether the "still running by the clock" note was shown once already. */
    public static bool ToldTray()
    {
        if (LeafreGc.TEST) return true;
        try
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(OWN))
            {
                if (k.GetValue("ToldTray") != null) return true;
                k.SetValue("ToldTray", 1);
                return false;
            }
        }
        catch { return true; }
    }

    /** The link kind the page's "Start it" button opens: leafre-controllers: starts this file. */
    public static void RegisterLink()
    {
        if (LeafreGc.TEST) return;
        try
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey("Software\\Classes\\" + LINK))
            {
                k.SetValue("", "URL:Leafre Controllers");
                k.SetValue("URL Protocol", "");
                using (RegistryKey icon = k.CreateSubKey("DefaultIcon")) icon.SetValue("", "\"" + Exe() + "\",0");
                using (RegistryKey c = k.CreateSubKey("shell\\open\\command")) c.SetValue("", "\"" + Exe() + "\" \"%1\"");
            }
        }
        catch { }
    }

    public static bool StartsWithWindows()
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RUN)) return k != null && k.GetValue(RUN_NAME) != null;
        }
        catch { return false; }
    }

    public static void StartWithWindows(bool on)
    {
        if (LeafreGc.TEST) return;
        try
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RUN))
            {
                if (on) k.SetValue(RUN_NAME, "\"" + Exe() + "\" --background");
                else k.DeleteValue(RUN_NAME, false);
            }
        }
        catch { }
    }

    /** The file was moved since it was ticked: point Windows at where it is now. */
    public static void Refresh()
    {
        RegisterLink();
        if (!LeafreGc.TEST && StartsWithWindows()) StartWithWindows(true);
    }

    /** Take away everything this app wrote. */
    public static void RemoveAll()
    {
        if (LeafreGc.TEST) return;
        try { StartWithWindows(false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree("Software\\Classes\\" + LINK, false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(OWN, false); } catch { }
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey("Software\\Leafre", true))
                if (k != null && k.SubKeyCount == 0 && k.ValueCount == 0) Registry.CurrentUser.DeleteSubKeyTree("Software\\Leafre", false);
        }
        catch { }
    }
}

/** What happened so far, for whoever is asked "what does it say?". */
public class DetailsForm : Form
{
    readonly TextBox box = new TextBox();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    string shown = null;

    public DetailsForm(Icon icon)
    {
        Text = "Leafre Controllers: details";
        Icon = icon;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(620, 360);
        box.Multiline = true;
        box.ReadOnly = true;
        box.ScrollBars = ScrollBars.Vertical;
        box.Dock = DockStyle.Fill;
        box.Font = new Font("Consolas", 9f);
        box.BackColor = Color.White;
        Controls.Add(box);
        timer.Interval = 700;
        timer.Tick += delegate { Fill(); };
        timer.Start();
        Fill();
    }

    void Fill()
    {
        string now = LeafreGc.LogText();
        if (now == shown) return;
        shown = now;
        box.Text = now;
        box.SelectionStart = box.TextLength;
        box.ScrollToCaret();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        timer.Stop();
        base.OnFormClosed(e);
    }
}

public class MainForm : Form
{
    static readonly Color PAPER = Color.FromArgb(0xfa, 0xf7, 0xf2);
    static readonly Color INK = Color.FromArgb(0x2b, 0x2a, 0x28);
    static readonly Color SOFT = Color.FromArgb(0x6b, 0x66, 0x5f);
    static readonly Color ORANGE = Color.FromArgb(0xe8, 0x59, 0x0c);
    static readonly Color[] LIGHTS = new Color[] { Color.FromArgb(0xb8, 0xb2, 0xa8), Color.FromArgb(0x2f, 0x9e, 0x44), Color.FromArgb(0xf0, 0x8c, 0x00), Color.FromArgb(0x1f, 0x6f, 0xb5) };
    const int WIDTH = 440;

    readonly float k;
    readonly Font fTitle = new Font("Segoe UI", 15f, FontStyle.Bold);
    readonly Font fSub = new Font("Segoe UI", 9f);
    readonly Font fRow = new Font("Segoe UI", 10f, FontStyle.Bold);
    readonly Font fText = new Font("Segoe UI", 9f);
    readonly Font fSmall = new Font("Segoe UI", 8f);
    readonly Image logo;
    readonly Icon appIcon;
    readonly CheckBox auto = new CheckBox();
    readonly Button openBtn = new Button();
    readonly Button hideBtn = new Button();
    readonly Button quitBtn = new Button();
    readonly LinkLabel details = new LinkLabel();
    readonly LinkLabel remove = new LinkLabel();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly MenuItem autoItem;
    string shown = "";
    bool hideFirst;
    bool quitting;
    int footerTop;

    int S(int n)
    {
        return (int)Math.Round(n * k);
    }

    public MainForm(bool startHidden, bool picture)
    {
        hideFirst = startHidden;
        using (Graphics g = CreateGraphics()) k = g.DpiX / 96f;
        Assembly me = Assembly.GetExecutingAssembly();
        logo = Image.FromStream(me.GetManifestResourceStream("logo.png"));
        appIcon = new Icon(me.GetManifestResourceStream("icon.ico"), 32, 32);
        Text = "Leafre Controllers";
        Icon = appIcon;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = PAPER;
        ForeColor = INK;
        DoubleBuffered = true;
        Font = fText;

        auto.Text = "Start with Windows";
        auto.AutoSize = true;
        auto.Checked = Settings.StartsWithWindows();
        auto.CheckedChanged += delegate { Settings.StartWithWindows(auto.Checked); autoItem.Checked = auto.Checked; };
        openBtn.Text = "Open Battle Square";
        openBtn.Click += delegate { OpenSite(); };
        hideBtn.Text = "Hide";
        hideBtn.Click += delegate { HideToTray(); };
        quitBtn.Text = "Quit";
        quitBtn.Click += delegate { Quit(); };
        foreach (Button b in new Button[] { openBtn, hideBtn, quitBtn })
        {
            b.FlatStyle = FlatStyle.System;
            b.Font = fText;
        }
        details.Text = "Details";
        details.AutoSize = true;
        details.LinkColor = SOFT;
        details.Font = fSmall;
        details.LinkClicked += delegate { using (DetailsForm d = new DetailsForm(appIcon)) d.ShowDialog(this); };
        remove.Text = "Remove from this computer";
        remove.AutoSize = true;
        remove.LinkColor = SOFT;
        remove.Font = fSmall;
        remove.LinkClicked += delegate { RemoveMe(); };
        Controls.AddRange(new Control[] { auto, openBtn, hideBtn, quitBtn, details, remove });

        autoItem = new MenuItem("Start with Windows", delegate { auto.Checked = !auto.Checked; });
        autoItem.Checked = auto.Checked;
        if (!picture)
        {
            tray.Icon = new Icon(me.GetManifestResourceStream("icon.ico"), SystemInformation.SmallIconSize);
            tray.Text = "Leafre Controllers";
            tray.ContextMenu = new ContextMenu(new MenuItem[] {
                new MenuItem("Open Leafre Controllers", delegate { ShowMe(); }),
                new MenuItem("Open Battle Square", delegate { OpenSite(); }),
                autoItem,
                new MenuItem("-"),
                new MenuItem("Quit", delegate { Quit(); }),
            });
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowMe(); };
            tray.Visible = true;
            timer.Interval = 400;
            timer.Tick += delegate { Look(); };
            timer.Start();
        }
        Look();
    }

    /** What the window shows now; laid out and drawn again only when it changes. */
    void Look()
    {
        StringBuilder key = new StringBuilder();
        foreach (LeafreGc.Row r in LeafreGc.Rows()) key.Append(r.Title).Append('|').Append(r.Text).Append('|').Append(r.Light).Append('\n');
        key.Append(LeafreGc.Steam()).Append('\n').Append(LeafreGc.site);
        string now = key.ToString();
        if (now == shown) return;
        shown = now;
        using (Graphics g = CreateGraphics()) Arrange(Draw(g, false));
        Invalidate();
        int pages = LeafreGc.Listening();
        string tip = pages > 0 ? "Leafre Controllers: connected to Battle Square" : "Leafre Controllers: waiting for Battle Square";
        if (LeafreGc.Steam() != "") tip = "Leafre Controllers: Steam is holding a controller";
        if (tray.Text != tip) tray.Text = tip;
    }

    /** Put the buttons under the lines (which end at `y`) and size the window to fit. */
    void Arrange(int y)
    {
        footerTop = y;
        int pad = S(20);
        auto.Location = new Point(pad, y + S(14));
        y = auto.Bottom + S(38);
        bool site = LeafreGc.site != "";
        openBtn.Visible = site;
        int h = S(30);
        openBtn.SetBounds(pad, y, S(150), h);
        quitBtn.SetBounds(S(WIDTH) - pad - S(80), y, S(80), h);
        hideBtn.SetBounds(quitBtn.Left - S(8) - S(80), y, S(80), h);
        y += h + S(14);
        details.Location = new Point(pad, y);
        remove.Location = new Point(S(WIDTH) - pad - remove.PreferredWidth, y);
        y += details.PreferredHeight + S(12);
        ClientSize = new Size(S(WIDTH), y);
    }

    /** The header and the lines; returns where they end. (`paint` false: only measured.) */
    int Draw(Graphics g, bool paint)
    {
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int w = S(WIDTH), head = S(92), pad = S(20);
        if (paint)
        {
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(0, 0, w, head), Color.FromArgb(0x2e, 0x3a, 0x52), Color.FromArgb(0x47, 0x5a, 0x7d), 0f))
                g.FillRectangle(b, 0, 0, w, head);
            using (SolidBrush b = new SolidBrush(ORANGE)) g.FillRectangle(b, 0, head, w, S(3));
            int lh = S(68), lw = lh * logo.Width / logo.Height;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(logo, new Rectangle(pad, (head - lh) / 2, lw, lh));
            using (SolidBrush white = new SolidBrush(Color.White))
            using (SolidBrush pale = new SolidBrush(Color.FromArgb(0xd5, 0xdd, 0xec)))
            {
                int tx = pad + lw + S(14);
                g.DrawString("Leafre Controllers", fTitle, white, tx, S(20));
                g.DrawString("GameCube and Switch controllers for Battle Square", fSub, pale, tx + S(2), S(52));
            }
        }
        int y = head + S(3) + S(16);
        int textX = pad + S(24), textW = w - textX - pad;
        using (SolidBrush ink = new SolidBrush(INK))
        using (SolidBrush soft = new SolidBrush(SOFT))
        {
            foreach (LeafreGc.Row r in LeafreGc.Rows())
            {
                int th = (int)Math.Ceiling(g.MeasureString(r.Text, fText, textW).Height);
                if (paint)
                {
                    using (SolidBrush light = new SolidBrush(LIGHTS[r.Light])) g.FillEllipse(light, pad, y + S(5), S(12), S(12));
                    g.DrawString(r.Title, fRow, ink, textX - S(2), y);
                    g.DrawString(r.Text, fText, soft, new RectangleF(textX, y + S(21), textW, th + 2));
                }
                y += S(21) + th + S(12);
            }
            string steam = LeafreGc.Steam();
            if (steam != "")
            {
                int bw = w - 2 * pad, inner = bw - S(24);
                int th = (int)Math.Ceiling(g.MeasureString(steam, fText, inner).Height);
                int bh = S(32) + th + S(10);
                if (paint)
                {
                    Rectangle box = new Rectangle(pad, y, bw, bh);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(0xff, 0xf3, 0xd0))) g.FillRectangle(b, box);
                    using (Pen p = new Pen(Color.FromArgb(0xe0, 0xa8, 0x30))) g.DrawRectangle(p, box);
                    g.DrawString("A controller is blocked", fRow, ink, pad + S(10), y + S(8));
                    g.DrawString(steam, fText, ink, new RectangleF(pad + S(12), y + S(30), inner, th + 2));
                }
                y += bh + S(12);
            }
            if (paint)
            {
                using (Pen p = new Pen(Color.FromArgb(0xe4, 0xdd, 0xd1))) g.DrawLine(p, pad, footerTop, w - pad, footerTop);
                g.DrawString("It then sits by the clock. It only reads controllers while Battle Square is open.", fSmall, soft, new RectangleF(pad + S(16), auto.Bottom + S(3), w - 2 * pad - S(16), S(30)));
            }
        }
        return y;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Draw(e.Graphics, true);
    }

    protected override void SetVisibleCore(bool value)
    {
        // (Started by the page or with Windows: only the icon by the clock, no window.)
        if (hideFirst)
        {
            hideFirst = false;
            if (!IsHandleCreated) CreateHandle();
            value = false;
        }
        base.SetVisibleCore(value);
    }

    public void ShowMe()
    {
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    /** A short note by the clock. */
    public void Note(string title, string text)
    {
        try { tray.ShowBalloonTip(4000, title, text, ToolTipIcon.None); } catch { }
    }

    void HideToTray()
    {
        Hide();
        if (!Settings.ToldTray()) Note("Leafre Controllers is still running", "It sits here by the clock. Click the egg to open it; right-click it to quit.");
    }

    void Quit()
    {
        quitting = true;
        tray.Visible = false;
        Application.Exit();
    }

    void OpenSite()
    {
        string s = LeafreGc.site;
        if (s == "" || !LeafreGc.OriginAllowed(s)) return;
        try { Process.Start(s + "/fighter"); } catch { }
    }

    void RemoveMe()
    {
        DialogResult r = MessageBox.Show(this,
            "This stops Leafre Controllers and takes away what it set up on this computer: starting with Windows, and the page's \"Start it\" button.\n\nNothing else was ever installed. Afterwards you can delete the file LeafreControllers.exe yourself.\n\nRemove it?",
            "Leafre Controllers", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
        if (r != DialogResult.OK) return;
        Settings.RemoveAll();
        Quit();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // (The window's X only hides it: closing it by accident would stop the controllers mid-match.)
        if (!quitting && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }
        tray.Visible = false;
        base.OnFormClosing(e);
    }

    /** A picture of the window, for looking at it without opening it (--picture file.png [demo]). */
    public void Picture(string path)
    {
        if (!IsHandleCreated) CreateHandle();
        using (Graphics g = CreateGraphics()) Arrange(Draw(g, false));
        using (Bitmap b = new Bitmap(ClientSize.Width, ClientSize.Height))
        {
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(PAPER);
                Draw(g, true);
            }
            foreach (Control c in Controls)
                if (c != openBtn || LeafreGc.site != "") c.DrawToBitmap(b, c.Bounds);
            b.Save(path, ImageFormat.Png);
        }
    }
}

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        bool background = false, fromPage = false, demo = false;
        string picture = null;
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (a == "--background") background = true;
            // (The page's "Start it" link: whatever follows the link kind is never read.)
            else if (a.StartsWith(Settings.LINK + ":", StringComparison.OrdinalIgnoreCase)) fromPage = true;
            else if (a == "--picture" && i + 1 < args.Length) picture = args[++i];
            else if (a == "demo") demo = true;
        }
        int port;
        if (int.TryParse(Environment.GetEnvironmentVariable("LEAFRE_CONTROLLERS_PORT"), out port) && port > 1024 && port < 65536)
        {
            LeafreGc.PORT = port;
            LeafreGc.TEST = true;
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (picture != null)
        {
            LeafreGc.TEST = true;
            if (demo) LeafreGc.Demo();
            using (MainForm f = new MainForm(true, true)) f.Picture(picture);
            return 0;
        }
        bool mine;
        using (Mutex one = new Mutex(true, "LeafreControllers-" + LeafreGc.PORT, out mine))
        using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, "LeafreControllersShow-" + LeafreGc.PORT))
        {
            if (!mine)
            {
                // (Already running: opened by hand again, its window comes forward.)
                if (!background && !fromPage) show.Set();
                return 0;
            }
            if (!LeafreGc.Start())
            {
                if (!background)
                    MessageBox.Show("Something else is already using the controllers' connection (port " + LeafreGc.PORT + ").\n\nIf the older helper is open (a black window called \"Leafre GameCube helper\"), close it, then open Leafre Controllers again.",
                        "Leafre Controllers", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 1;
            }
            Settings.Refresh();
            LeafreGc.site = Settings.LoadSite();
            MainForm form = new MainForm(background || fromPage, false);
            Thread waker = new Thread(delegate()
            {
                while (true)
                {
                    show.WaitOne();
                    try { form.BeginInvoke(new MethodInvoker(form.ShowMe)); } catch { }
                }
            });
            waker.IsBackground = true;
            waker.Start();
            if (fromPage) form.Note("Leafre Controllers started", "It reads your controllers for Battle Square. It sits here by the clock.");
            Application.Run(form);
            GC.KeepAlive(one);
        }
        return 0;
    }
}
