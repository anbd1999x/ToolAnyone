using System;

namespace AnyoneAuto.Ssh;

internal static class UsageWriter
{
    public static void Print()
    {
        Console.WriteLine("Usage: AnyoneAuto.Ssh --host <host> --username <username> [options] --command <command> [--command <command>...]");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine("  --host <value>           SSH server host name or IP address");
        Console.WriteLine("  --port <value>           SSH server port (default 22)");
        Console.WriteLine("  --username <value>       SSH username");
        Console.WriteLine("  --password <value>       SSH password (prompted if omitted)");
        Console.WriteLine("  --command <value>        Command to execute (may be supplied multiple times)");
        Console.WriteLine("  --commands-file <path>   Path to file that lists commands (one per line)");
        Console.WriteLine("  --timeout <value>        Command timeout as a TimeSpan (e.g. 00:01:00)");
        Console.WriteLine("  --prompt                 Force prompting for missing secrets");
        Console.WriteLine("  --no-prompt              Disable prompting for missing secrets");
        Console.WriteLine("  -h, --help               Show this help message");
        Console.WriteLine();
        Console.WriteLine("Configuration:");
        Console.WriteLine("  Values can also be supplied via appsettings.json or environment variables (SSH_HOST, SSH_PORT, SSH_USERNAME, SSH_PASSWORD, SSH_COMMANDS, SSH_COMMANDS_FILE, SSH_TIMEOUT).");
    }
}
