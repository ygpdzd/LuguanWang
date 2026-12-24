import { mkdirSync, readFileSync, writeFileSync, copyFileSync, cpSync } from "node:fs";
import { createHash } from "node:crypto";

const sdk = "node_modules/@supabase/supabase-js";
mkdirSync("dist", { recursive: true });
let html = readFileSync("index.html", "utf8")
  .replace("https://cdn.jsdelivr.net/npm/@supabase/supabase-js@2", "supabase.js");
cpSync("thumbs","dist/thumbs",{recursive:true});
cpSync("shots","dist/shots",{recursive:true});
cpSync("prints","dist/prints",{recursive:true});
copyFileSync("book.json","dist/book.json");
for (const file of ["supabase.js", "style.css", "app.js", "history.js", "names.js", "visitor.js","catalog.js","library.js","insights.js"]) {
  const bytes = readFileSync(file === "supabase.js" ? sdk + "/dist/umd/supabase.js" : file);
  const hash = createHash("sha256").update(bytes).digest("hex").slice(0, 12);
  html = html.replace(new RegExp(file.replace(".", "\\.") + "(?:\\?v=\\d+)?", "g"), file + "?v=" + hash);
  writeFileSync("dist/" + file, bytes);
}
// Ship only the twelve featured faces, keeping the full collection lazy.
const featuredNumbers=new Set([132443,133474,132790,133860,126343,126239,135962,127128,131140,121132,112400,112001]);
const demoPrints=JSON.parse(readFileSync("book.json","utf8")).filter(c=>featuredNumbers.has(c.n))
  .map(({id,n,name,group,type,art,gift})=>({id,n,name,group,type,art,gift}));
html=html.replace('<script src="library.js',()=>'<script>window.demoPrints='+JSON.stringify(demoPrints).replaceAll("<","\\u003c")+'</script><script src="library.js');
// Start the two public reads before parsing the page. Neither depends on a session.
html = html.replace("<head>", `<head>
<script>
window.startCommunity = () => {
  const read = key => fetch("/api/"+key,{cache:"no-store",signal:AbortSignal.timeout(14000)})
    .then(r=>r.ok?r.json():null).catch(()=>null);
  window.communityStart={overview:read("overview"),rankings:read("rankings")};
};
if (location.hash==="#community" && !new URLSearchParams(location.search).has("code")) window.startCommunity();
</script>`);
// Deliver the small community UI with the document. Defer authentication until parsing finishes.
html = html.replace(/<link rel="stylesheet" href="style\.css[^"]*">/,()=>"<style>"+readFileSync("style.css","utf8")+"</style>")
  .replace(/<script src="([\w-]+\.js)\?v=\w+">\s*<\/script>/g,(tag,file)=>{
    if(file==="supabase.js")return tag.replace("<script ","<script defer ");
    return "<script>"+readFileSync(file,"utf8").replace(/<\/script/gi,"<\\/script")+"</script>";
  });
copyFileSync(sdk + "/LICENSE", "dist/supabase-license.txt");
writeFileSync("dist/index.html", html);
