import { mkdirSync, readFileSync, writeFileSync, copyFileSync, cpSync } from "node:fs";
import { createHash } from "node:crypto";

const sdk = "node_modules/@supabase/supabase-js";
mkdirSync("dist", { recursive: true });
let html = readFileSync("index.html", "utf8")
  .replace("https://cdn.jsdelivr.net/npm/@supabase/supabase-js@2", "supabase.js");
cpSync("thumbs","dist/thumbs",{recursive:true});
for (const file of ["supabase.js", "style.css", "app.js", "history.js", "names.js", "visitor.js","catalog.js","library.js","insights.js"]) {
  const bytes = readFileSync(file === "supabase.js" ? sdk + "/dist/umd/supabase.js" : file);
  const hash = createHash("sha256").update(bytes).digest("hex").slice(0, 12);
  html = html.replace(new RegExp(file.replace(".", "\\.") + "(?:\\?v=\\d+)?", "g"), file + "?v=" + hash);
  writeFileSync("dist/" + file, bytes);
}
copyFileSync(sdk + "/LICENSE", "dist/supabase-license.txt");
writeFileSync("dist/index.html", html);
