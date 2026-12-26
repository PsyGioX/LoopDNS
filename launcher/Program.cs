// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

var dir = Path.Combine(AppContext.BaseDirectory, "app");
var exe = Path.Combine(dir, "LoopDNS.exe");
// запускающий файл переводит свои два сообщения сам, по языку Windows
var language = Native.GetUserDefaultUILanguage() & 0x3FF;
string Text(string en, string pl, string uk, string ru) => language switch { 0x15 => pl, 0x22 => uk, 0x19 => ru, _ => en };
if (!File.Exists(exe)) return Fail(Text(
    "The app folder was not found. Extract the whole archive and run LoopDNS.exe again.",
    "Nie znaleziono folderu app. Rozpakuj całe archiwum i ponownie uruchom LoopDNS.exe.",
    "Не знайдено папку app. Розпакуйте архів повністю та запустіть LoopDNS.exe знову.",
    "Не найдена папка app. Распакуйте архив целиком и запустите LoopDNS.exe снова."));
try
{
    // запрос прав администратора покажет сама программа
    Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = dir })?.Dispose();
    return 0;
}
// 1223: пользователь отменил запрос прав
catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return 0; }
catch (Win32Exception e) { return Fail(Text("Could not start the program: ", "Nie udało się uruchomić programu: ", "Не вдалося запустити програму: ", "Не удалось запустить программу: ") + e.Message); }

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

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32")]
    public static extern ushort GetUserDefaultUILanguage();
}
