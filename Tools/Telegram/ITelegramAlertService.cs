using System.Threading;
using System.Threading.Tasks;

namespace Tools.Telegram;

public interface ITelegramAlertService
{
    Task SendMessageAsync(string message, CancellationToken cancellationToken = default);
    Task SendMessageAsync(string message, string? overrideChatId, CancellationToken cancellationToken = default);
}
