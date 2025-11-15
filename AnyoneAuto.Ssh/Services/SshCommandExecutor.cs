
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Logging;
using Renci.SshNet;

namespace AnyoneAuto.Ssh.Services;

internal sealed class SshCommandExecutor
{
    private readonly ILogger<SshCommandExecutor> _logger;

    public SshCommandExecutor(ILogger<SshCommandExecutor> logger)
    {
        _logger = logger;
    }

    public SshExecutionResult ConfigureVPS(ConnectionOptions options)
    {
        var uploadResults = PerformUploads(options);
        var commandResults = new List<ExecutedCommandResult>();
        var downloadResults = new List<FileTransferResult>();
        var success = uploadResults.All(static result => result.Success);
        string? failureMessage = null;

        using var client = CreateSshClient(options);

        try
        {
            _logger.LogInformation("Connecting to {Host}:{Port} as {Username}...", options.Host, options.Port, options.Username);
            client.Connect();
            _logger.LogInformation("Connected.");

            foreach (var commandText in options.Commands)
            {
                _logger.LogInformation("$ {Command}", commandText);
                using var command = client.CreateCommand(commandText);
                command.CommandTimeout = options.CommandTimeout;

                var output = command.Execute();
                if (!string.IsNullOrWhiteSpace(output))
                {
                    Console.WriteLine(output.TrimEnd());
                }

                var errorOutput = string.IsNullOrWhiteSpace(command.Error) ? null : command.Error.TrimEnd();
                if (!string.IsNullOrWhiteSpace(errorOutput))
                {
                    Console.Error.WriteLine(errorOutput);
                }

                var exitStatus = command.ExitStatus ?? -1;
                if (exitStatus != 0)
                {
                    success = false;
                }

                commandResults.Add(new ExecutedCommandResult(commandText, exitStatus, errorOutput, output));
                _logger.LogInformation("Exit status: {ExitStatus}", exitStatus);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SSH execution failed");
            failureMessage = ex.Message;
            success = false;
        }
        finally
        {
            if (client.IsConnected)
            {
                client.Disconnect();
                _logger.LogInformation("Disconnected.");
            }
        }

        var fingerprint = ExtractFingerprint(commandResults);
        var downloadRoot = ResolveDownloadRoot(options, fingerprint);

        var fileDownloads = PerformDownloads(options, downloadRoot);
        downloadResults.AddRange(fileDownloads);
        success &= fileDownloads.All(static result => result.Success);

        var folderDownloads = PerformDownloadFolders(options, downloadRoot);
        downloadResults.AddRange(folderDownloads);
        success &= folderDownloads.All(static result => result.Success);

        if (!success)
        {
            Environment.ExitCode = 1;
        }

        return new SshExecutionResult(success, commandResults, uploadResults, downloadResults, failureMessage, fingerprint, downloadRoot);
    }

    private List<FileTransferResult> PerformUploads(ConnectionOptions options)
    {
        var results = new List<FileTransferResult>();
        if (options.Uploads.Count == 0)
        {
            return results;
        }

        using var sftpClient = CreateSftpClient(options);
        if (!TryConnect(sftpClient, options.Host, "upload", results, options.Uploads))
        {
            return results;
        }

        foreach (var transfer in options.Uploads)
        {
            if (!File.Exists(transfer.LocalPath))
            {
                var message = $"Local file '{transfer.LocalPath}' does not exist.";
                _logger.LogError(message);
                results.Add(new FileTransferResult(FileTransferDirection.Upload, transfer.LocalPath ?? string.Empty, transfer.RemotePath ?? string.Empty, false, message));
                continue;
            }

            try
            {
                EnsureRemoteDirectory(sftpClient, transfer.RemotePath!);

                using var stream = File.OpenRead(transfer.LocalPath!);
                sftpClient.UploadFile(stream, transfer.RemotePath!, true);
                _logger.LogInformation("Uploaded {Local} -> {Remote}", transfer.LocalPath, transfer.RemotePath);
                results.Add(new FileTransferResult(FileTransferDirection.Upload, transfer.LocalPath!, transfer.RemotePath!, true, null));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to upload {Local} -> {Remote}", transfer.LocalPath, transfer.RemotePath);
                results.Add(new FileTransferResult(FileTransferDirection.Upload, transfer.LocalPath ?? string.Empty, transfer.RemotePath ?? string.Empty, false, ex.Message));
            }
        }

        DisconnectQuietly(sftpClient);
        return results;
    }

    private List<FileTransferResult> PerformDownloads(ConnectionOptions options, string downloadRoot)
    {
        var results = new List<FileTransferResult>();
        if (options.Downloads.Count == 0)
        {
            return results;
        }

        using var sftpClient = CreateSftpClient(options);
        if (!TryConnect(sftpClient, options.Host, "download", results, options.Downloads, FileTransferDirection.Download))
        {
            return results;
        }

        foreach (var transfer in options.Downloads)
        {
            try
            {
                if (!sftpClient.Exists(transfer.RemotePath!))
                {
                    var message = $"Remote file '{transfer.RemotePath}' does not exist.";
                    _logger.LogError(message);
                    results.Add(new FileTransferResult(FileTransferDirection.Download, ResolveLocalFilePath(downloadRoot, transfer, fallbackToFileName: true), transfer.RemotePath ?? string.Empty, false, message));
                    continue;
                }

                var targetPath = ResolveLocalFilePath(downloadRoot, transfer, fallbackToFileName: true);
                var localDirectory = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrWhiteSpace(localDirectory))
                {
                    Directory.CreateDirectory(localDirectory);
                }

                using var stream = File.Open(targetPath, FileMode.Create, FileAccess.Write, FileShare.None);
                sftpClient.DownloadFile(transfer.RemotePath!, stream);
                _logger.LogInformation("Downloaded {Remote} -> {Local}", transfer.RemotePath, targetPath);
                results.Add(new FileTransferResult(FileTransferDirection.Download, targetPath, transfer.RemotePath!, true, null));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to download {Remote} -> {Local}", transfer.RemotePath, transfer.LocalPath);
                var targetPath = ResolveLocalFilePath(downloadRoot, transfer, fallbackToFileName: true);
                results.Add(new FileTransferResult(FileTransferDirection.Download, targetPath, transfer.RemotePath ?? string.Empty, false, ex.Message));
            }
        }

        DisconnectQuietly(sftpClient);
        return results;
    }

