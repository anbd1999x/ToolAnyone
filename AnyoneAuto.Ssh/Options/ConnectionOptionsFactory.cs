using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AnyoneAuto.Ssh;

internal sealed class ConnectionOptionsFactory
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<ConnectionOptionsFactory> _logger;
    private readonly SshSettings _sshSettings;

    public ConnectionOptionsFactory(
        IConfiguration configuration,
        ILogger<ConnectionOptionsFactory> logger,
        IOptions<SshSettings> sshOptions)
    {
        _configuration = configuration;
        _logger = logger;
        _sshSettings = sshOptions.Value;
    }

    public ConnectionOptions Create(string[] args, bool requireHost = true)
    {
        var commandLine = CommandLineArguments.Parse(args);

        if (commandLine.ShowHelp)
        {
            UsageWriter.Print();
            Environment.Exit(0);
        }

        var host = FirstNonEmpty(commandLine.Host, _sshSettings.Host, _configuration["SSH_HOST"]);
        var port = commandLine.Port ?? _sshSettings.Port ?? ParsePort(_configuration["SSH_PORT"]) ?? ConnectionOptions.DefaultPort;
        var username = FirstNonEmpty(commandLine.Username, _sshSettings.Username, _configuration["SSH_USERNAME"]);
        var password = FirstNonEmpty(commandLine.Password, _sshSettings.Password, _configuration["SSH_PASSWORD"]);
        var timeout = commandLine.Timeout
            ?? _sshSettings.CommandTimeout
            ?? ParseTimeout(_configuration["SSH_TIMEOUT"])
            ?? ConnectionOptions.DefaultCommandTimeout;

        var commandResolution = ResolveCommands(commandLine);
        var commands = commandResolution.Commands;
        if (commands.Count > 0 && !string.IsNullOrWhiteSpace(commandResolution.Source))
        {
            _logger.LogInformation("Loaded {Count} SSH command(s) from {Source}.", commands.Count, commandResolution.Source);
        }

        if (string.IsNullOrWhiteSpace(host) && requireHost)
        {
            throw new InvalidOperationException("SSH host must be provided when Google Sheets does not supply one.");
        }

        if (string.IsNullOrWhiteSpace(username))
        {
            username = _sshSettings.Username ?? _configuration["SSH_USERNAME"] ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            password = _sshSettings.Password ?? _configuration["SSH_PASSWORD"] ?? string.Empty;
        }

        host ??= string.Empty;
        username ??= string.Empty;

        var uploads = NormalizeTransfers(_sshSettings.Uploads);
        var downloads = NormalizeTransfers(_sshSettings.Downloads);
        var downloadRoot = NormalizeDownloadRoot(_sshSettings.DownloadRoot ?? _configuration["SSH_DOWNLOAD_ROOT"]);

        return new ConnectionOptions(
            Host: host,
            Port: port,
            Username: username,
            Password: password!,
            Commands: commands,
            CommandTimeout: timeout,
            Uploads: uploads,
            Downloads: downloads,
            DownloadFolders: NormalizeFolderTransfers(_sshSettings.DownloadFolders),
            DownloadRoot: downloadRoot);
    }

    private CommandResolution ResolveCommands(CommandLineArguments commandLine)
    {
        if (commandLine.Commands.Count > 0)
        {
            return new CommandResolution(Normalize(commandLine.Commands), "command line");
        }

        var candidateFiles = new[]
        {
            commandLine.CommandsFile,
            _configuration["SSH_COMMANDS_FILE"],
            _sshSettings.CommandsFile
        };

        foreach (var file in candidateFiles)
        {
            if (string.IsNullOrWhiteSpace(file))
            {
                continue;
            }

            var commandsFromFile = FileCommandReader.Read(file);
            if (commandsFromFile.Count > 0)
            {
                return new CommandResolution(Normalize(commandsFromFile), file);
            }
        }

        if (_sshSettings.Commands is { Count: > 0 })
        {
            return new CommandResolution(Normalize(_sshSettings.Commands), "appsettings: Ssh.Commands");
        }

        var commandsFromEnvironment = _configuration["SSH_COMMANDS"];
        if (!string.IsNullOrWhiteSpace(commandsFromEnvironment))
        {
            var splitCommands = CommandSplitter.FromDelimitedString(commandsFromEnvironment);
            var normalized = Normalize(splitCommands);
            if (normalized.Count > 0)
            {
                return new CommandResolution(normalized, "environment variable SSH_COMMANDS");
            }
        }

        return new CommandResolution(new List<string>(), null);
    }

    private static List<string> Normalize(IEnumerable<string> commands)
        => commands
            .Select(command => command.Trim())
            .Where(command => !string.IsNullOrWhiteSpace(command))
            .ToList();

    private static string? FirstNonEmpty(params string?[] values)
        => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private static int? ParsePort(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        throw new ArgumentException($"Invalid port value '{value}'.");
    }

    private static TimeSpan? ParseTimeout(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        throw new ArgumentException($"Invalid timeout value '{value}'.");
    }

    private static string? NormalizeDownloadRoot(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return Path.IsPathRooted(trimmed)
            ? Path.GetFullPath(trimmed)
            : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, trimmed));
    }

    private static List<FileTransferFolderDefinition> NormalizeFolderTransfers(IEnumerable<FileTransferFolderDefinition>? transfers)
    {
        if (transfers is null)
        {
            return new List<FileTransferFolderDefinition>();
        }

        return transfers
            .Where(transfer =>
                !string.IsNullOrWhiteSpace(transfer.RemotePath) &&
                !string.IsNullOrWhiteSpace(transfer.LocalPath))
            .Select(transfer => new FileTransferFolderDefinition
            {
                RemotePath = transfer.RemotePath!.Trim(),
                LocalPath = transfer.LocalPath!.Trim()
            })
            .ToList();
    }

    private static List<FileTransferDefinition> NormalizeTransfers(IEnumerable<FileTransferDefinition>? transfers)
    {
        if (transfers is null)
        {
            return new List<FileTransferDefinition>();
        }

        return transfers
            .Where(transfer =>
                !string.IsNullOrWhiteSpace(transfer.LocalPath) &&
                !string.IsNullOrWhiteSpace(transfer.RemotePath))
            .Select(transfer => new FileTransferDefinition
            {
                LocalPath = transfer.LocalPath!.Trim(),
                RemotePath = transfer.RemotePath!.Trim()
            })
            .ToList();
    }

    private sealed record CommandResolution(List<string> Commands, string? Source);
}
