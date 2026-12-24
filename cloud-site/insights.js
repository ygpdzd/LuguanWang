let rankings;
async function fetchRanks(){
  try{return {rows:await communityData("rankings",()=>query(db.rpc("community_stats_v2"))),modern:true}}
  catch(error){
    if(error.code!=="PGRST202"&&error.code!=="42883")throw error;
    const old=await query(db.rpc("community_rankings"));
    return {rows:old.map(r=>({...r,kind:r.second_id?"pair":"hero",label:[r.first_id,r.second_id].filter(Boolean).join(",")})),modern:false};
  }
}
function updateRankCounts(){
  const root=$("ranks");
  if($("heroCount"))$("heroCount").textContent=root.dataset.heroes??"—";
  if($("pairCount"))$("pairCount").textContent=root.dataset.pairs??"—";
}
let rankKind="hero",rankMin=2;
async function showRanks(duos){
  const root=$("ranks"),mode=String(duos);
  root.dataset.mode=mode;
  delete root.dataset.heroes;
  delete root.dataset.pairs;
  root.hidden=false;
  root.textContent="正在读取排行…";
  try{
    const {rows,modern}=await (rankings??=fetchRanks());
    if(root.dataset.mode!==mode)return;
    const data=rows.filter(r=>r.duos===duos);
    const of=k=>data.filter(r=>r.kind===k);
    root.dataset.heroes=of("hero").length;
    root.dataset.pairs=of("pair").length;
    updateRankCounts();
    const kinds={hero:"英雄",board:"完整阵容",pair:"核心组合",tribe:"种族",card:"卡牌"};
    const descriptions={
      hero:"合并同一英雄的不同皮肤。",
      board:"相同随从和数量归为一队，忽略站位和金色。",
      pair:"两种随从同场，每份战绩只计一次。",
      tribe:"至少 3 个同族随从且数量最多。并列各计一次，双种族分别计，全种族不计。",
      card:"选取率 = 本人购买数 / 普通商店实际观测数，冻结不重复。上场率和胜率按末回合阵容统计。"
    };
    const meta=new Map(catalog.map(c=>[c[0],c]));
    const threshold=duos?"前二":"前四";
    root.innerHTML='<div class="bar">'+Object.entries(kinds).map(([k,v])=>'<button data-kind="'+k+'">'+v+'</button>').join("")+
      '<select class="push" aria-label="最低样本">'+[2,5,10,30,100].map(n=>'<option value="'+n+'">至少 '+n+' 份</option>').join("")+'</select><select aria-label="排序"></select></div>'+
      '<div class="bar" hidden><input type="search" placeholder="搜索随从" aria-label="搜索随从"><select aria-label="星级"><option value="">全部星级</option>'+Array.from({length:7},(_,i)=>'<option value="'+(i+1)+'">'+(i+1)+' 星</option>').join("")+'</select></div><details class="method"><summary>统计口径</summary><small></small></details><div class="entries"></div><button hidden>展开更多</button>';
    const [minimum,sort,tier]=root.querySelectorAll("select"),search=root.querySelector("input"),more=root.lastElementChild;
    minimum.value=rankMin;
    let count=10;
    const pct=(a,b)=>b?(100*a/b).toFixed(1)+"%":"—";
    let requestedNames=false;
    function draw(){
      const card=rankKind==="card",legacy=!modern&&!["hero","pair"].includes(rankKind);
      const tip=root.querySelector("small");
      tip.textContent="胜率按"+threshold+"计算 · "+descriptions[rankKind]+
        (rankKind==="hero"?"":" 仅取本人末回合开战阵容，旧单打取首次战斗快照。")+
        (card?" 缺少观测或样本不足显示 —。":"")+" 样本较少时排名波动大。";
      const score=r=>({win:r.top_half/r.samples,first:r.wins/r.samples,avg:r.samples?-r.avg_place:NaN,n:r.samples,pick:r.picked/r.seen,rate:r.samples?r.samples/r.boards:NaN})[sort.value]??NaN;
      const list=of(rankKind).map(r=>({...r,...(r.samples>=rankMin?{}:{samples:null,top_half:null,wins:null,avg_place:null}),...(r.observed>=rankMin?{}:{seen:null,picked:null})}))
        .filter(r=>(r.samples||r.seen)&&(!card||((!tier.value||meta.get(r.label)?.[2]===+tier.value)&&(meta.get(r.label)?.[1]||title(r.label)).includes(search.value.trim()))))
        .sort((a,b)=>(Number.isFinite(score(b))?score(b):-100)-(Number.isFinite(score(a))?score(a):-100)||b.samples-a.samples||b.seen-a.seen||a.label.localeCompare(b.label));
      if(!requestedNames && rankKind!=="tribe" && list.slice(0,count).some(r=>r.label.split(",").some(id=>!meta.has(id)))){
        requestedNames=true;
        loadNames().then(()=>{if(root.contains(more))draw()});
      }
      root.querySelector(".entries").innerHTML=list.slice(0,count).map((r,i)=>{
        const ids=r.label.split(","),race=rankKind==="tribe",unit=meta.get(r.label);
        const name=race?tribes[r.label]||r.label:ids.map(id=>meta.get(id)?.[1]||title(id)).join(" · ");
        const detail=r.samples?r.samples+" 份 · 均排 "+r.avg_place+" · 吃鸡 "+pct(r.wins,r.samples):"末回合样本不足";
        return '<div class="rankrow"><b>'+(i+1)+'</b><div class="rankname">'+(race?"":'<div>'+ids.map(id=>'<button class="rankPic" data-open="'+esc(id)+'" aria-label="查看'+esc(meta.get(id)?.[1]||title(id))+'">'+portrait(id)+'</button>').join("")+'</div>')+'<div>'+esc(name)+(card&&unit?' · '+unit[2]+' 星':'')+'<small>'+detail+'</small></div></div>'+
          (card?'<div>选取 '+pct(r.picked,r.seen)+'<small>'+(r.seen?r.picked+'/'+r.seen+' 次':'暂无有效观测')+' · 上场 '+pct(r.samples,r.boards)+'</small></div>':'')+
          '<div class="success">胜率 '+pct(r.top_half,r.samples)+'<small>'+threshold+' '+(r.samples?r.top_half+'/'+r.samples:'—')+'</small><meter min="0" max="1" value="'+(r.samples?r.top_half/r.samples:0)+'"></meter></div></div>';
      }).join("")||(legacy?"该榜单等待云端统计升级。":rankKind==="board"?"暂无重复达到门槛的完整阵容，可查看核心组合。":"暂无符合筛选条件的样本。");
      more.hidden=list.length<=count;
    }
    function choose(k){
      rankKind=k;count=10;
      for(const b of root.querySelectorAll("[data-kind]"))b.setAttribute("aria-pressed",String(b.dataset.kind===k));
      search.parentElement.hidden=k!=="card";
      sort.innerHTML=(k==="card"?'<option value="pick">选取率</option><option value="rate">上场率</option>':'')+
        '<option value="win">胜率</option><option value="first">吃鸡率</option><option value="avg">平均名次</option><option value="n">战绩份数</option>';
      draw();
    }
    for(const b of root.querySelectorAll("[data-kind]"))b.onclick=()=>choose(b.dataset.kind);
    minimum.onchange=sort.onchange=tier.onchange=search.oninput=()=>{rankMin=Number(minimum.value);count=10;draw()};
    more.onclick=()=>{count+=10;draw()};
    choose(rankKind);
  }catch{
    rankings=null;
    if(root.dataset.mode!==mode)return;
    root.innerHTML='排行暂时不可用。 <button>重试</button>';
    root.lastElementChild.onclick=()=>showRanks(duos);
  }
}

