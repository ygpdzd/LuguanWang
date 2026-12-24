async function loadCommunity() {
  const panel = $("overview"), box = $("summary");
  panel.hidden = false;
  box.textContent = "正在读取统计…";
  $("solo").disabled = $("duo").disabled = true;
  try {
    const {data, error} = await db.from("visitor_stats")
      .select("duos,place,samples,last_turn").abortSignal(AbortSignal.timeout(10000));
    if (error) throw error;
    function render(duos) { showRanks(duos);
      $("solo").setAttribute("aria-pressed", String(!duos));
      $("duo").setAttribute("aria-pressed", String(duos));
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
    render(data.length > 0 && data.every(row => row.duos));
  } catch {
    box.innerHTML = '社区统计暂时不可用。 <button>重试</button>';
    box.querySelector("button").onclick = loadCommunity;
  }
}
