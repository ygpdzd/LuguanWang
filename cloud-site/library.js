const tribes={Beast:"野兽",Pirate:"海盗",Murloc:"鱼人",Aberration:"畸变",Mech:"机械",Elemental:"元素",Dragon:"龙",Undead:"亡灵",Demon:"恶魔",Quilboar:"野猪人",All:"全部种族",Naga:"纳迦"};
const tribe=s=>s.split("/").map(t=>tribes[t]||t).join("/");
let saved=new Set();
try{saved=new Set(JSON.parse(localStorage.getItem("favoriteCards")||"[]"))}catch{}
function tile([id,name,tier,kind,label,text]){
  const sub=tier?tier+" 星 · "+label+" "+tribe(kind):label;
  return '<article><button class="heroPic" data-open="'+esc(id)+'" aria-label="查看'+esc(name)+'">'+portrait(id)+'</button>'+'<div><h2>'+esc(name)+'</h2><div class="subtitle">'+
    (tier?"":portrait(kind))+esc(sub)+'</div><p>'+esc(text)+'</p></div><button aria-label="收藏'+esc(name)+'" data-save="'+esc(id)+'" aria-pressed="'+saved.has(id)+'">'+(saved.has(id)?"★":"☆")+'</button></article>';
}
const featured=$("featured").querySelector(".tiles");
const heroes=catalog.filter(c=>!c[2]);
const startAt=Math.floor(Date.now()/86400000)%heroes.length;
featured.innerHTML=heroes.concat(heroes).slice(startAt,startAt+3).map(tile).join("");
const sections={all:"全部",minions:"随从",heroes:"英雄",tavern:"酒馆法术",spell:"其他法术",trinket:"饰品",buddy:"伙伴",timewarped:"时空扭曲",darkgift:"黑暗之赐",power:"英雄技能",summon:"召唤物",darkmoon:"暗月奖品",anomaly:"畸变",quest:"任务",reward:"奖励",favorites:"收藏"};
const grid=$("library").querySelector(".tiles"),dialog=$("cardDetail"),lookup=$("lookup"),tier=$("tierFilter"),race=$("tribeFilter");
let bookRequest,book=[],cardsById=new Map(),category="minions",limit=24,results=[],deck=[],current,trail=[];
function getBook(){
  return bookRequest??=fetch("book.json").then(r=>{
    if(!r.ok)throw Error();
    return r.json();
  }).then(list=>{
    book=list;
    cardsById=new Map(list.map(c=>[c.id,c]));
    for(const c of list){
      artIndex[c.id]=c.n;
      c.related=c.links.map(id=>cardsById.get(id)).filter(Boolean);
      c.search=[c.name,c.text,c.gold?.text,tribe(c.race||""),c.gift?.[2],...c.related.filter(x=>c.type==="hero"&&x.type==="hero_power").map(x=>x.name+" "+x.text)].join(" ").toLowerCase();
    }
  }).catch(e=>{bookRequest=null;throw e});
}
const baseId=id=>String(id).replace(/_G$|_SKIN_\w+$/,"");
const star=c=>'<button class="star" aria-label="收藏'+esc(c.name)+'" data-save="'+esc(c.id)+'" aria-pressed="'+saved.has(c.id)+'">'+(saved.has(c.id)?"★":"☆")+'</button>';
function face(c,gold=false){
  const custom=c.art&&!gold;
  const pic='<img loading="lazy" decoding="async" alt="'+esc(c.name)+'" src="prints/'+c.n+(gold?"g":c.art)+'.webp">';
  const attrs=c.type==="minion"?'<i>'+c.attack+'</i><i>'+c.hp+'</i>':"";
  return '<span class="face '+(custom?"crafted ":"")+c.type+'">'+pic+
    (custom?'<b>'+esc(c.name)+'</b><span>'+esc(c.text||tribe(c.race||""))+'</span>'+attrs+'<em>'+(c.tier?c.tier+"★":c.cost+" ◆")+'</em>':"")+
    (c.type==="hero"?'<strong>'+esc(c.name)+'</strong>':"")+
    (c.gift?'<span class="gift"><i>'+c.gift[0]+'</i>'+esc(c.gift[2])+'<i>'+c.gift[1]+'</i></span>':"")+'</span>';
}
function drawBook(){
  if(!book.length)return;
  const q=lookup.value.trim().toLowerCase(),mode=$("playMode").value;
  results=book.filter(c=>(category==="all"||(category==="favorites"?saved.has(c.id):category===c.group))&&
    (!mode||!c.mode||c.mode===mode)&&(!tier.value||String(c.size||c.tier)===tier.value)&&
    (!race.value||c.race?.split("/").includes(race.value))&&c.search.includes(q));
  $("found").textContent=results.length+" 张";
  grid.innerHTML=results.slice(0,limit).map(c=>'<article><button class="print" data-open="'+esc(c.id)+'" aria-label="查看'+esc(c.name)+'">'+face(c)+'</button>'+star(c)+'</article>').join("")||
    '<div class="empty">'+(category==="favorites"&&!saved.size?"还没有收藏":"没有匹配的卡牌")+'</div>';
  $("more").hidden=results.length<=limit;
  if(!results.length&&q&&category!=="all"){
    const all=document.createElement("button");
    all.textContent="搜索全部分类";
    all.onclick=()=>{$("playMode").value="";chooseShelf("all")};
    grid.firstElementChild.append(" ",all);
  }
}
const options=(label,obj)=>'<option value="">'+label+'</option>'+Object.entries(obj).map(([k,v])=>'<option value="'+k+'">'+v+'</option>').join("");
race.innerHTML=options("全部种族",tribes);
$("shelves").innerHTML=Object.entries(sections).filter(([k])=>k!=="favorites").map(([k,v])=>'<button data-shelf="'+k+'">'+v+'</button>').join("");
$("favorites").dataset.shelf="favorites";
function chooseShelf(k){
  category=k;limit=24;
  for(const b of document.querySelectorAll("[data-shelf]"))b.setAttribute("aria-pressed",String(b.dataset.shelf===k));
  tier.hidden=!["minions","tavern","buddy","timewarped","trinket","all","favorites","summon"].includes(k);
  tier.innerHTML=k==="trinket"?options("全部饰品",{lesser:"小饰品",greater:"大饰品"}):k==="timewarped"?options("全部时空",{3:"小时空",5:"大时空"}):options("全部星级",Object.fromEntries(Array.from({length:7},(_,i)=>[i+1,(i+1)+" 星"])));
  race.hidden=!["minions","buddy","summon","all","favorites","timewarped"].includes(k);
  race.value="";drawBook();
}
async function browse(){
  $("landing").hidden=true;
  $("library").hidden=false;
  $("home").hidden=$("auth").hidden=$("app").hidden=true;
  $("browse").textContent="返回 ›";
  scrollTo(0,0);
  if(!book.length)grid.textContent="正在打开图鉴…";
  try{await getBook();drawBook()}catch{grid.innerHTML='<button id="retryBook">重新加载</button>';$("retryBook").onclick=()=>{$("library").hidden=true;browse()}}
}
chooseShelf(category);
let libraryOrigin="#start";
for(const a of document.querySelectorAll('#landing a[href="#library"]'))a.onclick=()=>{libraryOrigin="#start"};
$("browse").onclick=()=>{
  if(location.hash==="#library"){location.hash=libraryOrigin;return}
  libraryOrigin=location.hash||"#start";location.hash="#library";
};
// Homepage previews share the library dialog and the public ranking request.
{
  const groups=["darkgift","timewarped","trinket"];
  const beast=["BG_CFM_315","BG26_800","BG37_322","BGS_078"];
  const mech=["BG29_611","BG26_146","BG26_147","BGS_071"];
  const rounds=[
    [-5,mech.slice(0,3),beast.slice(0,3),[["购买","BG37_322"],["打出","BG37_322"]]],
    [0,["BG28_590","BG24_500","BG33_924","BGS_041"],beast,[["购买","BGS_078"],["打出","BGS_078"]]],
    [9,mech,["BGS_078","BG26_800","BG37_322","BGS_018"],[["出售","BG_CFM_315"],["购买","BGS_018"],["打出","BGS_018"],["战斗触发","BGS_078","BGS_018"]]]
  ];
  const demos={
    cards:[["黑暗之赐","时空酒馆","饰品"],"#library","打开图鉴"],
    stats:[["单打","双打"],"#community","完整排行"],
    replay:[["第 8 回合","第 9 回合","第 10 回合"],"#history","我的战绩"]
  };
  const choices=$("demoChoices"),body=$("demoBody"),link=$("demoLink");
  const namesById=new Map(catalog.map(c=>[c[0],c[1]]));
  namesById.set("BGS_078","巨大的金刚鹦鹉");
  namesById.set("BG26_147","手风琴机器人");
  const card=(id,full)=>'<button data-open="'+esc(id)+'" aria-label="查看'+esc(namesById.get(id)||"卡牌")+'">'+
    (full?'<img loading="lazy" src="prints/'+artIndex[id]+'.webp" alt="">':portrait(id))+'</button>';
  const moveCard=id=>'<button data-open="'+id+'">'+portrait(id)+esc(namesById.get(id))+'</button>';
  const tips={
    cards:[
      "死亡之口：从第 5 回合起可用于亡语随从，∞ 表示没有截止回合。战斗开始时，它会先触发一次亡语。",
      "点开时空扭曲雄斑虎，再点关联的雌斑虎。普通版回合结束召唤一只，金色版召唤两只。",
      "手风琴机器人肖像每回合结束都会给最左、最右的机械各吸附一个机器人。点卡面查看关联随从。"
    ],
    stats:[
      "单打看前四率。例如 10 局有 6 局进入前四，其中 2 局第一，前四率是 60%，吃鸡率是 20%。",
      "双打按队伍名次算。例：10 局有 6 局进入前两队，前二率就是 60%。切换模式后，样本也随之切换。"
    ],
    replay:[
      "第 8 回合买入并打出巨狼幼崽。对照上方开战阵容，看看这一轮为什么受到了 5 点伤害。",
      "第 9 回合打出巨大的金刚鹦鹉，阵容从三只变成四只。点头像查看它的攻击触发条件。",
      "第 10 回合卖掉雄斑虎，打出巨狼戈德林。战斗中金刚鹦鹉触发了它的亡语。点箭头两侧的随从查看效果。"
    ]
  };
  const notes={
    cards:[
      ["先缩小范围","按单打或双打筛选，再选种族、星级。时空扭曲可分小时空和大时空，饰品可分大小。"],
      ["搜效果也能找牌","忘了名字就搜「亡语」或「磁力」。搜英雄技能也能找到对应英雄，点开可看技能和关联卡。"],
      ["把常用牌留下","点星标加入收藏，下次在同一浏览器打开「收藏」即可查看。支持金色的随从可在详情里对照攻防和描述。"]
    ],
    stats:[
      ["选英雄看样本","在完整排行设置最低样本量，按胜率、吃鸡率或平均名次排序。相同英雄的不同皮肤合并统计。"],
      ["看阵容还是核心组合","完整阵容按随从及数量分组，忽略站位和金色。核心组合只看两张牌是否同场。种族榜要求同族至少 3 个且数量最多。"],
      ["选取率和上场率","商店里看见 10 次、买了 3 次，选取率为 30%，冻结不重复计数。上场率看末回合阵容中有这张牌的比例。"]
    ],
    replay:[
      ["先找转折回合","登录后按单打、双打查看已同步的对局，从名次和积分变化进入详情。默认打开最后一回合，点回合列表可往前追。"],
      ["准备阶段看操作","按顺序查看购买、出售、打出和施法。点卡牌看效果，展开事件看时间、目标和已记录的属性变化。"],
      ["战斗阶段看结果","对照开战阵容、英雄技能和伤害，沿时间轴检查攻击、召唤和阵亡。双打有记录时还可查看双方队友的阵容。"]
    ]
  };
  let revision=0;
  async function preview(key,i){
    const token=++revision;
    $("exampleTip").textContent=tips[key][i];
    [...choices.children].forEach((b,j)=>b.setAttribute("aria-pressed",String(i===j)));
    link.onclick=null;
    if(key==="cards"){
      const kind=groups[i];
      body.textContent="正在加载卡牌…";
      link.onclick=()=>{
        libraryOrigin="#start";lookup.value=$("playMode").value="";
        chooseShelf(kind);
      };
      try{
        if(!window.demoPrints)await getBook();
        if(token!==revision)return;
        const ids=[[132443,133474,132790,133860],[126343,126239,135962,127128],[131140,121132,112400,112001]][i];
        const list=(window.demoPrints||book).filter(c=>c.group===kind);
        const cards=ids.map(n=>list.find(c=>c.n===n)).filter(Boolean);
        for(const c of list)if(cards.length<4&&!cards.includes(c))cards.push(c);
        body.innerHTML='<div class="sampleCards">'+cards.map(c=>'<button data-open="'+esc(c.id)+'">'+face(c)+'</button>').join("")+'</div><small>'+
          ["左圈为起始回合 · 中间为适用随从 · 右圈为截止回合","点击查看时空随从与关联效果","点击查看饰品费用与效果"][i]+'</small>';
      }catch{if(token===revision)body.textContent="卡牌加载失败，点击分类重试"}
    }else if(key==="replay"){
      const [damage,enemy,own,note]=rounds[i];
      const line=(side,ids)=>'<div class="sampleBoard">'+side+'<div>'+ids.map(id=>card(id,false)).join("")+'</div></div>';
      body.innerHTML='<div class="sampleResult"><small>示例对局</small><b class="'+tone(damage)+'">'+
        (damage>0?"胜利 · 造成 "+damage+" 点伤害":damage<0?"失败 · 受到 "+(-damage)+" 点伤害":"平局 · 无伤害")+'</b></div>'+
        line("对手",enemy)+line("我方",own)+'<div class="moves">'+note.map(([action,id,target])=>'<div><small>'+action+'</small>'+moveCard(id)+(target?' → '+moveCard(target):'')+'</div>').join("")+'</div>';
    }else{
      body.textContent="正在读取英雄排行…";
      if(!rankings&&!window.communityStart)window.startCommunity?.();
      const request=rankings??=fetchRanks();
      try{
        const {rows}=await request;
        if(token!==revision)return;
        const rate=r=>r.top_half/r.samples;
        const best=rows.filter(r=>r.kind==="hero"&&r.duos===!!i&&r.samples>=2)
          .sort((a,b)=>rate(b)-rate(a)||b.samples-a.samples).slice(0,4);
        if(best.some(r=>!namesById.has(baseId(r.label))))await loadNames();
        if(token!==revision)return;
        body.innerHTML='<small>近 30 天 · 英雄'+(i?"前二":"前四")+'率 · 至少 2 局</small>'+
          (best.map(r=>{
            const id=baseId(r.label),pct=(100*rate(r)).toFixed(1);
            return '<button class="sampleRank" data-open="'+esc(id)+'">'+portrait(id)+'<span>'+esc(namesById.get(id)||title(id))+
              '</span><small>'+Number(r.samples)+' 局</small><i><u style="width:'+pct+'%"></u></i><b>'+pct+'%</b></button>';
          }).join("")||'<p>暂无符合条件的英雄</p>');
      }catch{
        if(rankings===request)rankings=null;
        if(token===revision){
          body.innerHTML='<button>排行加载失败，点击重试</button>';
          body.firstChild.onclick=()=>preview(key,i);
        }
      }
    }
  }
  const menu=document.querySelectorAll("[data-demo]");
  for(const button of menu)button.onclick=()=>{
    for(const b of menu)b.setAttribute("aria-pressed",String(b===button));
    const key=button.dataset.demo,[labels,href,label]=demos[key];
    link.href=href;link.textContent=label+" ›";
    $("featureNotes").innerHTML=notes[key].map(([heading,copy],i)=>
      '<div><b>0'+(i+1)+'</b><h3>'+heading+'</h3><p>'+copy+'</p></div>').join("");
    choices.replaceChildren(...labels.map((name,i)=>{
      const b=document.createElement("button");b.textContent=name;b.onclick=()=>preview(key,i);return b;
    }));
    preview(key,key==="replay"?2:0);
  };
  menu[0].click();
  const shots=[...$("shots").querySelectorAll("img")],zoom=$("zoom");
  const captions=[
    "移入英雄头像查看上次交战时的战队，点击固定。预测栏展示本轮模拟的胜、平、负和出局概率；左侧可查看最近战绩与分数变化。",
    "选择准备阶段，沿时间轴查看买入、出售、打出和施法。点事件核对具体卡牌、目标，以及操作前后的数值。",
    "从一次施法往下读：先看法术直接作用的随从，再看哪些随从因此触发、追加了什么效果。连续重复的触发可展开查看。",
    "切换到战斗阶段，按时间查看攻击、伤害、召唤和死亡。对照开战阵容，找出关键随从离场的时刻。"
  ];
  shots.forEach((img,i)=>{
    const copy=document.createElement("span");
    copy.textContent=["上次阵容、胜负概率与分数变化","买了什么、打出什么、目标是谁","从施法一路追到连锁增益","按时间查看攻击、召唤与阵亡"][i];
    img.parentElement.append(copy);
  });
  const quiet=$("quietAll"),individual=document.querySelectorAll(".watchSample div:not(:first-child) button");
  function refreshMute(){
    const all=quiet.getAttribute("aria-pressed")==="true";
    quiet.textContent=all?"恢复全部":"全部屏蔽";
    for(const b of individual){
      const muted=b.getAttribute("aria-pressed")==="true";
      b.disabled=all;b.textContent=muted?"恢复":"屏蔽";
      b.parentElement.classList.toggle("silenced",all||muted);
    }
  }
  for(const b of [quiet,...individual])b.onclick=()=>{
    b.setAttribute("aria-pressed",String(b.getAttribute("aria-pressed")!=="true"));refreshMute();
  };
  let slide=0;
  function showShot(index){
    slide=(index+shots.length)%shots.length;
    const img=shots[slide];
    zoom.querySelector("img").src=img.src;
    zoom.querySelector("b").textContent=img.alt;
    zoom.querySelector("p").textContent=captions[slide];
    if(!zoom.open)zoom.showModal();
  }
  shots.forEach((img,i)=>img.parentElement.onclick=()=>showShot(i));
  const [prev,next,close]=zoom.querySelectorAll("button");
  prev.onclick=()=>showShot(slide-1);next.onclick=()=>showShot(slide+1);close.onclick=()=>zoom.close();
  zoom.onclick=e=>{if(e.target===zoom)zoom.close()};
  zoom.onkeydown=e=>{if(e.key==="ArrowLeft")prev.click();if(e.key==="ArrowRight")next.click()};
}
$("allHeroes").onclick=()=>{lookup.value="";chooseShelf("heroes");$("browse").click()};
for(const b of document.querySelectorAll("[data-shelf]"))b.onclick=()=>{lookup.value="";chooseShelf(b.dataset.shelf)};
$("clearBook").onclick=()=>{lookup.value=$("playMode").value="";chooseShelf("minions")};
lookup.oninput=()=>{limit=24;drawBook()};
tier.onchange=race.onchange=$("playMode").onchange=()=>{limit=24;drawBook()};
$("more").onclick=()=>{limit+=24;drawBook()};
function detail(c,gold=false){
  current=c;
  const g=gold?c.gold:null,idx=deck.indexOf(c),skill=c.type==="hero"&&c.related.find(x=>x.type==="hero_power");
  const stats=c.type==="minion"?'<span class="combatStats">'+(g?.a??c.attack)+' / '+(g?.h??c.hp)+'</span>':"";
  const sub=[sections[c.group],c.tier?c.tier+" 星":"",tribe(c.race||""),c.mode?c.mode==="solo"?"单打":"双打":"",c.size?c.size==="greater"?"大饰品":"小饰品":""].filter(Boolean);
  $("cardBody").innerHTML='<div class="exhibit">'+face(c,!!g)+'</div><section><small>'+esc(sub.join(" · "))+'</small><h2 id="cardTitle">'+esc(c.name)+stats+'</h2>'+
    (c.gold?'<div class="versions"><button aria-pressed="'+!g+'">普通</button><button aria-pressed="'+!!g+'">金色</button></div>':"")+
    (skill?'<h3>'+esc(skill.name)+'</h3>':"")+'<p>'+esc(skill?.text||g?.text||c.text)+'</p>'+
    (c.gift?'<p>第 '+c.gift[0]+' – '+c.gift[1]+' 回合 · '+esc(c.gift[2])+'</p>':"")+
    '<div class="related">'+c.related.map(x=>'<button data-open="'+esc(x.id)+'">'+portrait(x.id)+'<span><small>'+sections[x.group]+'</small>'+esc(x.name)+'</span></button>').join("")+'</div>'+
    '<div class="bar">'+(trail.length?'<button id="backCard">‹ 返回</button>':idx>=0&&deck.length>1?'<button id="prevCard" aria-label="上一张">‹</button><small>'+(idx+1)+' / '+deck.length+'</small><button id="nextCard" aria-label="下一张">›</button>':"")+star(c)+'</div></section>';
  dialog.scrollTop=0;
  if($("prevCard")){
    $("prevCard").onclick=()=>detail(deck[(idx+deck.length-1)%deck.length]);
    $("nextCard").onclick=()=>detail(deck[(idx+1)%deck.length]);
  }
  if($("backCard"))$("backCard").onclick=()=>detail(trail.pop());
  dialog.querySelectorAll(".versions button").forEach((b,i)=>b.onclick=()=>detail(c,!!i));
}
$("closeCard").onclick=()=>dialog.close();
dialog.onclick=e=>{if(e.target===dialog)dialog.close()};
dialog.onkeydown=e=>{
  if(e.key==="ArrowRight")$("nextCard")?.click();
  if(e.key==="ArrowLeft")$("prevCard")?.click();
};
document.addEventListener("click",async e=>{
  const b=e.target.closest("[data-open],[data-save]");
  if(!b)return;
  if(b.hasAttribute("data-open")){
    const id=b.dataset.open,inside=dialog.open;
    if(!inside){$("cardBody").innerHTML='<p id="cardTitle">正在打开…</p>';dialog.showModal()}
    try{
      await getBook();if(!dialog.open)return;
      const c=cardsById.get(id)||cardsById.get(baseId(id));
      if(!c){$("cardBody").innerHTML='<p id="cardTitle">'+esc(b.getAttribute("title")||title(id))+'</p>';return}
      if(inside)trail.push(current);
      else{trail=[];deck=b.closest("#library")?results:[]}
      detail(c,!!c.gold&&(id.endsWith("_G")||b.classList.contains("gold")));
    }catch{$("cardBody").innerHTML='<p id="cardTitle">无法加载卡牌，请重新打开</p>'}
    return;
  }
  const id=b.dataset.save;
  if(saved.has(id))saved.delete(id);else saved.add(id);
  try{localStorage.setItem("favoriteCards",JSON.stringify([...saved]))}catch{}
  document.querySelectorAll("[data-save]").forEach(btn=>{
    if(btn.dataset.save===id){btn.textContent=saved.has(id)?"★":"☆";btn.setAttribute("aria-pressed",String(saved.has(id)))}
  });
  if(category==="favorites")drawBook();
});

