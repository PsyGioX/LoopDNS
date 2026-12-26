// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

var dir = Path.Combine(AppContext.BaseDirectory, "app");
var exe = Path.Combine(dir, "LoopDNS.exe");
if (!File.Exists(exe)) return Fail("Не найдена папка app. Распакуйте архив целиком и запустите LoopDNS.exe снова.");
try
{
    // запрос прав администратора покажет сама программа
    Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = dir })?.Dispose();
    return 0;
}
// 1223: пользователь отменил запрос прав
catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return 0; }
catch (Win32Exception e) { return Fail("Не удалось запустить программу: " + e.Message); }

static int Fail(string text)
{
    Native.MessageBox(0, text, "LoopDNS", 0x10);
    return 1;
}

static class Native
{
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode)]
    public static extern int MessageBox(nint owner, string text, string title, uint type);
}