function ratingPlot(panel,rows){
  const games=rows.slice(0,30).reverse();
  const values=games.map(g=>g.after??(g.before!=null&&g.change!=null?Number(g.before)+Number(g.change):null));
  const valid=values.filter(Number.isFinite);
  if(!valid.length)return;
  const low=Math.min(...valid),high=Math.max(...valid);
  const chart=document.createElement("section");
  const y=v=>high===low?50:90-(v-low)*80/(high-low);
  const x=i=>100*(i+.5)/values.length;
  let line="",buttons="";
  values.forEach((v,i)=>{
    if(!Number.isFinite(v))return;
    line+=(Number.isFinite(values[i-1])?"L":"M")+x(i)+" "+y(v);
    buttons+='<button data-pos="'+i+'" aria-label="赛后 '+v+' 分，打开对局" style="left:'+x(i)+'%;top:'+y(v)+'%"></button>';
  });
  chart.innerHTML='<div class="bar"><h2>积分走势</h2><small>近 '+games.length+' 局 · 缺失处断开</small><span class="push"></span></div><div class="plot"><svg viewBox="0 0 100 100" preserveAspectRatio="none"><path d="'+line+'" fill="none" stroke="#e4c38c" stroke-width="2" vector-effect="non-scaling-stroke"/></svg>'+buttons+'</div>';
  const points=chart.querySelectorAll("button");
  points.forEach(b=>{
    const i=Number(b.dataset.pos),g=games[i];
    b.onfocus=b.onmouseenter=()=>{
      chart.querySelector("span").textContent=dateText(g).slice(0,10)+" · "+title(g.hero)+" · "+values[i]+" 分 ("+signed(delta(g))+")";
      points.forEach(p=>p.classList.toggle("picked",p===b));
    };
    b.onclick=()=>openGame(g,scrollY);
  });
  points[points.length-1].onfocus();panel.prepend(chart);
}

