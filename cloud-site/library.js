const tribes={Beast:"野兽",Pirate:"海盗",Murloc:"鱼人",Aberration:"畸变",Mech:"机械",Elemental:"元素",Dragon:"龙",Undead:"亡灵",Demon:"恶魔",Quilboar:"野猪人",All:"全部种族",Naga:"纳迦"};
const tribe=s=>s.split("/").map(t=>tribes[t]||t).join("/");
let saved=new Set();
try{saved=new Set(JSON.parse(localStorage.getItem("favoriteCards")||"[]"))}catch{}
function tile([id,name,tier,kind,label,text]){
  const sub=tier?tier+" 星 · "+label+" "+tribe(kind):label;
  return '<article>'+portrait(id)+'<div><h2>'+esc(name)+'</h2><div class="subtitle">'+
    (tier?"":portrait(kind))+esc(sub)+'</div><p>'+esc(text)+'</p></div><button aria-label="收藏'+esc(name)+'" data-save="'+esc(id)+'" aria-pressed="'+saved.has(id)+'">'+(saved.has(id)?"★":"☆")+'</button></article>';
}
const featured=$("featured").querySelector(".tiles");
const heroes=catalog.filter(c=>!c[2]);
const startAt=Math.floor(Date.now()/86400000)%heroes.length;
featured.innerHTML=heroes.concat(heroes).slice(startAt,startAt+3).map(tile).join("");
let category="heroes",limit=24;
$("tierFilter").innerHTML='<option value="">全部星级</option>'+Array.from({length:7},(_,i)=>'<option value="'+(i+1)+'">'+(i+1)+' 星</option>').join("");
function drawBook(){
  for(const type of ["heroes","minions","favorites"])$(type).classList.toggle("active",category===type);
  const tier=$("tierFilter");
  tier.hidden=category!=="minions";
  const term=$("lookup").value.trim().toLowerCase();
  const rows=catalog.filter(([id,name,t,k,l,d])=>{
    if(category==="favorites"?!saved.has(id):category==="heroes"?t:!t||(tier.value&&t!==Number(tier.value)))return false;
    return [name,t?tribe(k):"",l,d].join(" ").toLowerCase().includes(term);
  });
  $("found").textContent=rows.length+" 项";
  $("library").querySelector(".tiles").innerHTML=rows.slice(0,limit).map(tile).join("")||
    (category==="favorites"&&!saved.size?"点击卡片旁的星星，即可收藏到本机。":"没有匹配的卡牌");
  $("more").hidden=rows.length<=limit;
}
function browse(){
  const open=$("library").hidden;
  $("library").hidden=!open;
  $("home").hidden=open||!!view.user;
  $("app").hidden=open||!view.user;
  $("browse").textContent=open?"返回 ›":"酒馆图鉴";
  if(open)drawBook();
  scrollTo(0,0);
}
$("browse").onclick=browse;
$("allHeroes").onclick=()=>{$("heroes").click();browse()};
for(const type of ["heroes","minions","favorites"])$(type).onclick=()=>{
  category=type;limit=24;$("lookup").value="";$("tierFilter").value="";drawBook();
};
$("lookup").oninput=$("tierFilter").onchange=()=>{limit=24;drawBook()};
$("more").onclick=()=>{limit+=24;drawBook()};
document.addEventListener("click",e=>{
  const b=e.target.closest("[data-save]");
  if(!b)return;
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
