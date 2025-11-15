namespace Tools.Telegram;

public sealed class TelegramOptions
{
    public bool Enabled { get; set; }
    public string? BotToken { get; set; }
    public string? ChatId { get; set; }
    public string? ParseMode { get; set; }
}