function shareTeam(g,t,p){
  if(!p?.Local||p.Teammate||!p.Board?.length)return;
  if(g.duos&&(!g.seatAware||!g.localPlayerId||g.localPlayerId!==p.PlayerId))return;
  const btn=document.createElement("button");
  btn.textContent="保存我方阵容图";
  $("round").querySelector("#fight").after(btn);
  btn.onclick=async()=>{
    btn.disabled=true;
    try{
      const board=p.Board.slice().sort((a,b)=>a.Position-b.Position).slice(0,7);
      const c=document.createElement("canvas");c.width=1400;c.height=465;
      const ctx=c.getContext("2d");
      ctx.fillStyle="#11161f";ctx.fillRect(0,0,c.width,c.height);
      function label(s,x,y,size,color,width){
        ctx.fillStyle=color;ctx.font="600 "+size+"px sans-serif";ctx.fillText(s,x,y,width);
      }
      label(title(g.hero)+"   /   "+(g.duos?"双打":"单打")+"   ·   第 "+t.Turn+" 回合",44,66,32,"#e4c38c",980);
      label("炉管王   ·   战队快照",1090,66,24,"#a9b4c4",280);
      ctx.textAlign="center";
      await Promise.all(board.map(async(m,i)=>{
        const x=700+(i-(board.length-1)/2)*192;
        const id=artIndex[m.CardId]||artIndex[String(m.CardId).replace(/_G$/,"")];
        const pic=new Image();
        if(Number.isInteger(id)){
          pic.src="thumbs/"+id+".webp";
          try{await pic.decode()}catch{}
        }
        const gold=m.Golden||/_G$/.test(m.CardId);
        ctx.fillStyle=gold?"#594624":"#242c38";ctx.fillRect(x-91,102,182,318);
        if(pic.naturalWidth)ctx.drawImage(pic,x-83,110,166,166);
        else label(title(m.CardId).slice(0,1),x,218,62,"#e4c38c",160);
        label((gold?"★ ":"")+title(m.CardId),x,311,22,gold?"#ffda86":"#fff",170);
        label(m.Attack+" / "+m.Health,x,359,29,"#fff",172);
        label((m.Keywords||[]).join(" · "),x,397,17,"#b5cadb",172);
      }));
      const a=document.createElement("a");a.download="炉管王-第"+t.Turn+"回合.png";a.href=c.toDataURL();a.click();
    }finally{btn.disabled=false}
  };
}
