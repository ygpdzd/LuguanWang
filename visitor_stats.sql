-- Run once in Supabase SQL Editor after supabase_schema.sql.
-- Fixed groups only. No direct grants on games, plays or public_games.
begin;
create or replace view public.visitor_stats
with (security_barrier = true) as
select duos, place, count(*) as samples, max(turns) as last_turn
from public.games
where started_at >= now() - interval '30 days' and started_at <= now()
  and payload->>'final' = 'true'
  and hero not in ('', '?')
  and place between 1 and (case when duos then 4 else 8 end)
group by duos, place;
revoke all on public.visitor_stats from public, anon, authenticated;
grant select on public.visitor_stats to anon, authenticated;
commit;
