<#
.SYNOPSIS
    Inspects and drives a running Git Extensions window, for verifying UI changes in the real app.

.DESCRIPTION
    Uses plain Win32 only. UI Automation is deliberately avoided: walking or searching the main window
    makes WinForms build accessibility objects for every revision grid row, which hangs the app.

    - List:       WinForms control names (the same `WM_GETCONTROLNAME` message test tools use) with
                  screen bounds in physical pixels, visibility and window class. Unnamed controls,
                  e.g. SplitterPanel, have an empty name and match '^$'.
    - Click:      posts mouse messages to the window under a screen point; the user's cursor does not move.
    - Screenshot: captures the main window, optionally cropped to a screen region.

    All coordinates are physical screen pixels: the script makes itself per-monitor DPI aware.

.EXAMPLE
    .\eng\Inspect-RunningApp.ps1 -List 'DiffFiles|FileStatusListView|LeftSplitContainer'

.EXAMPLE
    .\eng\Inspect-RunningApp.ps1 -Click '782,1394' -WaitMs 3000 -Screenshot "$env:TEMP\ge.png" -Region '540,1380,1500,700'
#>
param(
    # Defaults to the newest GitExtensions process started from this repository's artifacts folder.
    [int]$ProcessId = 0,

    # Regex matched against the control names to list.
    [string]$List = '',

    # "x,y" in physical screen pixels.
    [string]$Click = '',
    [switch]$DoubleClick,

    # Delay after the click, before listing or capturing.
    [int]$WaitMs = 0,

    [string]$Screenshot = '',

    # Optional "x,y,width,height" in physical screen pixels to crop the screenshot to.
    [string]$Region = ''
)

$ErrorActionPreference = 'Stop'

Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

