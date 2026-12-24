-- Supabase SQL Editor. Read-only aggregate of the last 30 days.
begin;
create or replace function public.community_rankings()
returns jsonb language sql stable security definer set search_path = '' as $$
with matches as materialized (
  select id, duos, place, regexp_replace(hero,'_SKIN_[A-Za-z0-9_]+$','') as hero, payload
  from public.games
  where started_at between now()-interval '30 days' and now()
    and payload->>'final'='true' and hero ~ '^(BG|TB_)[A-Za-z0-9_]*HERO_[0-9]+(_SKIN_[A-Za-z0-9_]+)?$'
    and place between 1 and (case when duos then 4 else 8 end)
), units as materialized (
  select distinct g.id,g.duos,g.place,regexp_replace(m->>'CardId','_G$','') as card
  from matches g
  cross join lateral (select g.payload->'turns'->-1 as t) last_round
  cross join lateral jsonb_array_elements(case when jsonb_typeof(t->'Opening')='array'
    then t->'Opening' else '[]' end) p
  cross join lateral jsonb_array_elements(case when jsonb_typeof(p->'Board')='array'
    then p->'Board' else '[]' end) m
  where p->>'Local'='true' and coalesce(p->>'Teammate','false')='false'
    and (not g.duos or (g.payload->>'seatAware'='true' and g.payload->>'localPlayerId'=p->>'PlayerId' and p->>'PlayerId' ~ '^[1-9][0-9]*$'))
    and m->>'CardId' ~ '^[A-Za-z0-9_]{2,64}$'
), entries as (
  select duos,place,hero as first_id,null::text as second_id from matches
  union all
  select a.duos,a.place,a.card,b.card from units a join units b on a.id=b.id and a.card<b.card
), totals as (
  select duos,first_id,second_id,count(*) as samples,count(*) filter(where place=1) as wins,
    count(*) filter(where place<=case when duos then 2 else 4 end) as top_half,
    round(avg(place),2) as avg_place
  from entries group by duos,first_id,second_id having count(*)>=2
), ranked as (
  select *,row_number() over(partition by duos,(second_id is null) order by samples desc,avg_place,first_id,second_id) as num
  from totals
)
select coalesce(jsonb_agg(to_jsonb(ranked)-'num'),'[]'::jsonb) from ranked where num<=150;
$$;
revoke all on function public.community_rankings() from public;
grant execute on function public.community_rankings() to anon,authenticated;
commit;
