const view = { user:null, mode:null, rows:[], page:0, details:new Map(), seq:0 };
let dictionary;
function loadNames(){
  return dictionary ??= new Promise(resolve=>{
    const script=document.createElement("script");
    script.src="names.js";
    script.onload=script.onerror=resolve;
    document.head.append(script);
  });
}
const esc = value => escapeHtml(String(value ?? ""));
const title = id => typeof names==="undefined" ? "未识别" : names[id] || names[String(id).replace(/_G$/, "")] || "未识别";
const signed = n => n == null ? "—" : (n > 0 ? "+" : "") + n;
const tone = n => n > 0 ? "win" : n < 0 ? "loss" : "";
const dateText = g => new Date(g.started_at).toLocaleString("zh-CN",{hour12:false});
const delta = g => g.change ?? (g.after != null && g.before != null ? g.after-g.before : null);
function portrait(id){
  if(!/^[\w-]+$/.test(id||""))return "";
  const key=artIndex[id] || artIndex[String(id).replace(/_SKIN_\w+$|_G$/i,"")];
  const src=Number.isInteger(key) ? "thumbs/"+key+".webp" : "https://art.hearthstonejson.com/v1/orig/"+id+".png";
  return '<img loading="lazy" referrerpolicy="no-referrer" alt="" src="'+src+'">';
}
document.addEventListener("error",e=>{
  if(e.target.tagName==="IMG"){
    const badge=document.createElement("i");
    badge.className="missing";badge.textContent="✦";e.target.replaceWith(badge);
  }
},true);
function clearHistory(){
  try{sessionStorage.removeItem("history:"+view.user)}catch{}
  view.seq++; view.details.clear(); view.rows=[]; view.user=null; view.mode=null; view.page=0;
  $("games").replaceChildren();
}
async function query(request){
  const {data,error}=await request.abortSignal(AbortSignal.timeout(25000));
  if(error) throw error;
  return data;
}
async function games(user,refresh=false){
  if(!user)return;
  if(user!==view.user)clearHistory();
  view.user=user;
  const seq=++view.seq, box=$("games");
  if(refresh)view.details.clear();
  $("refresh").disabled=true;
  box.textContent="正在读取战绩…";
  const key="history:"+user;
  if(!refresh){
    try{
      const cached=JSON.parse(sessionStorage.getItem(key));
      if(cached && Date.now()-cached.time<60000){
        await loadNames();
        if(seq!==view.seq)return;
        view.rows=cached.rows;view.mode??=view.rows[0]?.duos??false;
        renderList();$("refresh").disabled=false;return;
      }
    }catch{}
  }
  try{
    const rows=[];
    for(let offset=0;;offset+=200){
      const page=await query(db.from("games")
        .select("id,started_at,hero,duos,place,tier,turns,after:payload->ratingAfter,before:payload->ratingBefore,change:payload->ratingChange")
        .eq("user_id",user).eq("payload->>final","true").gt("place",0).lte("place",8)
        .order("started_at",{ascending:false}).range(offset,offset+199));
      if(seq!==view.seq)return;
      rows.push(...page.filter(g=>g.hero && g.hero!=="?" && Number.isInteger(g.place) && g.place>=1 && g.place<=8));
      if(page.length<200)break;
    }
    await loadNames();
    if(seq!==view.seq)return;
    try{sessionStorage.setItem(key,JSON.stringify({time:Date.now(),rows}))}catch{}
    view.rows=rows;
    view.mode??=rows[0]?.duos??false;
    renderList();
  }catch{if(seq===view.seq)box.textContent="战绩读取失败，请检查网络后点击刷新。"}
  finally{if(seq===view.seq)$("refresh").disabled=false}
}
function renderList(){
  const box=$("games"),rows=view.rows.filter(g=>g.duos===view.mode),n=rows.length;
  const pages=Math.ceil(n/12);
  view.page=Math.max(0,Math.min(view.page,pages-1));
  const metrics=[["总对局",n],["平均名次",n?(rows.reduce((a,g)=>a+g.place,0)/n).toFixed(2):"—"],
    ["第一名",rows.filter(g=>g.place===1).length],["最晚回合",rows.reduce((a,g)=>Math.max(a,g.turns),0)||"—"]];
  const counts=Array.from({length:Math.max(view.mode?4:8,...rows.map(g=>g.place))},(_,i)=>rows.filter(g=>g.place===i+1).length);
  box.innerHTML='<div class="bar"><h1>我的历史战绩</h1>'+[false,true].map(m=>
    '<button data-mode="'+Number(m)+'" class="'+(view.mode===m?"active":"ghost")+'">'+(m?"双打":"单打")+'　'+view.rows.filter(g=>g.duos===m).length+'</button>').join("")+
    '<span class="push">当前分数　<b>'+esc(rows.find(g=>g.after!=null)?.after??"—")+'</b></span></div>'+
    '<div class="metrics">'+metrics.map(([k,v])=>'<div>'+k+'<strong>'+v+'</strong></div>').join("")+'</div>'+
    '<div class="columns"><section><div class="bar"><h2>最近对局</h2>'+(pages>1?'<span class="push"><button class="ghost" id="prev">‹</button> '+(view.page+1)+' / '+pages+' <button class="ghost" id="next">›</button></span>':"")+'</div>'+
    (rows.slice(view.page*12,view.page*12+12).map(g=>
      '<button class="match" data-id="'+esc(g.id)+'"><strong>#'+g.place+'</strong>'+portrait(g.hero)+
      '<span>'+esc(title(g.hero))+'<small>'+dateText(g)+' · '+g.turns+' 回合 · 酒馆 '+g.tier+' 级</small></span>'+
      '<span class="push '+tone(delta(g))+'">'+esc(signed(delta(g)))+'<small>'+esc(g.after??"")+'</small></span>›</button>').join("")||"暂无战绩")+
    '</section><aside><h2>名次分布</h2>'+counts.map((v,i)=>'<div class="dist">#'+(i+1)+'<meter min="0" max="'+Math.max(1,...counts)+'" value="'+v+'"></meter>'+v+'</div>').join("")+'</aside></div>';
  drawInsights(box,rows);
  box.querySelectorAll("[data-mode]").forEach(b=>b.onclick=()=>{view.mode=!!Number(b.dataset.mode);view.page=0;renderList()});
  box.querySelectorAll("[data-id]").forEach(b=>b.onclick=()=>openGame(rows.find(g=>g.id===b.dataset.id),scrollY));
  if(pages>1){
    $("prev").disabled=!view.page;$("next").disabled=view.page===pages-1;
    $("prev").onclick=()=>{view.page--;renderList()};$("next").onclick=()=>{view.page++;renderList()};
  }
}
async function openGame(row,position){
  const seq=++view.seq, box=$("games");
  box.innerHTML='<div class="bar"><button id="back" class="ghost">‹ 返回战绩</button><h2>'+esc(title(row.hero))+' · #'+row.place+'</h2><small>'+dateText(row)+'</small></div><div id="detail">正在读取本局…</div>';
  scrollTo(0,0);
  $("back").onclick=()=>{view.seq++;renderList();scrollTo(0,position)};
  try{
    let game=view.details.get(row.id);
    if(!game){
      const result=await query(db.from("games").select("payload").eq("user_id",view.user).eq("id",row.id).limit(1));
      if(seq!==view.seq)return;
      game=result[0].payload;
      if(view.details.size>=4)view.details.delete(view.details.keys().next().value);
      view.details.set(row.id,game);
    }
    renderRounds(game);
    const raw=document.createElement("details");
    raw.innerHTML="<summary>查看原始记录</summary><pre></pre>";
    raw.ontoggle=()=>{raw.lastChild.textContent=raw.open?JSON.stringify(game,null,2):""};
    $("detail").append(raw);
  }catch{
    if(seq!==view.seq)return;
    $("detail").innerHTML='读取失败。 <button id="retry">重试</button>';
    $("retry").onclick=()=>openGame(row,position);
  }
}
function verdict(t){
  const d=esc(t.CombatDamage??"—");
  return ({win:"胜 · 造成 "+d,loss:"负 · 受到 "+d,tie:"平局 · 0"})[t.Result]||"未记录";
}
function sides(g,t){
  const list=[...(t.Opening||[])];
  if(!list.some(p=>p.Local)&&t.RecruitBoard)list.push({Hero:g.hero,Local:true,PlayerId:g.localPlayerId,Board:t.RecruitBoard});
  for(const f of t.Combat||[])for(const p of f.Players||[]){
    if(g.duos&&!g.seatAware&&t.Opening)continue;
    if(p.PlayerId && p.Board?.length && !list.some(x=>x.PlayerId===p.PlayerId))list.push({...p,late:true});
  }
  const foes=list.filter(p=>!p.Local&&!p.Teammate);
  const enemy=foes.find(p=>p.PlayerId===t.OpponentSeat)||foes[0];
  return [enemy,foes.find(p=>p!==enemy),list.find(p=>p.Local),list.find(p=>p.Teammate)];
}
function lineup(p,label){
  const power=typeof powers==="undefined"?null:powers[p?.HeroPower];
  const effects=[...new Set([...(p?.OpeningEffects||[]),...(p?.TriggeredEffects||[])])];
  return '<section class="team"><div class="bar">'+portrait(p?.Hero)+'<b>'+label+'</b> '+esc(p?.Hero?title(p.Hero):"")+(p?.late?' · 首次可见':'')+
    (power?portrait(power)+esc(title(power)):"")+'</div><div class="board">'+
    (p?.Board?.slice().sort((a,b)=>a.Position-b.Position).map(m=>{
      const info=[m.Golden?"金色":"",title(m.CardId),...(m.Keywords||[]),...(m.Effects||[]).map(e=>title(e.SourceCardId||e.CardId)+" "+signed(e.Attack)+"/"+signed(e.Health))].filter(Boolean);
      return '<button data-open="'+esc(m.CardId)+'" class="unit '+(m.Golden?"gold":"")+'" title="'+esc(info.join(" · "))+'">'+portrait(m.CardId)+'<span>'+esc(title(m.CardId))+'</span><b>'+esc(m.Attack)+' / '+esc(m.Health)+'</b></button>';
    }).join("")||(p?.Board?"空场":"未记录阵容"))+'</div><div class="notes"></div>'+
    effects.map(id=>'<small>'+(p.TriggeredEffects?.includes(id)?"已触发":"开战时")+' · '+esc(title(id))+'</small>').join("")+'</section>';
}
function renderRounds(g){
  const turns=[...(g.turns||[])].sort((a,b)=>a.Turn-b.Turn);
  if(!turns.length){$("detail").textContent="本局没有回合记录";return}
  $("detail").innerHTML='<div class="rounds"><nav>'+turns.map((t,i)=>
    '<button data-turn="'+i+'">'+portrait(g.hero)+portrait(sides(g,t)[0]?.Hero)+'<span>第 '+esc(t.Turn)+' 回合<small class="'+(t.Result==="win"?"win":t.Result==="loss"?"loss":"")+'">'+verdict(t)+'</small></span></button>').join("")+'</nav><div id="round"></div></div>';
  const buttons=[...$("detail").querySelectorAll("[data-turn]")];
  function select(i){
    const t=turns[i],team=sides(g,t);
    buttons.forEach((b,j)=>b.classList.toggle("active",j===i));
    $("round").innerHTML='<div class="teams '+(g.duos?"duo":"")+'">'+team.map((p,j)=>!g.duos&&j%2?"":lineup(p,["敌方","敌方队友","我方","我方队友"][j])).join("")+
      '</div><div class="bar"><h2>第 '+esc(t.Turn)+' 回合</h2><button id="prep">准备阶段</button><button id="fight">战斗阶段</button></div><div id="timeline"></div>';
    $("round").querySelectorAll(".unit").forEach(b=>b.onclick=()=>b.closest(".team").querySelector(".notes").textContent=b.title);
    $("prep").onclick=()=>timeline(t,false,g.localPlayerId);
    $("fight").onclick=()=>timeline(t,true,g.localPlayerId);
    shareTeam(g,t,team[2]);$("prep").click();
  }
  buttons.forEach((b,i)=>b.onclick=()=>select(i));
  select(turns.length-1);
  const nav=buttons.at(-1).parentElement;
  nav.scrollTop=nav.scrollHeight;
  nav.scrollLeft=nav.scrollWidth;
}
const actions={aura:"光环",gain:"获得",shopBuff:"酒馆增益",played:"打出",bought:"购买",cast:"施法",autoCast:"自动施法",sold:"出售",trigger:"触发",resolution:"结算",change:"属性变化",attack:"攻击",death:"阵亡",summon:"召唤",target:"选择目标",triple:"三连",gild:"变金",golden:"金色"};
function timeline(t,fight,seat){
  $("prep").className=fight?"ghost":"active";$("fight").className=fight?"active":"ghost";
  const steps=t.Steps?.length?t.Steps:["Played","Sold","Cast","Golden"].flatMap(k=>(t[k]||[]).map(c=>({...c,Action:k.toLowerCase()})));
  const groups=[];
  for(const s of steps){
    if((s.Phase==="combat")!==fight)continue;
    if(s.Action==="trigger"&&title(s.CardId)==="未识别"&&!s.TargetCardId&&!s.EffectCardId)continue;
    const key=JSON.stringify([s.Action,s.PlayerId,s.CardId,s.EntityId,s.TargetCardId,s.TargetEntityId,s.Tag,s.EffectCardId]);
    if(groups.at(-1)?.key===key)groups.at(-1).items.push(s);
    else groups.push({key,items:[s]});
  }
  const cardLink=id=>'<button data-open="'+esc(id)+'">'+portrait(id)+esc(title(id))+'</button>';
  const moves=steps.filter(s=>!fight&&s.Phase!=="combat"&&["played","cast","autoCast","sold","bought","triple"].includes(s.Action)&&s.CardId);
  const strip=moves.length?'<div class="moveStrip">'+moves.map(s=>'<div><small>'+actions[s.Action]+'</small>'+cardLink(s.CardId)+
    (s.TargetCardId?' → '+cardLink(s.TargetCardId):'')+'</div>').join("")+'</div>':"";
  $("timeline").innerHTML=strip+groups.map(({items})=>{
    const s=items[0],target=s.TargetCardId?" → "+title(s.TargetCardId):"";
    const actor=(t.Opening||[]).find(p=>p.PlayerId===s.PlayerId && s.PlayerId);
    const who=s.PlayerId===seat&&seat?"我方":actor?.Teammate?"队友":actor?.Local?"我方":actor?"敌方":s.PlayerId?"其他玩家":"";
    const color=(Object.keys(actions).indexOf(s.Action)*47+36)%360;
    return '<details style="--h:'+color+'"><summary><time>'+esc(s.At?.slice(0,8))+'</time><b>'+esc(actions[s.Action]||"效果")+'</b> '+esc(title(s.CardId)+target)+(items.length>1?" ×"+items.length:"")+'</summary>'+
      (s.CardId?cardLink(s.CardId):"")+(s.TargetCardId?" → "+cardLink(s.TargetCardId):"")+
      items.map(x=>'<small>'+esc([x.At,who,x.EffectCardId&&title(x.EffectCardId),x.Cost?x.Cost+" 金币":"",x.OldValue!=null?(({ATK:"攻击",HEALTH:"生命",DAMAGE:"伤害"})[x.Tag]||"数值")+" "+x.OldValue+" → "+x.NewValue:""].filter(Boolean).join(" · ")||"无更多记录")+'</small>').join("")+'</details>';
  }).join("")||'<small>此阶段没有记录</small>';
}
