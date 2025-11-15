using System;
using System.Collections.Generic;

namespace AnyoneAuto.Ssh;

internal sealed record ConnectionOptions(
    string Host,
    int Port,
    string Username,
    string Password,
    IReadOnlyList<string> Commands,
    TimeSpan CommandTimeout,
    IReadOnlyList<FileTransferDefinition> Uploads,
    IReadOnlyList<FileTransferDefinition> Downloads,
    IReadOnlyList<FileTransferFolderDefinition> DownloadFolders,
    string? DownloadRoot)
{
    public const int DefaultPort = 22;
    public static readonly TimeSpan DefaultCommandTimeout = TimeSpan.FromSeconds(30);
}
