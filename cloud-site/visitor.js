async function loadCommunity() {
  const panel = $("community"), box = $("summary");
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
      const counts = Array(duos ? 4 : 8).fill(0);
      let last = 0;
      for (const row of data) {
        if (row.duos !== duos) continue;
        counts[row.place - 1] = Number(row.samples);
        last = Math.max(last, Number(row.last_turn));
      }
      const total = counts.reduce((sum, n) => sum + n, 0);
      if (!total) {
        box.textContent = "近 30 天暂无" + (duos ? "双打" : "单打") + "战绩";
        return;
      }
      const average = counts.reduce((sum, n, i) => sum + n * (i + 1), 0) / total;
      const percent = n => (100 * n / total).toFixed(1) + "%";
      const metrics = [["战绩份数", total.toLocaleString("zh-CN")], ["吃鸡率", percent(counts[0])],
        ["平均名次", average.toFixed(2)], ["最晚回合", last || "—"]];
      box.innerHTML = '<div class="metrics">' + metrics.map(([k,v]) =>
        '<div>' + k + '<strong>' + v + '</strong></div>').join("") +
        '</div><h2>名次分布</h2>' + counts.map((n,i) =>
          '<div class="rank-row"><span>#' + (i+1) + '</span><div><i style="width:' +
          percent(n) + '"></i></div><span>' + n.toLocaleString("zh-CN") + '</span><span>' +
          percent(n) + '</span></div>').join("");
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
