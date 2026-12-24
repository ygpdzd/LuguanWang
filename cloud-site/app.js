const SUPABASE_URL="https://ewisgoljkhesdianufvl.supabase.co";const SUPABASE_KEY="sb_publishable_vkezi1jrUOqXUZUeuunThg_vDLXVkfk";let db;
function initClient(){db=window.supabase.createClient(SUPABASE_URL,SUPABASE_KEY,{auth:{detectSessionInUrl:!location.hash.includes("type=recovery")}});}
const $=id=>document.getElementById(id);function msg(s){$("message").textContent=s||""}
function escapeHtml(s){return s.replace(/[&<>"']/g,c=>({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;", "'":"&#39;"}[c]))}
let account=null;
function switchPage(){
  const personal=location.hash==="#history", library=location.hash==="#library", community=location.hash==="#community";
  const landing=!personal&&!community&&!library;
  $("landing").hidden=!landing;
  $("reset").hidden=true;
  $("pages").hidden=$("browse").hidden=false;
  $("logout").hidden=!account;
  $("library").hidden=true;
  $("browse").textContent="酒馆图鉴";
  $("home").hidden=!community;
  $("auth").hidden=!personal||!!account;
  $("app").hidden=!personal||!account;
  for(const link of [$("startLink"),$("publicLink"),$("privateLink")]){
    if(link.hash===location.hash || (landing&&link.id==="startLink"))link.setAttribute("aria-current","page");
    else link.removeAttribute("aria-current");
  }
  document.title=landing?"炉管王 · 酒馆战棋助手":(personal?"我的历史战绩":library?"酒馆图鉴":"社区数据")+" · 炉管王";
  if(community && $("overview").hidden){
    if(!window.communityStart)window.startCommunity?.();
    loadCommunity();
  }
  if(library)browse();
  if(personal && account && view.user!==account.id){
    $("account").textContent=account.email;
    games(account.id);
  }
  scrollTo(0,0);
}
async function show(){
  account=(await db.auth.getSession()).data.session?.user||null;
  if((!$("landing").hidden && ["","#start"].includes(location.hash)) ||
     (!$("library").hidden && location.hash==="#library") ||
     (!$("home").hidden && location.hash==="#community")){
    $("logout").hidden=!account;
    return;
  }
  switchPage();
}
async function recoverySession(){
  const hash=new URLSearchParams(location.hash.replace(/^#/,'').replace(/^.*#/,''));
  const code=new URLSearchParams(location.search).get("code");
  try{
    if(code){const r=await db.auth.exchangeCodeForSession(code);if(r.error)throw r.error;return true}
    const access=hash.get("access_token"),refresh=hash.get("refresh_token");
    if(access&&refresh){const r=await db.auth.setSession({access_token:access,refresh_token:refresh});if(r.error)throw r.error;return true}
    const r=await db.auth.getSession();return !!r.data.session;
  }catch(e){$("resetMessage").textContent="重置链接已失效，请重新发送邮件";return false}
}
async function start(){initClient();if(location.hash.includes("error=")){history.replaceState(null,"",location.pathname+"#history");msg("邮件链接失效，请重新申请")}if(location.hash.includes("type=recovery")||location.hash.includes("reset")||location.search.includes("code=")){ $("home").hidden=true;$("browse").hidden=true;$("reset").hidden=false;const ok=await recoverySession();history.replaceState(null,"",location.pathname);$("savePassword").disabled=!ok;if(!ok)$("resetMessage").textContent="重置链接失效，请重新申请";return }
  await show();
  db.auth.onAuthStateChange((event,session)=>{
    if(event==="SIGNED_OUT" || (event==="SIGNED_IN" && account?.id!==session?.user.id)){
      clearHistory();account=session?.user||null;
      $("account").textContent="";$("password").value="";
      setTimeout(switchPage,0);
    }
  });
}
$("forgot").onclick=async()=>{const email=$("email").value.trim();if(!email){msg("请先输入注册邮箱");return}const r=await db.auth.resetPasswordForEmail(email,{redirectTo:location.origin+location.pathname});msg(r.error?r.error.message:"重置邮件已发送，请检查邮箱")};$("signin").onclick=async()=>{const r=await db.auth.signInWithPassword({email:$("email").value,password:$("password").value});if(r.error)msg(r.error.message);else { $("password").value="";show() }};$("signup").onclick=async()=>{const r=await db.auth.signUp({options:{emailRedirectTo:location.origin+location.pathname},email:$("email").value,password:$("password").value});msg(r.error?r.error.message:"注册成功，请查收确认邮件")};$("savePassword").onclick=async()=>{const a=$("newPassword").value,b=$("newPassword2").value;if(a.length<6){$("resetMessage").textContent="密码至少 6 位";return}if(a!==b){$("resetMessage").textContent="两次密码不一致";return}const session=(await db.auth.getSession()).data.session;if(!session){$("resetMessage").textContent="重置链接已失效，请重新发送邮件";return}const r=await db.auth.updateUser({password:a});$("resetMessage").textContent=r.error?r.error.message:"密码已更新，请返回登录";if(!r.error)setTimeout(()=>{history.replaceState(null,"",location.pathname+"#history");location.reload()},1200)};$("logout").onclick=async()=>{clearHistory();await db.auth.signOut();location.reload()};$("refresh").onclick=()=>games(view.user,true);window.addEventListener("DOMContentLoaded",start,{once:true});




