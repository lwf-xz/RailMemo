// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

public sealed class Game {
    public static string Selected=GameLocation.Detect();
    public readonly string exe=Selected;
    public const string Supported = "4.8.0";
    public string InstalledVersion() {
        string config = Path.Combine(Path.GetDirectoryName(exe), "config.ini");
        if (!File.Exists(config)) return "";
        foreach (string line in File.ReadLines(config)) {
            Match match = Regex.Match(line, @"^\s*game_version\s*=\s*([\d.]+)\s*$");
            if (match.Success) return match.Groups[1].Value;
        }
        return "";
    }
}

static class Vision {
    static readonly OcrEngine Engine = OcrEngine.TryCreateFromLanguage(new Language("zh-Hans-CN"));
    public static bool Available { get { return Engine != null; } }
    public static string Recognize(Bitmap bmp) {return Recognize(bmp,null);}
    public static string Recognize(Bitmap bmp, Action<OcrLine> inspect) {
        Rectangle bounds = new Rectangle(0, 0, bmp.Width, bmp.Height);
        byte[] bytes = new byte[checked(bmp.Width * bmp.Height * 4)];
        BitmapData data = bmp.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try {
            for (int y=0; y<bmp.Height; y++)
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), bytes, y * bmp.Width * 4, bmp.Width * 4);
        } finally { bmp.UnlockBits(data); }
        using (var input = SoftwareBitmap.CreateCopyFromBuffer(bytes.AsBuffer(),
            BitmapPixelFormat.Bgra8, bmp.Width, bmp.Height, BitmapAlphaMode.Ignore)) {
            var result = Engine.RecognizeAsync(input).AsTask();
            if (!result.Wait(10000)) throw new TimeoutException("识别超时，停止。");
            if(inspect!=null)foreach(var line in result.Result.Lines)inspect(line);
            return result.Result.Text;
        }
    }
}

static class Desktop {
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int left, top, right, bottom; }
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle, out uint pid);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr handle, out Rect rect);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr handle, ref Point point);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr handle);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, uint id);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    public static void Init() {
        if (SetThreadDpiAwarenessContext(new IntPtr(-4)) == IntPtr.Zero)
            throw new InvalidOperationException("不能启用物理像素坐标，停止。");
    }
    public static Rectangle Primary {
        get { return new Rectangle(0, 0, GetSystemMetrics(0), GetSystemMetrics(1)); }
    }
    public static int Scale { get { return (int)Math.Round(GetDpiForSystem() * 100.0 / 96); } }

    public static Rectangle Bounds(Game game, IntPtr handle) {
        uint id;
        Rect r;
        Point origin = Point.Empty;
        if (handle == IntPtr.Zero || handle != GetForegroundWindow() || IsIconic(handle) ||
            !IsWindowVisible(handle) || GetWindowThreadProcessId(handle, out id) == 0)
            throw new InvalidOperationException("目标窗口不在前台，停止。");
        // PROCESS_QUERY_LIMITED_INFORMATION only, for the foreground executable path.
        IntPtr process = OpenProcess(0x1000, false, id);
        if (process == IntPtr.Zero) throw new InvalidOperationException("不能核对前台程序路径，停止。");
        try {
            int n = 1024;
            var path = new StringBuilder(n);
            if (!QueryFullProcessImageName(process, 0, path, ref n) ||
                !String.Equals(path.ToString(), game.exe, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("前台程序与指定客户端不符，停止。");
        } finally { CloseHandle(process); }
        if (!GetClientRect(handle, out r) || !ClientToScreen(handle, ref origin))
            throw new InvalidOperationException("无法读取客户区，停止。");
        var box = new Rectangle(origin.X, origin.Y, r.right-r.left, r.bottom-r.top);
        if (!Primary.Contains(box) || box.Width < 800 || box.Height < 450)
            throw new InvalidOperationException("游戏窗口过小或未完整位于主屏，停止。");
        return box;
    }

}
