using System.IO;
using System.Text.RegularExpressions;

namespace MyZip;

internal static class SplitArchive
{
    private static readonly Regex PartExtension = new(@"^\.(?<kind>[za])(?<number>\d{2,})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool IsPart(string path) => PartExtension.IsMatch(Path.GetExtension(path));

    public static string Resolve(string path)
    {
        path = Path.GetFullPath(path);
        var eggPart = Regex.Match(path, @"\.vol\d+\.egg$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (eggPart.Success)
        {
            string first = path[..eggPart.Index] + ".vol1.egg";
            if (!File.Exists(first)) throw new FileNotFoundException($"분할 EGG의 첫 파일을 찾을 수 없습니다: {Path.GetFileName(first)}", first);
            path = first;
        }
        var match = PartExtension.Match(Path.GetExtension(path));
        string main = match.Success ? Path.ChangeExtension(path, match.Groups["kind"].Value.Equals("z", StringComparison.OrdinalIgnoreCase) ? ".zip" : ".alz") : path;
        if (!File.Exists(main))
            throw new FileNotFoundException($"분할 압축의 기준 파일을 찾을 수 없습니다: {Path.GetFileName(main)}. 모든 조각을 같은 폴더에 두세요.", main);

        string extension = Path.GetExtension(main);
        char kind = extension.Equals(".zip", StringComparison.OrdinalIgnoreCase) ? 'z' : extension.Equals(".alz", StringComparison.OrdinalIgnoreCase) ? 'a' : '\0';
        if (kind == '\0') return main;
        var parts = GetParts(main, kind).OrderBy(p => p.Number).ToList();
        if (parts.Count == 0) return main;
        int start = kind == 'a' || parts[0].Number == 0 ? 0 : 1;
        for (int i = 0; i < parts.Count; i++)
            if (parts[i].Number != start + i)
                throw new InvalidDataException($"분할 압축 조각이 빠졌습니다: {Path.GetFileNameWithoutExtension(main)}.{kind}{start + i:00}. 모든 조각을 같은 폴더에 두세요.");
        return main;
    }

    public static bool IsSource(string main, string target)
    {
        if (string.Equals(Path.GetFullPath(main), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) return true;
        string extension = Path.GetExtension(main);
        if (extension.Equals(".egg", StringComparison.OrdinalIgnoreCase) && Path.GetExtension(target).Equals(".egg", StringComparison.OrdinalIgnoreCase) && string.Equals(Path.GetDirectoryName(Path.GetFullPath(main)), Path.GetDirectoryName(Path.GetFullPath(target)), StringComparison.OrdinalIgnoreCase)) return true;
        char kind = extension.Equals(".zip", StringComparison.OrdinalIgnoreCase) ? 'z' : extension.Equals(".alz", StringComparison.OrdinalIgnoreCase) ? 'a' : '\0';
        return kind != '\0' && GetParts(main, kind).Any(p => string.Equals(p.Path, Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<(string Path, int Number)> GetParts(string main, char kind)
    {
        string directory = Path.GetDirectoryName(main)!;
        string stem = Path.GetFileNameWithoutExtension(main);
        foreach (string file in Directory.EnumerateFiles(directory))
        {
            if (!Path.GetFileNameWithoutExtension(file).Equals(stem, StringComparison.OrdinalIgnoreCase)) continue;
            var match = PartExtension.Match(Path.GetExtension(file));
            if (match.Success && char.ToLowerInvariant(match.Groups["kind"].Value[0]) == kind && int.TryParse(match.Groups["number"].Value, out int number))
                yield return (Path.GetFullPath(file), number);
        }
    }
}
