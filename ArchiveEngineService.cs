using System.IO;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;
using SharpCompress.Writers;
using SharpCompress.Writers.SevenZip;
using SharpCompress.Writers.Zip;

namespace MyZip;

internal static class ArchiveEngineService
{
    public static ArchiveSnapshot Open(string path, string? password, int? nameCodePage = null)
    {
        path = SplitArchive.Resolve(path);
        if (HasAlzEggExtension(path))
        {
            return OpenSourceArchiveEngine.Open(path, password);
        }

        using var archive = OpenSharpArchive(path, password, nameCodePage);
        var items = archive.Entries.Select((entry, index) => new ArchiveItem(
            index,
            entry.Key ?? string.Empty,
            entry.Size,
            entry.CompressedSize,
            entry.LastModifiedTime,
            entry.IsDirectory,
            entry.IsEncrypted)).ToList();
        return new ArchiveSnapshot(path, ArchiveEngine.SharpCompress, items, archive.IsSolid, archive.Type.ToString(), nameCodePage);
    }

    public static Task<int> ExtractAsync(
        ArchiveSnapshot snapshot,
        IReadOnlyCollection<int> selectedIndices,
        string destination,
        string? password,
        IProgress<(int Done, int Total)>? progress,
        CancellationToken cancellationToken) => Task.Run(() =>
    {
        destination = Path.GetFullPath(destination);
        SplitArchive.Resolve(snapshot.Path);
        Directory.CreateDirectory(destination);
        if (snapshot.Engine == ArchiveEngine.OpenSourceAlzEgg)
        {
            var selected = selectedIndices.ToHashSet();
            int completed = 0;
            foreach (var item in snapshot.Items.Where(i => selected.Contains(i.Index)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string target = ResolveSafePath(destination, item.Name);
                EnsureNotArchiveSource(snapshot, target);
                EnsureNoReparsePoint(destination, target);
                if (File.Exists(target) && (File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException($"저장 대상이 링크여서 중단했습니다: {item.Name}");
                if (item.IsDirectory) Directory.CreateDirectory(target);
                else
                {
                    string parent = Path.GetDirectoryName(target)!;
                    Directory.CreateDirectory(parent);
                    string temp = Path.Combine(parent, ".myzip-" + Guid.NewGuid().ToString("N") + ".tmp");
                    try
                    {
                        using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            OpenSourceArchiveEngine.ExtractEntry(snapshot.Path, password, item.Index, stream, cancellationToken);
                        EnsureNoReparsePoint(destination, target);
                        File.Move(temp, target, overwrite: true);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                }
                progress?.Report((++completed, selected.Count));
            }
            return completed;
        }

        using var archive = OpenSharpArchive(snapshot.Path, password, snapshot.NameCodePage);
        var wanted = selectedIndices.ToHashSet();
        int total = wanted.Count;
        int done = 0;
        foreach (var pair in archive.Entries.Select((entry, index) => (entry, index)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!wanted.Contains(pair.index)) continue;
            var entry = pair.entry;
            if (!entry.IsDirectory)
            {
                if (!string.IsNullOrEmpty(entry.LinkTarget))
                    throw new InvalidDataException($"압축 파일 안의 링크 항목은 안전을 위해 건너뜁니다: {entry.Key}");
                string target = ResolveSafePath(destination, entry.Key ?? string.Empty);
                EnsureNotArchiveSource(snapshot, target);
                EnsureNoReparsePoint(destination, target);
                string? parent = Path.GetDirectoryName(target);
                if (parent is not null) Directory.CreateDirectory(parent);
                using Stream input = entry.OpenEntryStream();
                using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024, FileOptions.SequentialScan);
                CopyWithCancellation(input, output, cancellationToken);
            }
            else
            {
                string target = ResolveSafePath(destination, entry.Key ?? string.Empty);
                EnsureNoReparsePoint(destination, target);
                Directory.CreateDirectory(target);
            }
            done++;
            progress?.Report((done, total));
        }
        return done;
    }, cancellationToken);

    public static Task<int> TestAsync(
        ArchiveSnapshot snapshot,
        string? password,
        IProgress<(int Done, int Total)>? progress,
        CancellationToken cancellationToken) => Task.Run(() =>
    {
        SplitArchive.Resolve(snapshot.Path);
        if (snapshot.Engine == ArchiveEngine.OpenSourceAlzEgg)
        {
            OpenSourceArchiveEngine.Test(snapshot.Path, password, cancellationToken);
            progress?.Report((snapshot.Items.Count, snapshot.Items.Count));
            return snapshot.Items.Count;
        }

        using var archive = OpenSharpArchive(snapshot.Path, password, snapshot.NameCodePage);
        var files = archive.Entries.Where(e => !e.IsDirectory).ToList();
        int done = 0;
        foreach (var entry in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using Stream stream = entry.OpenEntryStream();
            DrainWithCancellation(stream, cancellationToken);
            if (!entry.IsComplete) throw new InvalidDataException($"항목이 끝까지 검증되지 않았습니다: {entry.Key}");
            done++;
            progress?.Report((done, files.Count));
        }
        return done;
    }, cancellationToken);

    public static Task CreateAsync(
        IReadOnlyList<string> sourcePaths,
        string outputPath,
        ArchiveType format,
        int compressionLevel,
        IProgress<(int Done, int Total)>? progress,
        CancellationToken cancellationToken) => Task.Run(() =>
    {
        if (sourcePaths.Count == 0) throw new InvalidOperationException("압축할 파일이나 폴더를 선택하세요.");
        outputPath = Path.GetFullPath(outputPath);
        string outputFullPath = outputPath;
        if (sourcePaths.Any(p => string.Equals(Path.GetFullPath(p), outputFullPath, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("출력 압축 파일을 입력 항목으로 선택할 수 없습니다.");

        var files = new List<(string Source, string Entry, DateTime Modified)>();
        foreach (string input in sourcePaths.Select(Path.GetFullPath))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Directory.Exists(input))
            {
                string rootName = new DirectoryInfo(input).Name;
                foreach (string file in Directory.EnumerateFiles(input, "*", SearchOption.AllDirectories))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string relative = Path.GetRelativePath(input, file).Replace(Path.DirectorySeparatorChar, '/');
                    files.Add((file, $"{rootName}/{relative}", File.GetLastWriteTime(file)));
                }
            }
            else if (File.Exists(input))
                files.Add((input, Path.GetFileName(input), File.GetLastWriteTime(input)));
        }

        if (files.Count == 0) throw new InvalidOperationException("선택한 위치에서 압축할 파일을 찾지 못했습니다.");
        if (files.Any(f => string.Equals(Path.GetFullPath(f.Source), outputFullPath, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("출력 압축 파일을 자기 자신 안에 포함할 수 없습니다.");

        Directory.CreateDirectory(Path.GetDirectoryName(outputFullPath)!);
        using Stream destination = new FileStream(outputFullPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1024 * 1024, FileOptions.SequentialScan);
        IWriter writer = format == ArchiveType.SevenZip
            ? WriterFactory.OpenWriter(destination, ArchiveType.SevenZip, new SevenZipWriterOptions(CompressionType.LZMA2) { CompressionLevel = compressionLevel, LeaveStreamOpen = true })
            : WriterFactory.OpenWriter(destination, ArchiveType.Zip, new ZipWriterOptions(CompressionType.Deflate) { CompressionLevel = compressionLevel, UseZip64 = true, LeaveStreamOpen = true });
        using (writer)
        {
            int done = 0;
            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using Stream input = new FileStream(file.Source, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.SequentialScan);
                writer.Write(file.Entry, input, file.Modified);
                done++;
                progress?.Report((done, files.Count));
            }
        }
        return files.Count;
    }, cancellationToken);

    public static Task<int> CreateFromWorkspaceAsync(
        string workspace,
        string outputPath,
        ArchiveType format,
        int compressionLevel,
        IProgress<(int Done, int Total)>? progress,
        CancellationToken cancellationToken) => Task.Run(() =>
    {
        workspace = Path.GetFullPath(workspace);
        outputPath = Path.GetFullPath(outputPath);
        string outputFullPath = outputPath;
        var files = Directory.EnumerateFiles(workspace, "*", SearchOption.AllDirectories)
            .Select(file => (Source: file, Entry: Path.GetRelativePath(workspace, file).Replace(Path.DirectorySeparatorChar, '/'), Modified: File.GetLastWriteTime(file)))
            .Where(file => !string.Equals(Path.GetFullPath(file.Source), outputFullPath, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (files.Count == 0) throw new InvalidOperationException("압축할 파일이 없습니다. 파일을 추가한 뒤 저장하세요.");
        Directory.CreateDirectory(Path.GetDirectoryName(outputFullPath)!);
        using Stream destination = new FileStream(outputFullPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1024 * 1024, FileOptions.SequentialScan);
        IWriter writer = format == ArchiveType.SevenZip
            ? WriterFactory.OpenWriter(destination, ArchiveType.SevenZip, new SevenZipWriterOptions(CompressionType.LZMA2) { CompressionLevel = compressionLevel, LeaveStreamOpen = true })
            : WriterFactory.OpenWriter(destination, ArchiveType.Zip, new ZipWriterOptions(CompressionType.Deflate) { CompressionLevel = compressionLevel, UseZip64 = true, LeaveStreamOpen = true });
        using (writer)
        {
            int done = 0;
            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using Stream input = new FileStream(file.Source, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.SequentialScan);
                writer.Write(file.Entry, input, file.Modified);
                done++;
                progress?.Report((done, files.Count));
            }
        }
        return files.Count;
    }, cancellationToken);

    public static string ResolveSafePath(string root, string archiveName)
    {
        if (string.IsNullOrWhiteSpace(archiveName)) throw new InvalidDataException("압축 항목의 파일명이 비어 있습니다.");
        string normalized = archiveName.Replace('\\', '/');
        if (normalized.StartsWith('/') || Path.IsPathRooted(normalized) || normalized.Contains(':'))
            throw new InvalidDataException($"압축 파일에 절대 경로 항목이 있습니다: {archiveName}");
        string[] parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Any(part => part is "." or ".."))
            throw new InvalidDataException($"압축 파일에 안전하지 않은 경로 항목이 있습니다: {archiveName}");
        string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string fullTarget = Path.GetFullPath(Path.Combine(fullRoot, Path.Combine(parts)));
        string prefix = fullRoot + Path.DirectorySeparatorChar;
        if (!fullTarget.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"압축 파일 경로가 저장 폴더 밖을 가리킵니다: {archiveName}");
        return fullTarget;
    }

    private static void EnsureNotArchiveSource(ArchiveSnapshot snapshot, string target)
    {
        if (SplitArchive.IsSource(snapshot.Path, target))
            throw new InvalidDataException("압축 파일 자체를 덮어쓸 수 있는 항목은 풀 수 없습니다.");
    }

    private static bool HasAlzEggExtension(string path) => Path.GetExtension(path).Equals(".egg", StringComparison.OrdinalIgnoreCase)
        || Path.GetExtension(path).Equals(".alz", StringComparison.OrdinalIgnoreCase);

    private static IArchive OpenSharpArchive(string path, string? password, int? nameCodePage = null) => ArchiveFactory.OpenArchive(path, new ReaderOptions
    {
        Password = string.IsNullOrWhiteSpace(password) ? null : password,
        LeaveStreamOpen = false,
        ArchiveEncoding = TextEncodingResolver.CreateArchiveEncoding(nameCodePage)
    });

    private static void EnsureNoReparsePoint(string root, string target)
    {
        string current = Path.GetDirectoryName(target) ?? root;
        string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        while (current.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
        {
            if (Directory.Exists(current) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"저장 위치에 바로가기/링크 폴더가 있어 중단했습니다: {current}");
            if (string.Equals(current, fullRoot, StringComparison.OrdinalIgnoreCase)) break;
            current = Path.GetDirectoryName(current) ?? fullRoot;
        }
    }

    private static void CopyWithCancellation(Stream input, Stream output, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[1024 * 1024];
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            output.Write(buffer, 0, read);
        }
    }

    private static void DrainWithCancellation(Stream stream, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[1024 * 1024];
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0) cancellationToken.ThrowIfCancellationRequested();
    }

}