function drawInsights(box,rows){
  if(!rows.length)return;
  const grouped=new Map();
  for(const g of rows){
    const id=g.hero.replace(/_SKIN_\w+$/i,"");
    if(!grouped.has(id))grouped.set(id,{id,n:0,sum:0,wins:0});
    const s=grouped.get(id);s.n++;s.sum+=g.place;s.wins+=Number(g.place===1);
  }
  const recent=rows.slice(0,20).reverse();
  const panel=document.createElement("section");
  panel.className="insights";
  panel.innerHTML='<div class="bar"><h2>最近 '+recent.length+' 局名次</h2><small>从左到右 · 点击复盘</small></div><div class="spark">'+recent.map(g=>
    '<button aria-label="'+esc(title(g.hero))+' 第'+g.place+'名" style="height:'+(22+(Math.max(view.mode?4:8,g.place)-g.place)*(view.mode?16:7))+'px" class="'+(g.place===1?"champ":"")+'">'+g.place+'</button>').join("")+'</div>';
  panel.querySelectorAll("button").forEach((b,i)=>b.onclick=()=>openGame(recent[i],scrollY));
  ratingPlot(panel,rows);box.querySelector(".columns").before(panel);
  const list=document.createElement("section");
  list.innerHTML='<div class="bar"><h2>常用英雄</h2><select aria-label="英雄排序"><option>出场次数</option><option>平均名次</option><option>吃鸡次数</option></select></div><div></div>';
  const select=list.querySelector("select");
  select.onchange=()=>{
    const sorted=[...grouped.values()].sort((a,b)=>[b.n-a.n,a.sum/a.n-b.sum/b.n,b.wins-a.wins][select.selectedIndex]||b.n-a.n);
    list.lastElementChild.innerHTML=sorted.slice(0,6).map(g=>'<div class="heroRow">'+portrait(g.id)+'<div>'+esc(title(g.id))+'<small>'+g.n+' 局 · 均排 '+(g.sum/g.n).toFixed(2)+' · 吃鸡 '+g.wins+'</small></div></div>').join("");
  };
  select.onchange();box.querySelector("aside").append(list);
}
