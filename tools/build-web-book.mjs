import {readFileSync,writeFileSync,existsSync} from 'node:fs';
const read=f=>JSON.parse(readFileSync(new URL('../data/'+f,import.meta.url),'utf8'));
const cards=read('cards.json').cards, gifts=read('dark-gifts.zh.json');
const web=f=>new URL('../cloud-site/'+f,import.meta.url);
const byId=new Map(cards.map(c=>[c.id,c.externalId]));
const summons=cards.filter(c=>c.categories?.includes("token")&&cards.filter(x=>x.name===c.name).length===1);
const clean=s=>s?.replace(/<[^>]*>/g,'').replace(/\s+/g,' ').trim();
const book=cards.map(c=>{
  const key=c.categories?.[0],type=c.cardType;
  const group=({tavern:type==='minion'?'minions':'tavern',token:'summon',heroPower:'summon',
    other:'spell',spellcraft:'spell',battlecruiser:'spell',hero:'heroes',hero_power:'power'})[key||type]||key||type;
  const gift=key==='darkgift'?gifts.find(x=>x.name.replace('幻像','幻象')===c.name):null;
  const art=existsSync(web('prints/'+c.id+'.webp'))?'':'a';
  if(!existsSync(web('prints/'+c.id+art+'.webp')))throw Error(c.name);
  return {id:c.externalId,n:c.id,name:c.name===c.externalId?'复制英雄技能':c.name,group,type,
    tier:c.tier,race:c.minionTypes?.join('/'),text:clean(c.text),attack:c.attack,hp:c.health,
    cost:c.manaCost,mode:c.isDuosOnly?'duo':c.isSolosOnly?'solo':undefined,
    gold:existsSync(web('prints/'+c.id+'g.webp'))?{text:clean(c.textGold),a:c.attackGold,h:c.healthGold}:undefined,
    size:c.trinketTier,art,links:[...new Set([...(c.childIds||[]),c.parentId,
      ...summons.filter(x=>x.id!==c.id&&c.text?.includes(x.name)).map(x=>x.id)]
      .map(id=>byId.get(id)).filter(id=>id&&id!==c.externalId))],
    gift:gift?[gift.min,gift.max||'∞',gift.cond]:undefined};
});
writeFileSync(web('book.json'),JSON.stringify(book));
