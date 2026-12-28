using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace BitMagic.Common;

public class DocumentCache
{
    public static DocumentCache Instance { get; set; } = new();

    // locked while it's used, as builds can run at the same time
    private readonly Dictionary<string, SourceFile> _files = new();

    private SourceFile? Find(string filename)
    {
        lock (_files)
            return _files.GetValueOrDefault(filename);
    }

    public string[] GetFile(string filename)
    {
        return Find(filename)?.GetLines() ?? [];
    }

    public async Task AddFile(string filename)
    {
        var toAdd = new SourceFile(filename);
        await toAdd.Load();

        lock (_files)
            _files.Add(filename, toAdd);
    }

    public async Task<string[]> ReadAllTextAsync(string filename)
    {
        if (Find(filename) is { } sourceFile)
            return sourceFile.GetLines();

        var lastWrite = File.GetLastWriteTimeUtc(filename); // before reading, so a change while it's read isn't missed
        var content = await File.ReadAllTextAsync(filename);
        var lines = content.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
        SetFileContent(filename, lines, lastWrite);
        return lines;
    }

    public async Task WriteAllLinesAsync(string filename, IReadOnlyList<string> content)
    {
        SetFileContent(filename, content);
        await File.WriteAllLinesAsync(filename, content);
    }

    public void SetFileContent(string filename, IReadOnlyList<string> content) =>
        SetFileContent(filename, content, File.GetLastWriteTimeUtc(filename));

    private void SetFileContent(string filename, IReadOnlyList<string> content, DateTime lastWrite)
    {
        lock (_files)
        {
            if (_files.TryGetValue(filename, out var sourceFile))
            {
                sourceFile.SetLines(content.ToArray(), lastWrite);
                return;
            }

            sourceFile = new SourceFile(filename);
            sourceFile.SetLines(content.ToArray(), lastWrite);
            _files.Add(filename, sourceFile);
        }
    }

    public async Task UpdateFile(string filename)
    {
        lock (_files)
            _files.Remove(filename);

        await AddFile(filename);
    }

    public bool IsInCache(string filename) => Find(filename) != null;

    // The disk is checked each time a file is asked for, rather than watched: Linux only allows 128 watchers by default.
    private sealed class SourceFile
    {
        private readonly object _lock = new();
        private string[] _lines = [];
        private DateTime _lastWrite; // of the file on disk, when the lines were set

        public string Filename { get; }

        public SourceFile(string filename)
        {
            Filename = filename;
        }

        /// <summary>
        /// These are used until the file on disk next changes, eg for changes in an editor that aren't saved yet.
        /// </summary>
        public void SetLines(string[] lines, DateTime lastWrite)
        {
            lock (_lock)
            {
                _lastWrite = lastWrite;
                _lines = lines;
            }
        }

        public string[] GetLines()
        {
            lock (_lock)
            {
                var lastWrite = File.GetLastWriteTimeUtc(Filename);

                if (lastWrite != _lastWrite && File.Exists(Filename))
                {
                    Console.WriteLine($"File {Filename} has been modified since last read. Reloading...");

                    // if it can't be read, keep what we have and try again next time
                    if (TryReadFileWithRetry(Filename) is { } lines)
                    {
                        _lastWrite = lastWrite;
                        _lines = lines;
                    }
                    else
                    {
                        Console.WriteLine($"Failed to reload file {Filename} after multiple attempts.");
                    }
                }

                return _lines;
            }
        }

        public async Task Load()
        {
            var lastWrite = File.GetLastWriteTimeUtc(Filename);
            SetLines(await File.ReadAllLinesAsync(Filename), lastWrite);
        }

        private static string[]? TryReadFileWithRetry(string path, int retries = 10, int delayMs = 50)
        {
            for (int i = 0; i < retries; i++)
            {
                try
                {
                    return File.ReadAllLines(path);
                }
                catch (IOException)
                {
                    Thread.Sleep(delayMs);
                }
                catch (UnauthorizedAccessException)
                {
                    Thread.Sleep(delayMs);
                }
            }

            return null;
        }
    }
}
