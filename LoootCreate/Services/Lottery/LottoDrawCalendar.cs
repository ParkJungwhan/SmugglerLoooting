namespace LoootCreate.Services.Lottery;

/// <summary>
/// 지금 생성하는 번호가 어느 회차용인지 계산.
/// 로또 6/45는 1회(2002-12-07 토) 이후 매주 토요일 추첨, 판매 마감은 토요일 20:00(KST).
/// DB의 최신 회차 갱신 시점과 무관하게 날짜만으로 구한다.
/// </summary>
public static class LottoDrawCalendar
{
    private static readonly DateTime FirstDrawClose = new(2002, 12, 7, 20, 0, 0);
    private static readonly TimeZoneInfo Kst = TimeZoneInfo.FindSystemTimeZoneById("Asia/Seoul");

    public static int TargetDrawNo(DateTime utcNow)
    {
        DateTime kstNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, Kst);

        // 마감 전이면 이번 주 회차, 마감을 넘겼으면 다음 회차
        double weeks = (kstNow - FirstDrawClose).TotalDays / 7;
        return Math.Max(1, (int)Math.Ceiling(weeks) + 1);
    }
}
