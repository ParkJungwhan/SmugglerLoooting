-- 생성한 로또 번호 저장 테이블
-- 누가(source/requesterid/requestername), 어느 회차용으로(lotteryid), 어떤 번호를 받았는지 기록하고
-- 추첨 결과가 lottery 테이블에 들어오면 서버가 대조 결과(matched/winrank)를 채운다.
-- 앱 계정(lottery)은 테이블 생성 권한이 없으므로 관리자 계정으로 1회 실행한다.

create table if not exists lotterypick (
    seq           bigint generated always as identity primary key,
    requestid     uuid        not null,   -- 한 번의 요청(여러 게임) 묶음
    lotteryid     integer     not null,   -- 대상 회차 (추첨 예정 회차)
    gameno        integer     not null,   -- 요청 안에서의 게임 순번
    num1          integer     not null,
    num2          integer     not null,
    num3          integer     not null,
    num4          integer     not null,
    num5          integer     not null,
    num6          integer     not null,
    source        varchar(16) not null,   -- 'telegram' | 'web'
    requesterid   varchar(64),            -- telegram: chat id
    requestername varchar(64),            -- telegram: username / web: 닉네임
    createdate    timestamp without time zone not null default now(),
    matched       integer,                -- 맞은 개수 (대조 전 null)
    winrank       integer,                -- 0: 낙첨, 1~5: 등수 (대조 전 null)
    checkdate     timestamp without time zone,   -- 당첨 대조 시각
    notifydate    timestamp without time zone    -- 텔레그램 당첨 알림 시각
);

create index if not exists ix_lotterypick_lotteryid on lotterypick (lotteryid);
create index if not exists ix_lotterypick_unchecked on lotterypick (lotteryid) where checkdate is null;

grant select, insert, update on lotterypick to lottery;

-- 당첨자 조회 예시
-- select lotteryid, winrank, matched, source, requesterid, requestername,
--        num1, num2, num3, num4, num5, num6, createdate
--   from lotterypick
--  where winrank between 1 and 5
--  order by lotteryid desc, winrank;
