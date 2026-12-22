using Dapper;
using LoootCreate.Models;
using LoootCreate.Services.Lottery;
using Npgsql;

namespace LoootCreate.Services.DB;

/// <summary>당첨된 게임 1건 (lotterypick 조회용)</summary>
public class LotteryPickWin
{
    public long Seq { get; set; }
    public int LotteryId { get; set; }
    public int GameNo { get; set; }
    public int Num1 { get; set; }
    public int Num2 { get; set; }
    public int Num3 { get; set; }
    public int Num4 { get; set; }
    public int Num5 { get; set; }
    public int Num6 { get; set; }
    public int Matched { get; set; }
    public int WinRank { get; set; }
    public string RequesterId { get; set; } = string.Empty;
}

/// <summary>
/// 생성한 번호(lotterypick) 저장 / 당첨 대조.
/// 웹 요청이 동시에 들어오므로 공용 DBConnection을 쓰지 않고 호출마다 커넥션(풀)을 연다.
/// </summary>
public class LotteryPickDBManager
{
    private const string InsertSql =
        "insert into lotterypick " +
        "(requestid, lotteryid, gameno, num1, num2, num3, num4, num5, num6, source, requesterid, requestername) values " +
        "(@RequestId, @DrawNo, @GameNo, @Num1, @Num2, @Num3, @Num4, @Num5, @Num6, @Source, @RequesterId, @RequesterName)";

    // 추첨 결과(lottery)가 들어온 회차 중 아직 대조하지 않은 번호를 채점한다.
    private const string CheckWinsSql = """
        with r as (
            select p.seq, m.matched,
                   l.bonusnum in (p.num1, p.num2, p.num3, p.num4, p.num5, p.num6) as bonus
              from lotterypick p
              join lottery l on l.lotteryid = p.lotteryid
             cross join lateral (
                   select count(*)::int as matched
                     from unnest(array[p.num1, p.num2, p.num3, p.num4, p.num5, p.num6]) n
                    where n in (l.num1, l.num2, l.num3, l.num4, l.num5, l.num6)) m
             where p.checkdate is null
        )
        update lotterypick p
           set matched = r.matched,
               winrank = case when r.matched = 6 then 1
                              when r.matched = 5 and r.bonus then 2
                              when r.matched = 5 then 3
                              when r.matched = 4 then 4
                              when r.matched = 3 then 5
                              else 0 end,
               checkdate = now()
          from r
         where r.seq = p.seq
        """;

    private const string PendingTelegramWinsSql = """
        select seq, lotteryid, gameno, num1, num2, num3, num4, num5, num6, matched, winrank, requesterid
          from lotterypick
         where winrank between 1 and 5
           and source = 'telegram'
           and requesterid is not null
           and notifydate is null
         order by requesterid, lotteryid, winrank, gameno
        """;

    /// <summary>요청 1건의 모든 게임을 한 트랜잭션으로 저장. 실패 시 예외.</summary>
    public async Task InsertPicksAsync(LottoResult result, LottoRequester requester, CancellationToken ct)
    {
        var rows = result.Games.Select(g => new
        {
            result.RequestId,
            result.DrawNo,
            GameNo = g.No,
            Num1 = g.Numbers[0],
            Num2 = g.Numbers[1],
            Num3 = g.Numbers[2],
            Num4 = g.Numbers[3],
            Num5 = g.Numbers[4],
            Num6 = g.Numbers[5],
            requester.Source,
            RequesterId = requester.Id,
            RequesterName = requester.Name
        });

        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
        await conn.OpenAsync(ct);

        await using var tx = await conn.BeginTransactionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(InsertSql, rows, tx, cancellationToken: ct));
        await tx.CommitAsync(ct);
    }

    /// <summary>미대조 번호 채점. 채점한 게임 수를 반환.</summary>
    public async Task<int> CheckWinsAsync(CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
        return await conn.ExecuteAsync(new CommandDefinition(CheckWinsSql, cancellationToken: ct));
    }

    /// <summary>당첨됐지만 아직 알리지 않은 텔레그램 요청분.</summary>
    public async Task<List<LotteryPickWin>> GetPendingTelegramWinsAsync(CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
        var rows = await conn.QueryAsync<LotteryPickWin>(new CommandDefinition(PendingTelegramWinsSql, cancellationToken: ct));
        return rows.AsList();
    }

    public async Task MarkNotifiedAsync(IEnumerable<long> seqs, CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
        await conn.ExecuteAsync(new CommandDefinition(
            "update lotterypick set notifydate = now() where seq = any(@Seqs)",
            new { Seqs = seqs.ToArray() }, cancellationToken: ct));
    }
}
