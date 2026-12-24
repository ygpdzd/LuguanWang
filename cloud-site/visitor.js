// The static-only build and any failed edge request use the normal Supabase client.
async function communityData(key, direct) {
  const pending=window.communityStart?.[key];
  if(pending){
    delete window.communityStart[key];
    const rows=await pending;
    if(Array.isArray(rows))return rows;
  }
  if(!db)await new Promise(resolve=>window.addEventListener("DOMContentLoaded",resolve,{once:true}));
  return direct();
}
async function loadCommunity() {
  const panel = $("overview"), box = $("summary");
  panel.hidden = false;
  box.textContent = "正在读取统计…";
  $("solo").disabled = $("duo").disabled = true;
  try {
    let selected=false, data;
    function render(duos) {
      selected=duos;
      showRanks(duos);
      $("solo").setAttribute("aria-pressed", String(!duos));
      $("duo").setAttribute("aria-pressed", String(duos));
      if(!data)return;
      summary(duos);
    }
    function summary(duos){
      const modeRows=data.filter(row=>row.duos===duos);
      const total=modeRows.reduce((sum,row)=>sum+Number(row.samples),0);
      const last=Math.max(0,...modeRows.map(row=>Number(row.last_turn)));
      if (!total) {
        box.textContent = "近 30 天暂无" + (duos ? "双打" : "单打") + "战绩";
        return;
      }
      box.innerHTML='<div class="metrics"><div>战绩份数<strong>'+total.toLocaleString("zh-CN")+
        '</strong></div><div>最晚回合<strong>'+(last||"—")+
        '</strong></div><div>上榜英雄<strong id="heroCount">—</strong></div><div>上榜随从组合<strong id="pairCount">—</strong></div></div>';
    }
    $("solo").onclick = () => render(false);
    $("duo").onclick = () => render(true);
    $("solo").disabled = $("duo").disabled = false;
    render(false);
    data=await communityData("overview",()=>query(db.from("visitor_stats").select("duos,place,samples,last_turn")));
    if(!selected && data.length && data.every(row=>row.duos))render(true);
    else summary(selected);
    updateRankCounts();
  } catch {
    box.innerHTML = '社区统计暂时不可用。 <button>重试</button>';
    box.querySelector("button").onclick = loadCommunity;
  }
}
