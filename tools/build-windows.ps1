# DeskPet-Lite Windows 打包（在 Windows 上執行；原本的 build-windows.sh 只能在 macOS 上用）
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\build-windows.ps1
# 產出：build\windows\DeskPet-Lite\（可直接執行或跑 install.cmd 安裝）和 build\DeskPet-Lite-Windows.zip
# 需要 .NET SDK：依序找 $env:DOTNET、%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe、PATH 上的 dotnet
# 隨包 Python（只給 AI 工具的鉤子腳本用）：官方 embeddable 版，下載後核對 SHA256

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root

$PyVersion = '3.13.13'
$PySha256 = '8766a8775746235e23cf5aee5027ab1060bb981d93110577adcf3508aa0cbd55'

# ---- 找 dotnet ----
$dotnet = $env:DOTNET
if (-not $dotnet) {
    $local = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
    if (Test-Path -LiteralPath $local) { $dotnet = $local }
    else { $cmd = Get-Command dotnet -ErrorAction SilentlyContinue; if ($cmd) { $dotnet = $cmd.Source } }
}
if (-not $dotnet) { throw '找不到 dotnet：請先安裝 .NET SDK，或用 $env:DOTNET 指定 dotnet.exe' }

$versionText = (Get-Content -LiteralPath 'VERSION' -Raw).Trim()
$assemblyVersion = ($versionText -split '-')[0]

# ---- 編譯 ----
Write-Host "編譯 DeskPet-Lite $versionText ..."
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
& $dotnet build 'app\windows\CrossPet.csproj' -c Release -nologo -v quiet "-p:Version=$assemblyVersion" "-p:InformationalVersion=$versionText"
if ($LASTEXITCODE -ne 0) { throw "編譯失敗（exit $LASTEXITCODE）" }
$bin = Join-Path $root 'app\windows\bin\Release\net48'

# ---- 組裝輸出資料夾 ----
$buildDir = Join-Path $root 'build'
$out = Join-Path $buildDir 'windows\DeskPet-Lite'
# 只刪這個固定位置：確認它確實在 repo 的 build\windows\ 底下
$expected = [IO.Path]::GetFullPath((Join-Path $root 'build\windows\DeskPet-Lite'))
if ([IO.Path]::GetFullPath($out) -ne $expected) { throw "輸出路徑不對：$out" }
# 有人正從這個資料夾跑 DeskPet-Lite（例如桌面捷徑）：先停下來，不然刪到一半被鎖住，留下缺檔的資料夾
$running = Get-Process -Name 'DeskPet-Lite' -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($expected, [StringComparison]::OrdinalIgnoreCase) }
if ($running) { throw "DeskPet-Lite 正從 $expected 執行中（PID $($running.Id -join ', ')），請先結束它再打包" }
if (Test-Path -LiteralPath $expected) { Remove-Item -LiteralPath $expected -Recurse -Force }
New-Item -ItemType Directory -Force -Path (Join-Path $out 'tools') | Out-Null

Copy-Item -LiteralPath (Join-Path $bin 'DeskPet-Lite.exe'), (Join-Path $bin 'DeskPet-Lite.exe.config') -Destination $out
Copy-Item -Path (Join-Path $bin 'Microsoft.Web.WebView2.*.dll') -Destination $out
Copy-Item -LiteralPath (Join-Path $bin 'runtimes') -Destination $out -Recurse
Copy-Item -LiteralPath 'app\web' -Destination (Join-Path $out 'web') -Recurse

function Copy-Tree([string]$src, [string]$dst, [string[]]$skip = @()) {
    # robocopy：排除 raw、__pycache__、.DS_Store（和 $skip 裡的資料夾）；回傳碼 0–7 都算成功
    & robocopy $src $dst /E /XD raw __pycache__ @skip /XF .DS_Store /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "複製 $src 失敗（robocopy $LASTEXITCODE）" }
    $global:LASTEXITCODE = 0
}
# 私人角色不打包：git 忽略的角色資料夾（寫在 .git/info/exclude 或 .gitignore）只留在本機，不進安裝包
$private = @()
if (Get-Command git -ErrorAction SilentlyContinue) {
    $dirs = Get-ChildItem -LiteralPath (Join-Path $root 'characters') -Directory | ForEach-Object { "characters/$($_.Name)/" }
    $private = @(& git -C $root check-ignore $dirs 2>$null | ForEach-Object { ($_.Trim() -replace '^characters/', '').TrimEnd('/') })
    $global:LASTEXITCODE = 0
}
if ($private.Count) { Write-Host "不打包的私人角色：$($private -join '、')" }
Copy-Tree (Join-Path $root 'characters') (Join-Path $out 'characters') $private
Copy-Tree (Join-Path $root 'integrations') (Join-Path $out 'integrations')
Copy-Item -LiteralPath 'tools\integrate.py' -Destination (Join-Path $out 'tools')
foreach ($f in 'VERSION', 'LICENSE', 'app\windows\apps.json', 'app\windows\install.cmd', 'app\windows\install.ps1',
               'app\windows\uninstall.cmd', 'app\windows\uninstall.ps1', 'app\icon\AppIcon.ico') {
    Copy-Item -LiteralPath $f -Destination $out
}

# Windows PowerShell 5.1 讀沒有 BOM 的腳本會用系統編碼解析，中文會亂碼：轉成帶 BOM 的 UTF-8、CRLF
$utf8Bom = New-Object System.Text.UTF8Encoding $true
foreach ($ps in Get-ChildItem -LiteralPath $out -Filter '*.ps1') {
    $text = [IO.File]::ReadAllText($ps.FullName) -replace "`r?`n", "`r`n"
    [IO.File]::WriteAllText($ps.FullName, $text, $utf8Bom)
}

# ---- 隨包 Python ----
$downloads = Join-Path $buildDir 'downloads'
New-Item -ItemType Directory -Force -Path $downloads | Out-Null
$pyZip = Join-Path $downloads "python-$PyVersion-embed-amd64.zip"
if (-not (Test-Path -LiteralPath $pyZip)) {
    Write-Host "下載 Python $PyVersion embeddable ..."
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -UseBasicParsing "https://www.python.org/ftp/python/$PyVersion/python-$PyVersion-embed-amd64.zip" -OutFile $pyZip
}
$hash = (Get-FileHash -LiteralPath $pyZip -Algorithm SHA256).Hash.ToLowerInvariant()
if ($hash -ne $PySha256) {
    Remove-Item -LiteralPath $pyZip -Force
    throw "Python 安裝包校驗失敗（$hash），已刪除，請重新執行"
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::ExtractToDirectory($pyZip, (Join-Path $out 'python'))

# ---- 打成 zip（最上層資料夾是 DeskPet-Lite）----
$zip = Join-Path $buildDir 'DeskPet-Lite-Windows.zip'
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
[IO.Compression.ZipFile]::CreateFromDirectory($out, $zip, [IO.Compression.CompressionLevel]::Optimal, $true)
$mb = [math]::Round((Get-Item -LiteralPath $zip).Length / 1MB, 1)
Write-Host "完成：$out" -ForegroundColor Green
Write-Host "壓縮檔：$zip（$mb MB）" -ForegroundColor Green