public static class GeProbe
{
    private delegate bool EnumProc(IntPtr h, IntPtr l);

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr l);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc callback, IntPtr l);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string s);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr h, ref POINT p);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern IntPtr VirtualAllocEx(IntPtr p, IntPtr a, IntPtr size, uint type, uint protect);
    [DllImport("kernel32.dll")] private static extern bool VirtualFreeEx(IntPtr p, IntPtr a, IntPtr size, uint type);
    [DllImport("kernel32.dll")] private static extern bool ReadProcessMemory(IntPtr p, IntPtr a, byte[] buffer, IntPtr size, out IntPtr read);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);

    private const uint ProcessAccess = 0x0008 | 0x0010 | 0x0020 | 0x0400; // VM_OPERATION | VM_READ | VM_WRITE | QUERY_INFORMATION
    private const int NameBufferBytes = 1024;

    static GeProbe()
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4)); // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2
    }

    public static string List(uint pid, string pattern)
    {
        StringBuilder output = new StringBuilder();
        IntPtr top = MainWindow(pid);
        RECT topRect;
        GetWindowRect(top, out topRect);
        output.AppendFormat("MAIN ({0},{1})-({2},{3})\n", topRect.L, topRect.T, topRect.R, topRect.B);

        uint getControlName = RegisterWindowMessage("WM_GETCONTROLNAME");
        IntPtr process = OpenProcess(ProcessAccess, false, pid);
        Regex regex = new Regex(pattern);
        try
        {
            EnumChildWindows(top, (h, _) =>
            {
                string name = ControlName(h, process, getControlName);
                if (!regex.IsMatch(name))
                {
                    return true;
                }

                int depth = 0;
                for (IntPtr x = h; x != IntPtr.Zero && x != top; x = GetParent(x))
                {
                    depth++;
                }

                RECT r;
                GetWindowRect(h, out r);
                output.AppendFormat("{0}{1} vis={2} ({3},{4})-({5},{6}) {7}x{8} [{9}]\n",
                    new string(' ', depth * 2), name, IsWindowVisible(h), r.L, r.T, r.R, r.B, r.R - r.L, r.B - r.T, ShortClassName(h));
                return true;
            }, IntPtr.Zero);
        }
        finally
        {
            CloseHandle(process);
        }

        return output.ToString();
    }

    public static string Click(int x, int y, bool doubleClick)
    {
        POINT p = new POINT { X = x, Y = y };
        IntPtr h = WindowFromPoint(p);
        ScreenToClient(h, ref p);
        IntPtr lParam = (IntPtr)((p.Y << 16) | (p.X & 0xFFFF));
        PostMessage(h, 0x0200, IntPtr.Zero, lParam); // WM_MOUSEMOVE
        PostMessage(h, 0x0201, (IntPtr)1, lParam);   // WM_LBUTTONDOWN
        PostMessage(h, 0x0202, IntPtr.Zero, lParam); // WM_LBUTTONUP
        if (doubleClick)
        {
            PostMessage(h, 0x0203, (IntPtr)1, lParam); // WM_LBUTTONDBLCLK
            PostMessage(h, 0x0202, IntPtr.Zero, lParam);
        }

        // A "Ghost" class means the app is not responding (the click went to the system's placeholder window).
        return string.Format("clicked [{0}] at client ({1},{2})", ShortClassName(h), p.X, p.Y);
    }

    public static void Screenshot(uint pid, string path, int[] region)
    {
        Rectangle bounds;
        if (region != null)
        {
            bounds = new Rectangle(region[0], region[1], region[2], region[3]);
        }
        else
        {
            RECT r;
            GetWindowRect(MainWindow(pid), out r);
            bounds = new Rectangle(r.L, r.T, r.R - r.L, r.B - r.T);
        }

        using (Bitmap bitmap = new Bitmap(bounds.Width, bounds.Height))
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            bitmap.Save(path);
        }
    }

    private static IntPtr MainWindow(uint pid)
    {
        IntPtr best = IntPtr.Zero;
        long bestArea = 0;
        EnumWindows((h, _) =>
        {
            uint owner;
            GetWindowThreadProcessId(h, out owner);
            if (owner == pid && IsWindowVisible(h))
            {
                RECT r;
                GetWindowRect(h, out r);
                long area = (long)(r.R - r.L) * (r.B - r.T);
                if (area > bestArea)
                {
                    bestArea = area;
                    best = h;
                }
            }

            return true;
        }, IntPtr.Zero);

        if (best == IntPtr.Zero)
        {
            throw new InvalidOperationException("No visible window found for process " + pid);
        }

        return best;
    }

    private static string ControlName(IntPtr h, IntPtr process, uint getControlName)
    {
        // WinForms writes the name into a buffer that must live in its own process.
        IntPtr remote = VirtualAllocEx(process, IntPtr.Zero, (IntPtr)NameBufferBytes, 0x3000, 0x04); // MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE
        if (remote == IntPtr.Zero)
        {
            return "?";
        }

        try
        {
            IntPtr result;
            if (SendMessageTimeout(h, getControlName, (IntPtr)(NameBufferBytes / 2), remote, 0x2, 2000, out result) == IntPtr.Zero) // SMTO_ABORTIFHUNG
            {
                return "";
            }

            byte[] buffer = new byte[NameBufferBytes];
            IntPtr read;
            ReadProcessMemory(process, remote, buffer, (IntPtr)NameBufferBytes, out read);
            string name = Encoding.Unicode.GetString(buffer);
            int end = name.IndexOf('\0');
            return end >= 0 ? name.Substring(0, end) : name;
        }
        finally
        {
            VirtualFreeEx(process, remote, IntPtr.Zero, 0x8000); // MEM_RELEASE
        }
    }

    private static string ShortClassName(IntPtr h)
    {
        StringBuilder className = new StringBuilder(256);
        GetClassName(h, className, className.Capacity);
        string name = className.ToString().Replace("WindowsForms10.", "");
        int appSuffix = name.IndexOf(".app.");
        return appSuffix > 0 ? name.Substring(0, appSuffix) : name;
    }
}
'@

if ($ProcessId -eq 0) {
    $artifacts = Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts'
    $process = Get-Process -Name GitExtensions -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith($artifacts, [StringComparison]::OrdinalIgnoreCase) } |
        Sort-Object StartTime -Descending |
        Select-Object -First 1
    if (-not $process) {
        throw "No GitExtensions process from '$artifacts' is running. Pass -ProcessId or launch the build first."
    }

    $ProcessId = $process.Id
}

$target = Get-Process -Id $ProcessId
"process $ProcessId responding=$($target.Responding)"

if ($Click) {
    $point = $Click.Split(',') | ForEach-Object { [int]$_ }
    [GeProbe]::Click($point[0], $point[1], $DoubleClick.IsPresent)
}

if ($WaitMs) {
    Start-Sleep -Milliseconds $WaitMs
}

if ($List) {
    [GeProbe]::List([uint32]$ProcessId, $List)
}

if ($Screenshot) {
    $crop = if ($Region) { [int[]]($Region.Split(',') | ForEach-Object { [int]$_ }) } else { $null }
    [GeProbe]::Screenshot([uint32]$ProcessId, $Screenshot, $crop)
    "saved $Screenshot"
}