    private List<FileTransferResult> PerformDownloadFolders(ConnectionOptions options, string downloadRoot)
    {
        var results = new List<FileTransferResult>();
        if (options.DownloadFolders.Count == 0)
        {
            return results;
        }

        using var sftpClient = CreateSftpClient(options);
        try
        {
            sftpClient.Connect();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to establish SFTP connection to {Host} for download folder operations.", options.Host);
            foreach (var folder in options.DownloadFolders)
            {
                results.Add(new FileTransferResult(FileTransferDirection.Download, ResolveFolderLocalPath(downloadRoot, folder.LocalPath), folder.RemotePath ?? string.Empty, false, ex.Message));
            }
            return results;
        }

        foreach (var folder in options.DownloadFolders)
        {
            try
            {
                if (!sftpClient.Exists(folder.RemotePath!))
                {
                    var message = $"Remote folder '{folder.RemotePath}' does not exist.";
                    _logger.LogError(message);
                    results.Add(new FileTransferResult(FileTransferDirection.Download, ResolveFolderLocalPath(downloadRoot, folder.LocalPath), folder.RemotePath ?? string.Empty, false, message));
                    continue;
                }

                var localRoot = ResolveFolderLocalPath(downloadRoot, folder.LocalPath);
                Directory.CreateDirectory(localRoot);
                DownloadDirectoryRecursive(sftpClient, folder.RemotePath!, localRoot, results);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to download folder {Remote} -> {Local}", folder.RemotePath, folder.LocalPath);
                results.Add(new FileTransferResult(FileTransferDirection.Download, ResolveFolderLocalPath(downloadRoot, folder.LocalPath), folder.RemotePath ?? string.Empty, false, ex.Message));
            }
        }

        DisconnectQuietly(sftpClient);
        return results;
    }

    private static string ResolveLocalFilePath(string downloadRoot, FileTransferDefinition transfer, bool fallbackToFileName)
    {
        if (string.IsNullOrWhiteSpace(transfer.LocalPath))
        {
            return fallbackToFileName && !string.IsNullOrWhiteSpace(transfer.RemotePath)
                ? Path.Combine(downloadRoot, Path.GetFileName(transfer.RemotePath!))
                : Path.Combine(downloadRoot, Guid.NewGuid().ToString("N"));
        }

        if (Path.IsPathRooted(transfer.LocalPath))
        {
            return transfer.LocalPath;
        }

        return Path.Combine(downloadRoot, transfer.LocalPath);
    }

    private static string ResolveFolderLocalPath(string downloadRoot, string? localPath)
    {
        if (string.IsNullOrWhiteSpace(localPath))
        {
            return downloadRoot;
        }

        if (Path.IsPathRooted(localPath))
        {
            return localPath;
        }

        return Path.Combine(downloadRoot, localPath);
    }

    private void DownloadDirectoryRecursive(SftpClient client, string remotePath, string localPath, List<FileTransferResult> results)
    {
        foreach (var entry in client.ListDirectory(remotePath))
        {
            if (entry.Name == "." || entry.Name == "..")
            {
                continue;
            }

            var remoteEntryPath = CombineRemotePath(remotePath, entry.Name);
            var localEntryPath = Path.Combine(localPath, entry.Name);

            if (entry.IsDirectory)
            {
                Directory.CreateDirectory(localEntryPath);
                DownloadDirectoryRecursive(client, remoteEntryPath, localEntryPath, results);
            }
            else
            {
                try
                {
                    var localDirectory = Path.GetDirectoryName(localEntryPath);
                    if (!string.IsNullOrWhiteSpace(localDirectory))
                    {
                        Directory.CreateDirectory(localDirectory);
                    }

                    using var stream = File.Open(localEntryPath, FileMode.Create, FileAccess.Write, FileShare.None);
                    client.DownloadFile(remoteEntryPath, stream);
                    _logger.LogInformation("Downloaded {Remote} -> {Local}", remoteEntryPath, localEntryPath);
                    results.Add(new FileTransferResult(FileTransferDirection.Download, localEntryPath, remoteEntryPath, true, null));
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to download {Remote} -> {Local}", remoteEntryPath, localEntryPath);
                    results.Add(new FileTransferResult(FileTransferDirection.Download, localEntryPath, remoteEntryPath, false, ex.Message));
                }
            }
        }
    }

