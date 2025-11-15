using System;
using System.Collections.Generic;

namespace AnyoneAuto.Ssh;

internal sealed class SshSettings
{
    public string? Host { get; set; }
    public int? Port { get; set; }
    public string? Username { get; set; }
    public string? Password { get; set; }
    public TimeSpan? CommandTimeout { get; set; }
    public List<string> Commands { get; set; } = new();
    public string? CommandsFile { get; set; }
    public bool PromptForMissingSecrets { get; set; } = true;
    public List<FileTransferDefinition> Uploads { get; set; } = new();
    public List<FileTransferDefinition> Downloads { get; set; } = new();
    public List<FileTransferFolderDefinition> DownloadFolders { get; set; } = new();
    public string? DownloadRoot { get; set; }
}
