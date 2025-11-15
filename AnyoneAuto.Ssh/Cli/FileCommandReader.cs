using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AnyoneAuto.Ssh;

internal static class FileCommandReader
{
    public static List<string> Read(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Command file '{path}' was not found.", path);
        }

        var lines = File.ReadLines(path);
        return lines
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .ToList();
    }
}
