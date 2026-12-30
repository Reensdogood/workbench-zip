using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace MyZip;

internal static class ExplorerIntegration
{
    private const string Classes = @"Software\Classes\";
    private const string ProgId = "myzip.split";
    private const string Backup = @"Software\myzip\SplitAssociationBackup";
    private static readonly string[] Archives = [".zip", ".7z", ".rar", ".egg", ".alz", ".tar", ".gz", ".bz2", ".xz", ".zst", ".cab", ".arj", ".ace", ".lzh", ".arc", ".iso", ".wim", ".001"];
    private static IEnumerable<string> Parts() => Enumerable.Range(0, 100).SelectMany(n => new[] { $".z{n:00}", $".a{n:00}" });
    private static string Exe => Environment.ProcessPath ?? throw new InvalidOperationException("실행 파일 경로를 찾을 수 없습니다.");

    public static void Register()
    {
        using var classes = Registry.CurrentUser.CreateSubKey(Classes);
        using var backups = Registry.CurrentUser.CreateSubKey(Backup);
        using var prog = classes.CreateSubKey(ProgId);
        prog.SetValue(null, "myzip 분할 압축 파일");
        prog.CreateSubKey("DefaultIcon").SetValue(null, $"\"{Exe}\",0");
        prog.CreateSubKey(@"shell\open\command").SetValue(null, $"\"{Exe}\" \"%1\"");
        using var capabilities = Registry.CurrentUser.CreateSubKey(@"Software\myzip\SplitCapabilities");
        capabilities.SetValue("ApplicationName", "myzip 분할 압축");
        capabilities.SetValue("ApplicationDescription", "분할 압축 파일 열기 및 관리");
        using var associations = capabilities.CreateSubKey("FileAssociations");
        using var registered = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications");
        registered.SetValue("myzip 분할 압축", @"Software\myzip\SplitCapabilities");

        foreach (string ext in Parts())
        {
            using var key = classes.CreateSubKey(ext);
            string? previous = key.GetValue(null) as string;
            if (!string.Equals(previous, ProgId, StringComparison.OrdinalIgnoreCase) && backups.GetValue(ext) is null)
                backups.SetValue(ext, previous ?? "");
            key.SetValue(null, ProgId);
            key.CreateSubKey("OpenWithProgids").SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.None);
            associations.SetValue(ext, ProgId);
        }
        foreach (string ext in Archives.Concat(Parts()))
        {
            RegisterVerb(classes, $@"SystemFileAssociations\{ext}\shell\myzip_extract", "myzip으로 압축 해제", "--extract");
            RegisterVerb(classes, $@"SystemFileAssociations\{ext}\shell\myzip_preview", "myzip에서 압축 목록 보기", "--preview-list");
        }
        RegisterVerb(classes, @"*\shell\myzip_compress", "myzip으로 압축", "--compress");
        RegisterVerb(classes, @"Directory\shell\myzip_compress", "myzip으로 압축", "--compress");
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }

    private static void RegisterVerb(RegistryKey classes, string path, string label, string mode)
    {
        using var key = classes.CreateSubKey(path);
        key.SetValue(null, label);
        key.SetValue("Icon", $"\"{Exe}\",0");
        key.SetValue("MultiSelectModel", "Single");
        key.CreateSubKey("command").SetValue(null, $"\"{Exe}\" {mode} \"%1\"");
    }

    public static void Unregister()
    {
        using var classes = Registry.CurrentUser.CreateSubKey(Classes);
        using var owner = classes.OpenSubKey(ProgId + @"\shell\open\command");
        if (!string.Equals(owner?.GetValue(null) as string, $"\"{Exe}\" \"%1\"", StringComparison.OrdinalIgnoreCase)) return;
        using var backups = Registry.CurrentUser.OpenSubKey(Backup);
        foreach (string ext in Parts())
        {
            using var key = classes.OpenSubKey(ext, writable: true);
            if (key is null) continue;
            if (string.Equals(key.GetValue(null) as string, ProgId, StringComparison.OrdinalIgnoreCase))
            {
                string? previous = backups?.GetValue(ext) as string;
                if (string.IsNullOrEmpty(previous)) key.DeleteValue(string.Empty, false);
                else key.SetValue(null, previous);
            }
            using var openWith = key.OpenSubKey("OpenWithProgids", writable: true);
            openWith?.DeleteValue(ProgId, false);
        }
        foreach (string ext in Archives.Concat(Parts()))
        {
            DeleteOwnedVerb(classes, $@"SystemFileAssociations\{ext}\shell\myzip_extract");
            DeleteOwnedVerb(classes, $@"SystemFileAssociations\{ext}\shell\myzip_preview");
        }
        DeleteOwnedVerb(classes, @"*\shell\myzip_compress");
        DeleteOwnedVerb(classes, @"Directory\shell\myzip_compress");
        classes.DeleteSubKeyTree(ProgId, false);
        Registry.CurrentUser.DeleteSubKeyTree(Backup, false);
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\myzip\SplitCapabilities", false);
        using var registered = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", writable: true);
        if (string.Equals(registered?.GetValue("myzip 분할 압축") as string, @"Software\myzip\SplitCapabilities", StringComparison.OrdinalIgnoreCase))
            registered?.DeleteValue("myzip 분할 압축", false);
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }

    private static void DeleteOwnedVerb(RegistryKey classes, string path)
    {
        using var command = classes.OpenSubKey(path + @"\command");
        if ((command?.GetValue(null) as string)?.StartsWith($"\"{Exe}\" ", StringComparison.OrdinalIgnoreCase) == true)
            classes.DeleteSubKeyTree(path, false);
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);
}
