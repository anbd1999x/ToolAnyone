using System;
using System.Collections.Generic;
using System.Linq;

namespace AnyoneAuto.Ssh;

internal static class CommandSplitter
{
    public static IEnumerable<string> FromDelimitedString(string value)
    {
        var separators = new[] { '\r', '\n', ';' };
        return value
            .Split(separators, StringSplitOptions.RemoveEmptyEntries)
            .Select(command => command.Trim());
    }
}
