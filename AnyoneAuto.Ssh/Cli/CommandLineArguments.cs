using System;
using System.Collections.Generic;
using System.Globalization;

namespace AnyoneAuto.Ssh;

internal sealed class CommandLineArguments
{
    private CommandLineArguments()
    {
        Commands = new List<string>();
    }

    public string? Host { get; private set; }
    public int? Port { get; private set; }
    public string? Username { get; private set; }
    public string? Password { get; private set; }
    public TimeSpan? Timeout { get; private set; }
    public string? CommandsFile { get; private set; }
    public List<string> Commands { get; }
    public bool ShowHelp { get; private set; }
    public bool? PromptForMissingSecrets { get; private set; }

    public static CommandLineArguments Parse(string[] args)
    {
        var result = new CommandLineArguments();

        for (var i = 0; i < args.Length; i++)
        {
            var current = args[i];
            switch (current)
            {
                case "--host":
                    result.Host = ReadNext(args, ref i, current);
                    break;
                case "--port":
                    var portValue = ReadNext(args, ref i, current);
                    if (!int.TryParse(portValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedPort))
                    {
                        throw new ArgumentException($"Invalid port value '{portValue}'.");
                    }

                    result.Port = parsedPort;
                    break;
                case "--username":
                    result.Username = ReadNext(args, ref i, current);
                    break;
                case "--password":
                    result.Password = ReadNext(args, ref i, current);
                    break;
                case "--command":
                    result.Commands.Add(ReadNext(args, ref i, current));
                    break;
                case "--commands-file":
                    result.CommandsFile = ReadNext(args, ref i, current);
                    break;
                case "--timeout":
                    var timeoutValue = ReadNext(args, ref i, current);
                    if (!TimeSpan.TryParse(timeoutValue, CultureInfo.InvariantCulture, out var parsedTimeout))
                    {
                        throw new ArgumentException($"Invalid timeout value '{timeoutValue}'.");
                    }

                    result.Timeout = parsedTimeout;
                    break;
                case "--prompt":
                    result.PromptForMissingSecrets = true;
                    break;
                case "--no-prompt":
                    result.PromptForMissingSecrets = false;
                    break;
                case "--help":
                case "-h":
                    result.ShowHelp = true;
                    break;
                default:
                    throw new ArgumentException($"Unknown argument '{current}'.");
            }
        }

        return result;
    }

    private static string ReadNext(string[] args, ref int index, string name)
    {
        if (index + 1 >= args.Length)
        {
            throw new ArgumentException($"Missing value for {name}.");
        }

        index++;
        return args[index];
    }
}
