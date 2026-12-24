import {joinWatch} from "./watch.mjs";
export {WatchRoom} from "./watch.mjs";
const SUPABASE_URL="https://ewisgoljkhesdianufvl.supabase.co";const SUPABASE_KEY="sb_publishable_vkezi1jrUOqXUZUeuunThg_vDLXVkfk";
// Only the two anonymous aggregates are exposed. Never forward browser headers or parameters.
const queries = new Map([
  ["/api/overview", "visitor_stats?select=duos,place,samples,last_turn"],
  ["/api/rankings", "rpc/community_stats_v2"]
]);
export default {
  async fetch(request, env) {
    if(new URL(request.url).pathname==="/api/watch")return joinWatch(request,env);
    const path = queries.get(new URL(request.url).pathname);
    if (!path) return env.ASSETS.fetch(request);
    if (request.method !== "GET") return new Response(null, {status:405});
    const start = Date.now();
    const headers = {"Cache-Control":"no-store", "Content-Type":"application/json"};
    try {
      const res = await fetch(SUPABASE_URL + "/rest/v1/" + path, {
        method:path.startsWith("rpc/") ? "POST" : "GET",
        headers:{apikey:SUPABASE_KEY}, signal:AbortSignal.timeout(12000),
        cache:"no-store"
      });
      headers["Server-Timing"] = "db;dur=" + (Date.now() - start);
      if (res.ok) return new Response(res.body, {headers});
    } catch {}
    return new Response("null", {status:502,headers});
  }
};
