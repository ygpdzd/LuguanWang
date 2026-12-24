# 炉管王云端战绩网站

## Cloudflare Workers 自动部署

原 Worker `luguanwang` → Settings → Builds → Connect，连接 GitHub 的
`ygpdzd/LuguanWang`，生产分支 `website`，根目录 `cloud-site`，构建命令
`npm run build`，部署命令 `npx wrangler@4.177.0 deploy`。只上传 dist 中的网页资源。
首次启用访客统计需在 Supabase SQL Editor 执行仓库根目录的 visitor_stats.sql。

## 腾讯云 EdgeOne Pages 预览

1. 在仓库根目录运行 `pwsh -File tools/build-edgeone.ps1`，得到 `bin/luguanwang-edgeone.zip`。包内仅含网页、中文索引和固定版本的登录组件及许可。
2. 使用腾讯云中国站登录，选择独立的测试项目，上传 ZIP，环境选择 Preview。命令行可用 `npx --yes edgeone@1.5.0 login --site china`，再运行 `npx --yes edgeone@1.5.0 pages deploy bin/luguanwang-edgeone.zip -n luguanwang-history-test -e preview`。部署前确认该项目名未被其他业务使用。
3. 在 Supabase Authentication → URL Configuration → Redirect URLs 添加实际的 HTTPS 预览地址（含末尾 /）。保留本地地址，避免通配第三方域名。预览域名变化时同步更新，测试结束删除失效地址。
4. 用测试账号核对登录、邮件回跳、单打和双打、刷新及详情。摘要仅在当前标签页按账号缓存 60 秒，点击刷新可立即重新获取；对局详情只在内存中保留。

这是纯静态网站，可免费部署到 Cloudflare Pages、GitHub Pages 或 Netlify。

1. 在 Supabase SQL Editor 执行根目录的 supabase_schema.sql，确认 games 表启用 RLS。
2. 在 Supabase Authentication 开启 Email provider。若不想验证邮箱，可关闭 Confirm email。
3. 部署 cloud-site 目录，构建命令留空。
4. 网页只使用 publishable/anon key，不能放 service role key。RLS 只允许用户读取自己的 games。

网页登录后只查询当前账号的终局摘要。单打和双打分别统计，每页展示 12 场；点进对局才读取完整记录，最近 4 场保存在当前页面内存中，刷新战绩或退出时清空。默认打开最后一个记录回合的准备阶段，可切换战斗阶段、点选随从查看效果、展开连续事件及原始记录。

names.js 是本地中文卡名和英雄技能编号索引。网页使用云端对局记录，不包含桌面端本地战斗快照、模拟引擎或逐帧动画。