    private void EnsureRemoteDirectory(SftpClient client, string remoteFilePath)
    {
        var directory = GetRemoteDirectory(remoteFilePath);
        if (string.IsNullOrWhiteSpace(directory) || directory == "/")
        {
            return;
        }

        var segments = directory.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var current = directory.StartsWith("/") ? "/" : string.Empty;

        foreach (var segment in segments)
        {
            current = current == "/" ? current + segment : string.IsNullOrEmpty(current) ? segment : current + "/" + segment;
            if (!client.Exists(current))
            {
                client.CreateDirectory(current);
            }
        }
    }

    private static string? GetRemoteDirectory(string remoteFilePath)
    {
        if (string.IsNullOrWhiteSpace(remoteFilePath))
        {
            return null;
        }

        var lastSlash = remoteFilePath.LastIndexOf('/');
        if (lastSlash < 0)
        {
            return string.Empty;
        }

        if (lastSlash == 0)
        {
            return "/";
        }

        return remoteFilePath.Substring(0, lastSlash);
    }

    private static string CombineRemotePath(string basePath, string name)
    {
        if (string.IsNullOrEmpty(basePath) || basePath.EndsWith("/"))
        {
            return basePath + name;
        }

        return basePath + "/" + name;
    }

    private static string ResolveDownloadRoot(ConnectionOptions options, string? fingerprint)
    {
        var segment = !string.IsNullOrWhiteSpace(fingerprint)
            ? fingerprint
            : options.Host;

        segment = SanitizePathSegment(segment);

        var baseRoot = string.IsNullOrWhiteSpace(options.DownloadRoot)
            ? Path.Combine(AppContext.BaseDirectory, "vps")
            : Path.GetFullPath(options.DownloadRoot);

        Directory.CreateDirectory(baseRoot);

        var finalRoot = Path.Combine(baseRoot, segment);
        Directory.CreateDirectory(finalRoot);
        return finalRoot;
    }

    private static string SanitizePathSegment(string segment)
    {
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            segment = segment.Replace(invalid, '_');
        }

        return segment;
    }

    private static string? ExtractFingerprint(IReadOnlyList<ExecutedCommandResult> commandResults)
    {
        for (var i = commandResults.Count - 1; i >= 0; i--)
        {
            var output = commandResults[i].Output;
            if (!string.IsNullOrWhiteSpace(output))
            {
                return output.Trim();
            }
        }

        return null;
    }

    private SshClient CreateSshClient(ConnectionOptions options)
    {
        var password = NormalizeSecret(options);
        return new SshClient(options.Host, options.Port, options.Username, password);
    }

    private SftpClient CreateSftpClient(ConnectionOptions options)
    {
        var password = NormalizeSecret(options);
        return new SftpClient(options.Host, options.Port, options.Username, password);
    }

    private static string NormalizeSecret(ConnectionOptions options)
    {
        var secret = options.Password?.Trim();
        if (string.IsNullOrEmpty(secret))
        {
            throw new InvalidOperationException($"SSH password is required for host '{options.Host}'.");
        }

        return secret;
    }

    private bool TryConnect(
        SftpClient client,
        string host,
        string operation,
        List<FileTransferResult> results,
        IReadOnlyList<FileTransferDefinition> transfers,
        FileTransferDirection direction = FileTransferDirection.Upload)
    {
        try
        {
            client.Connect();
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to establish SFTP connection to {Host} for {Operation} operations.", host, operation);
            foreach (var transfer in transfers)
            {
                results.Add(new FileTransferResult(direction, transfer.LocalPath ?? string.Empty, transfer.RemotePath ?? string.Empty, false, ex.Message));
            }
            return false;
        }
    }

    private static void DisconnectQuietly(SftpClient client)
    {
        try
        {
            if (client.IsConnected)
            {
                client.Disconnect();
            }
        }
        catch
        {
            // ignore
        }
        finally
        {
            client.Dispose();
        }
    }
}

internal sealed record ExecutedCommandResult(string CommandText, int ExitStatus, string? ErrorOutput, string? Output);

internal sealed record FileTransferResult(
    FileTransferDirection Direction,
    string LocalPath,
    string RemotePath,
    bool Success,
    string? ErrorMessage);

internal enum FileTransferDirection
{
    Upload,
    Download
}

internal sealed record SshExecutionResult(
    bool Success,
    IReadOnlyList<ExecutedCommandResult> Commands,
    IReadOnlyList<FileTransferResult> Uploads,
    IReadOnlyList<FileTransferResult> Downloads,
    string? ErrorMessage,
    string? Fingerprint,
    string DownloadRoot);
