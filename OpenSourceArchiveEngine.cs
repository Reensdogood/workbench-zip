using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace MyZip;

internal static class OpenSourceArchiveEngine
{
    private sealed record Entry(string Name, ulong Size, ulong Packed_Size, ulong? Modified, bool Is_Directory, bool Is_Encrypted);
    private sealed record Listing(List<Entry> Entries, bool Is_Solid);
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static ArchiveSnapshot Open(string path, string? password)
    {
        using var output = new MemoryStream();
        Run("list", path, password, null, output, CancellationToken.None);
        output.Position = 0;
        var list = JsonSerializer.Deserialize<Listing>(output, JsonOptions) ?? throw new InvalidDataException("압축 목록을 읽지 못했습니다.");
        var items = list.Entries.Select((e, i) => new ArchiveItem(i, e.Name, Clamp(e.Size), Clamp(e.Packed_Size), ToDate(e.Modified), e.Is_Directory, e.Is_Encrypted)).ToList();
        return new ArchiveSnapshot(path, ArchiveEngine.OpenSourceAlzEgg, items, list.Is_Solid, Path.GetExtension(path).TrimStart('.').ToUpperInvariant());
    }

    public static void ExtractEntry(string path, string? password, int index, Stream output, CancellationToken token) =>
        Run("extract", path, password, index, output, token);

    public static void Test(string path, string? password, CancellationToken token) =>
        Run("test", path, password, null, Stream.Null, token);

    private static long Clamp(ulong value) => value > long.MaxValue ? long.MaxValue : (long)value;
    private static DateTime? ToDate(ulong? value)
    {
        if (!value.HasValue || value > 253402300799) return null;
        try { return DateTimeOffset.FromUnixTimeSeconds((long)value.Value).LocalDateTime; } catch (ArgumentOutOfRangeException) { return null; }
    }

    private static void Run(string mode, string path, string? password, int? index, Stream output, CancellationToken token)
    {
        string exe = Path.Combine(AppContext.BaseDirectory, "engines", "myzip-engine.exe");
        if (!File.Exists(exe)) throw new FileNotFoundException("ALZ/EGG 엔진을 찾을 수 없습니다. myzip을 다시 설치하세요.", exe);
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardInputEncoding = new UTF8Encoding(false), StandardErrorEncoding = Encoding.UTF8 };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("ALZ/EGG 엔진을 시작하지 못했습니다.");
        using var cancel = token.Register(() => { try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } });
        Task<string> error = process.StandardError.ReadToEndAsync();
        try
        {
            process.StandardInput.Write(JsonSerializer.Serialize(new { mode, path, password, index }));
            process.StandardInput.Close();
            process.StandardOutput.BaseStream.CopyToAsync(output, token).GetAwaiter().GetResult();
            process.WaitForExit();
            token.ThrowIfCancellationRequested();
            string message = error.GetAwaiter().GetResult().Trim();
            if (process.ExitCode != 0) throw new InvalidDataException(string.IsNullOrWhiteSpace(message) ? "ALZ/EGG 파일을 처리하지 못했습니다." : message);
        }
        catch
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw;
        }
    }
}
