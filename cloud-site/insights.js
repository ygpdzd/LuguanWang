let rankings;
async function showRanks(duos){
  const root=$("ranks");
  root.dataset.mode=String(duos);
  try{
    const data=await (rankings??=query(db.rpc("community_rankings")));
    if(root.dataset.mode!==String(duos))return;
    await loadNames();
    if(root.dataset.mode!==String(duos))return;
    const modeRows=data.filter(r=>r.duos===duos);
    if($("heroCount"))$("heroCount").textContent=modeRows.filter(r=>!r.second_id).length;
    if($("pairCount"))$("pairCount").textContent=modeRows.filter(r=>r.second_id).length;
    root.hidden=false;
    root.innerHTML='<div class="bar"><h2>社区排行 · '+(duos?'双打':'单打')+'</h2><button class="active">英雄</button><button>热门阵容</button><select class="push" aria-label="榜单排序"><option>出场次数</option><option>吃鸡率</option><option>平均名次</option><option>前半区率</option></select></div><small></small><div class="entries"></div><button hidden>展开更多</button>';
    const [hero,pair,more]=root.querySelectorAll("button"),sort=root.querySelector("select");
    let pairs=false,limit=5;
    function draw(){
      hero.classList.toggle("active",!pairs);pair.classList.toggle("active",pairs);
      root.querySelector("small").textContent="近 30 天 · 至少 2 份已上传战绩 · "+(pairs?"本人末回合开战时同时在场的两张随从，每局去重":"同一英雄的不同皮肤合并计算")+" · 仅代表上传样本";
      const score=r=>[r.samples,r.wins/r.samples,-r.avg_place,r.top_half/r.samples][sort.selectedIndex];
      const rows=data.filter(r=>r.duos===duos&&!!r.second_id===pairs).sort((a,b)=>score(b)-score(a)||b.samples-a.samples);
      root.querySelector(".entries").innerHTML=rows.slice(0,limit).map((r,i)=>{
        const ids=[r.first_id,r.second_id].filter(Boolean);
        return '<div class="entry"><b>'+(i+1)+'</b><div>'+ids.map(portrait).join("")+'</div><div>'+ids.map(id=>esc(title(id))).join(" + ")+'<small>'+r.samples+' 份 · 均排 '+r.avg_place+'</small></div><div>吃鸡率 '+(100*r.wins/r.samples).toFixed(1)+'%<small>'+r.wins+'/'+r.samples+' · 前'+(duos?2:4)+' '+(100*r.top_half/r.samples).toFixed(1)+'%</small></div></div>';
      }).join("")||"暂时没有达到样本门槛的记录";
      more.hidden=rows.length<=limit;
    }
    hero.onclick=()=>{pairs=false;limit=5;draw()};
    pair.onclick=()=>{pairs=true;limit=5;draw()};
    more.onclick=()=>{limit+=10;draw()};sort.onchange=draw;draw();
  }catch{rankings=null;root.hidden=true}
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
