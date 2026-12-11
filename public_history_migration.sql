-- Explicit opt-in public history. Run once in Supabase SQL Editor after supabase_schema.sql.
-- Public rows contain only the consenting player's own actions and result; the private
-- games.payload continues to hold full local history under owner-only RLS.
create table if not exists public.public_games (
    user_id uuid not null default auth.uid() references auth.users(id) on delete cascade,
    started_at timestamptz not null,
    alias text not null,
    payload jsonb not null,
    primary key (user_id, started_at),
    check (length(alias) between 1 and 40)
);

create index if not exists public_games_alias_idx on public.public_games (alias, started_at desc);
alter table public.public_games enable row level security;

drop policy if exists "public games owner insert" on public.public_games;
create policy "public games owner insert" on public.public_games
    for insert to authenticated with check (auth.uid() = user_id);
drop policy if exists "public games owner update" on public.public_games;
create policy "public games owner update" on public.public_games
    for update to authenticated using (auth.uid() = user_id)
    with check (auth.uid() = user_id);
drop policy if exists "public games owner delete" on public.public_games;
create policy "public games owner delete" on public.public_games
    for delete to authenticated using (auth.uid() = user_id);
drop policy if exists "public games signed-in read" on public.public_games;
create policy "public games signed-in read" on public.public_games
    for select to authenticated using (true);

grant select, insert, update, delete on public.public_games to authenticated;
