-- 炉管王 数据共建 · Supabase 建表脚本
-- 用法：Supabase 控制台 → SQL Editor → 粘贴全文 → Run
-- 只需执行一次。表结构变更时再追加迁移脚本。

-- ── 对局表：一局一行，payload 保留完整原始 JSON（与本地 games/*.json 相同）─────────
create table if not exists public.games (
    id            uuid primary key default gen_random_uuid(),
    user_id       uuid not null default auth.uid() references auth.users(id) on delete cascade,
    started_at    timestamptz not null,
    hero          text not null default '',
    duos          boolean not null default false,
    place         int not null default 0,
    tier          int not null default 0,
    turns         int not null default 0,
    payload       jsonb not null default '{}',
    uploaded_at   timestamptz not null default now(),
    unique (user_id, started_at)          -- 断网补传 / 重传按 (人, 开局时间) 幂等去重
);

-- ── 打牌明细表：每张牌一行（打出/卖出/施放/金化），跨局分析用 ─────────────────────
create table if not exists public.plays (
    ord       int not null,               -- 局内顺序号
    turn      int not null,               -- 招募回合
    action    text not null,              -- played | sold | cast | golden
    card_id   text not null,
    cost      int not null default 0,
    game_id   uuid not null references public.games(id) on delete cascade,
    user_id   uuid not null default auth.uid() references auth.users(id) on delete cascade,
    primary key (game_id, ord)
);

create index if not exists plays_card_idx   on public.plays (card_id, action);
create index if not exists plays_user_idx   on public.plays (user_id, game_id);
create index if not exists games_time_idx   on public.games (started_at desc);
create index if not exists games_hero_idx   on public.games (hero);

-- ── 行级权限：每个人只能写自己的行、只能读自己的行 ─────────────────────────────────
alter table public.games enable row level security;
alter table public.plays enable row level security;

drop policy if exists "games own insert" on public.games;
create policy "games own insert" on public.games
    for insert to authenticated with check (auth.uid() = user_id);

drop policy if exists "games own update" on public.games;
create policy "games own update" on public.games
    for update to authenticated using (auth.uid() = user_id) with check (auth.uid() = user_id);

drop policy if exists "games own read" on public.games;
create policy "games own read" on public.games
    for select to authenticated using (auth.uid() = user_id);

drop policy if exists "games own delete" on public.games;
create policy "games own delete" on public.games
    for delete to authenticated using (auth.uid() = user_id);

drop policy if exists "plays own insert" on public.plays;
create policy "plays own insert" on public.plays
    for insert to authenticated with check (auth.uid() = user_id);

drop policy if exists "plays own update" on public.plays;
create policy "plays own update" on public.plays
    for update to authenticated using (auth.uid() = user_id) with check (auth.uid() = user_id);

drop policy if exists "plays own read" on public.plays;
create policy "plays own read" on public.plays
    for select to authenticated using (auth.uid() = user_id);

drop policy if exists "plays own delete" on public.plays;
create policy "plays own delete" on public.plays
    for delete to authenticated using (auth.uid() = user_id);

-- ── 全服统计视图：只暴露聚合数字，看不到任何人的原始记录 ─────────────────────────
-- 视图默认以属主权限运行，可以越过上面的行级权限，所以普通用户只能拿到这里给出的数字。
drop view if exists public.server_stats;
create view public.server_stats as
select
    hero,
    duos,
    count(*)                              as games,
    round(avg(place)::numeric, 2)         as avg_place,
    count(*) filter (where place = 1)     as first_places,
    round(avg(turns)::numeric, 1)         as avg_turns
from public.games
group by hero, duos;

grant select on public.server_stats to authenticated;
