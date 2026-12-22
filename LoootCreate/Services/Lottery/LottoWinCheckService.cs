using System.Text;
using LoootCreate.Services.DB;
using LoootCreate.Services.Telegram;
using Telegram.Bot;
using Telegram.Bot.Exceptions;

namespace LoootCreate.Services.Lottery;

/// <summary>
/// 주기적으로 당첨을 대조한다.
/// 1. 추첨 결과가 lottery 테이블에 들어온 회차의 미대조 번호를 채점 (웹/텔레그램 공통)
/// 2. 텔레그램으로 요청한 당첨자에게 당첨 메시지 발송
/// 추첨 결과를 가져오는 것은 기존 LottoManager가 하고, 여기서는 DB에 들어온 결과만 본다.
/// </summary>
public class LottoWinCheckService : BackgroundService
{
    private static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);

    private readonly LotteryPickDBManager pickDB;
    private readonly TelegramBotProvider provider;
    private readonly ILogger<LottoWinCheckService> logger;

    public LottoWinCheckService(LotteryPickDBManager pickDB, TelegramBotProvider provider, ILogger<LottoWinCheckService> logger)
    {
        this.pickDB = pickDB;
        this.provider = provider;
        this.logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(FirstDelay, stoppingToken);

            using var timer = new PeriodicTimer(Interval);
            do
            {
                try
                {
                    await CheckAndNotifyAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "당첨 대조 실패");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // 서버 종료
        }
    }

    private async Task CheckAndNotifyAsync(CancellationToken ct)
    {
        int checkedCount = await pickDB.CheckWinsAsync(ct);
        if (checkedCount > 0) logger.LogInformation("당첨 대조 완료: {Count}게임", checkedCount);

        var bot = provider.Client;
        if (bot == null) return;

        var wins = await pickDB.GetPendingTelegramWinsAsync(ct);

        // 같은 사람의 같은 회차 당첨은 메시지 하나로 묶는다.
        foreach (var group in wins.GroupBy(w => (w.RequesterId, w.LotteryId)))
        {
            if (false == long.TryParse(group.Key.RequesterId, out long chatId)) continue;

            try
            {
                await bot.SendMessage(chatId, FormatWinMessage(group.Key.LotteryId, group), cancellationToken: ct);
                logger.LogInformation("당첨 알림 발송 [{ChatId}] {DrawNo}회 {Count}게임", chatId, group.Key.LotteryId, group.Count());
            }
            catch (ApiRequestException ex)
            {
                // 봇 차단 등 다시 보내도 안 되는 경우: 기록만 남기고 재시도하지 않는다.
                logger.LogWarning(ex, "당첨 알림 발송 불가 [{ChatId}]", chatId);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // 네트워크 등 일시 오류: 다음 주기에 다시 시도
                logger.LogError(ex, "당첨 알림 발송 실패 [{ChatId}]", chatId);
                continue;
            }

            await pickDB.MarkNotifiedAsync(group.Select(w => w.Seq), ct);
        }
    }

    private static string FormatWinMessage(int drawNo, IEnumerable<LotteryPickWin> wins)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"🎉 제 {drawNo}회 로또 당첨!");

        foreach (var w in wins)
            sb.AppendLine($"{w.WinRank}등 ({w.Matched}개 일치): {w.Num1}, {w.Num2}, {w.Num3}, {w.Num4}, {w.Num5}, {w.Num6}");

        return sb.ToString();
    }
}
