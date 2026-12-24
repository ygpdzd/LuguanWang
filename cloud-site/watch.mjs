// A room exists only while the host socket is open. No match data or message storage.
export async function joinWatch(request, env) {
  const code=request.headers.get("X-Watch-Code") || "";
  if(request.headers.get("Upgrade")?.toLowerCase()!=="websocket" || !/^[A-F0-9]{12}$/.test(code))
    return new Response(null,{status:400});
  if(!env.WATCH)return new Response(null,{status:503});
  try{return await env.WATCH.get(env.WATCH.idFromName(code)).fetch(request)}
  catch{return new Response(null,{status:502})}
}

export class WatchRoom {
  constructor(ctx){this.ctx=ctx}
  connections(except){
    return this.ctx.getWebSockets().filter(s=>s!==except && s.readyState===1);
  }
  fetch(request){
    const host=request.headers.get("X-Watch-Role")==="host";
    const peers=this.connections();
    const members=peers.map(s=>s.deserializeAttachment());
    const name=request.headers.get("X-Watch-Name") || "";
    let alias;
    try{alias=decodeURIComponent(name).trim()}catch{}
    if(!alias || alias.length>16 || /[\p{C}]/u.test(alias))return new Response(null,{status:400});
    if(host ? peers.length>0 : !members.some(m=>m.host))return new Response(null,{status:409});
    if(peers.length>=8 || members.some(m=>m.name===alias))return new Response(null,{status:409});
    const slot=[0,1,2,3,4,5,6,7].find(n=>!members.some(m=>m.slot===n));
    const pair=new WebSocketPair(),client=pair[0],socket=pair[1];
    try{
    this.ctx.acceptWebSocket(socket);
    socket.serializeAttachment({host,slot,name:alias,id:crypto.randomUUID(),last:0});
    this.roster();
    return new Response(null,{status:101,webSocket:client});
    }catch(e){
      try{socket.close(1011,"Failed to join")}catch{}
      return new Response(null,{status:503,headers:{"X-Watch-Error":e.name}});
    }
  }
  send(peers,data){
    const text=JSON.stringify(data);
    for(const s of peers)try{s.send(text)}catch{}
  }
  roster(except){
    const peers=this.connections(except);
    this.send(peers,{type:"roster",users:peers.map(s=>{
      const {host,slot,name,id}=s.deserializeAttachment();
      return {host,slot,name,id};
    })});
  }
  webSocketMessage(socket,data){
    const m=socket.deserializeAttachment();
    if(typeof data!=="string" || data.length>1024 || Date.now()-m.last<350)return;
    let value;
    try{value=JSON.parse(data)}catch{return}
    const text=value?.text?.trim?.();
    if(!text || text.length>80 || /[\p{Cc}\p{Cf}]/u.test(text))return;
    const {x,y}=value;
    if(![x,y].every(n=>Number.isFinite(n)&&n>=0&&n<=1))return;
    m.last=Date.now();socket.serializeAttachment(m);
    this.send(this.connections(),{type:"note",id:m.id,text,x,y});
  }
  webSocketClose(socket){
    if(socket.deserializeAttachment()?.host){
      for(const peer of this.connections(socket))peer.close(1000,"Room closed");
    }else this.roster(socket);
    try{socket.close(1000)}catch{}
  }
  webSocketError(socket){this.webSocketClose(socket)}
}
