using Telegram.Bot;
using Telegram.Bot.Types.Enums;

namespace TelegramBotClient.Extensions;

public static class BotExtensions
{
    public static Task SendTextAsync(
        this ITelegramBotClient bot,
        long chatId,
        string text,
        CancellationToken ct = default)
        => bot.SendMessage(chatId, text, parseMode: ParseMode.Html, cancellationToken: ct);

    public static Task SendHtmlAsync(
        this ITelegramBotClient bot,
        long chatId,
        string html,
        CancellationToken ct = default)
        => bot.SendMessage(chatId, html, parseMode: ParseMode.Html, cancellationToken: ct);

    public static Task SendErrorAsync(
        this ITelegramBotClient bot,
        long chatId,
        CancellationToken ct = default)
        => bot.SendMessage(
            chatId,
            "Kechirasiz, xato yuz berdi. Iltimos, keyinroq urinib ko'ring.",
            cancellationToken: ct);
}
