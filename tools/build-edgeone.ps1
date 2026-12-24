$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$source = Join-Path $root 'cloud-site'
$build = Join-Path $root 'bin/edgeone-build'
$sdk = Join-Path $build 'node_modules/@supabase/supabase-js'
$dist = Join-Path $build ('preview-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dist | Out-Null
npm.cmd install --prefix $build --ignore-scripts --no-audit --no-fund --save-exact '@supabase/supabase-js@2.121.0'
if ($LASTEXITCODE) { throw 'SDK install failed' }
$html = Get-Content (Join-Path $source 'index.html') -Raw -Encoding UTF8
$html = $html.Replace('https://cdn.jsdelivr.net/npm/@supabase/supabase-js@2','supabase.js')
Copy-Item (Join-Path $sdk 'dist/umd/supabase.js') $dist
Copy-Item (Join-Path $sdk 'LICENSE') (Join-Path $dist 'supabase-license.txt')
Copy-Item (Join-Path $source 'thumbs') $dist -Recurse
Copy-Item (Join-Path $source 'prints') $dist -Recurse
Copy-Item (Join-Path $source 'book.json') $dist
foreach ($file in 'supabase.js','style.css','app.js','history.js','names.js','visitor.js','catalog.js','library.js','insights.js') {
    $path = if ($file -eq 'supabase.js') { Join-Path $dist $file } else { Join-Path $source $file }
    $version = (Get-FileHash $path).Hash.Substring(0,12)
    $html = $html -replace ([regex]::Escape($file)+'(\?v=\d+)?'), ("$file" + '?v=' + $version)
    if ($file -ne 'supabase.js') { Copy-Item $path $dist }
}
[IO.File]::WriteAllText((Join-Path $dist 'index.html'), $html)
$zip = Join-Path $root 'bin/luguanwang-edgeone.zip'
Compress-Archive -Path (Join-Path $dist '*') -DestinationPath $zip -Force
Write-Output $dist
