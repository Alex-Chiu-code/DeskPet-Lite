# DeskPet-Lite 安裝：複製到 %LOCALAPPDATA%\Programs\DeskPet-Lite（一鍵更新時是舊版所在的文件夾，見 -Target），建開始菜單快捷方式，按新版刷新已經接入的 AI，然後打開。不需要管理員權限。
# 覆蓋安裝即更新：設置、改的名字、自己加的角色、AI 接入都保留。
# -Update：桌寵右鍵「更新到 …」時由舊版調用（在後臺運行、不彈窗口），出錯寫到 %LOCALAPPDATA%\DeskPet-Lite\update.log
# -Target：一鍵更新時舊版傳它自己所在的文件夾，原地換成新版。以前總是裝到 Programs\DeskPet-Lite，
#   自己解壓在別處（文檔、E 盤……）的人更新完再從原來的位置打開、或開機自啟的還是舊版，每次都提示更新。
#   那個文件夾裡只有 DeskPet-Lite 自己的文件時才原地換；多了別的東西（怕連帶刪掉）就照舊裝到 Programs\DeskPet-Lite
param([switch]$Update, [string]$Target)   # 不能叫 Destination：PowerShell 變量名不分大小寫，會和下面的 $destination 是同一個
$ErrorActionPreference = 'Stop'
$default = Join-Path $env:LOCALAPPDATA 'Programs\DeskPet-Lite'
$destination = $default
$exe = Join-Path $destination 'DeskPet-Lite.exe'
$log = Join-Path $env:LOCALAPPDATA 'DeskPet-Lite\update.log'

function Say($text, $color = 'Gray') {
    if ($Update) { Add-Content -LiteralPath $log -Value ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss ') + $text) -Encoding UTF8 }
    else { Write-Host $text -ForegroundColor $color }
}

# 能不能原地換：是一個裝著 DeskPet-Lite.exe 的文件夾（不是盤符根目錄），裡面每一項新安裝包裡都有（系統自己放的 desktop.ini、Thumbs.db 除外）
function InPlace($dir) {
    try { $dir = [IO.Path]::GetFullPath($dir).TrimEnd('\') } catch { return $null }
    if (-not $dir -or $dir.Length -le 3 -or -not (Test-Path -LiteralPath (Join-Path $dir 'DeskPet-Lite.exe'))) { return $null }
    $known = @(Get-ChildItem -LiteralPath $PSScriptRoot -Force | ForEach-Object { $_.Name }) + 'desktop.ini', 'Thumbs.db'
    $extra = @(Get-ChildItem -LiteralPath $dir -Force | Where-Object { $known -notcontains $_.Name } | ForEach-Object { $_.Name })
    if ($extra.Count -gt 0) { Say "$dir 裡還有別的東西（$($extra -join '、')），不在那裡原地更新，裝到 $default"; return $null }
    # 要在它旁邊建 .new、把它改名：上一層沒有寫權限（比如 Program Files）就換不了
    $probe = Join-Path (Split-Path $dir) ('.deskpet-lite-write-test-' + $PID)
    try { New-Item -ItemType Directory -Path $probe -ErrorAction Stop | Out-Null; Remove-Item -LiteralPath $probe -Force }
    catch { Say "$(Split-Path $dir) 沒有寫權限，不在那裡原地更新，裝到 $default"; return $null }
    return $dir
}

try {
    if ($Update) { New-Item -ItemType Directory -Path (Split-Path $log) -Force | Out-Null }
    if ($Update -and -not $Target) {
        # 1.4.0 及以前的舊版不傳 -Target：看是哪個 DeskPet-Lite.exe 叫起的這個腳本（它這時多半還沒退完），就裝回它那裡。
        # 它已經退出、看不到了，就照舊裝到 Programs\DeskPet-Lite
        try {
            $caller = Get-Process -Id (Get-CimInstance Win32_Process -Filter "ProcessId=$PID").ParentProcessId -ErrorAction Stop
            # 從解壓出來的安裝包本身叫起來的（雙擊 exe 安裝）不算：那是要裝到 Programs\DeskPet-Lite
            if ($caller.ProcessName -eq 'DeskPet-Lite' -and $caller.Path -and [IO.Path]::GetFullPath((Split-Path $caller.Path)) -ne [IO.Path]::GetFullPath($PSScriptRoot)) { $Target = Split-Path $caller.Path }
        } catch { }
    }
    if ($Target) { $here = InPlace $Target; if ($here) { $destination = $here } }
    $exe = Join-Path $destination 'DeskPet-Lite.exe'
    # 只關掉這個位置的 DeskPet-Lite（一鍵更新時舊版自己會退出，這裡等它退乾淨）
    for ($i = 0; $i -lt 20; $i++) {
        $running = @(Get-Process -Name 'DeskPet-Lite' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })
        if ($running.Count -eq 0) { break }
        if ($i -ge 6) { $running | Stop-Process -Force -ErrorAction SilentlyContinue }
        Start-Sleep -Milliseconds 500
    }
    if ([IO.Path]::GetFullPath($PSScriptRoot) -ne [IO.Path]::GetFullPath($destination)) {
        # 接入的 AI（Codex、DeepSeek Harness……）每次調鉤子都會用 Programs\DeskPet-Lite\python\python.exe 跑一下 deskpet-lite-hook.py，一兩秒就結束。
        # 它們在跑時這些文件刪不掉、目錄也改不了名（#24）：先等它們退出，等 10 秒還在就結束掉（只少記一個事件）
        # 只查會從安裝目錄裡跑起來的幾個程序名：讀全部進程的路徑在 Windows 上一次就要一秒多，按次數算的「10 秒」會拖成半分鐘（test.5 實測 37 秒）
        function OurProcesses { @(Get-Process -Name python, pythonw, 'DeskPet-Lite' -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($destination + '\', [StringComparison]::OrdinalIgnoreCase) }) }
        $deadline = (Get-Date).AddSeconds(10)
        while ((OurProcesses).Count -gt 0 -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 500 }
        $busy = OurProcesses
        if ($busy.Count -gt 0) { Say "結束佔用安裝目錄的進程：$(($busy | ForEach-Object { $_.Name + ' ' + $_.Id }) -join '，')"; $busy | Stop-Process -Force -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 500 }

        # 不原地刪（#24：以前先刪舊目錄再複製，刪到一半失敗就留下缺了 characters、integrations 的目錄，之後每次啟動都崩）。
        # 現在新版先完整複製到 DeskPet-Lite.new，再把舊目錄改名成 DeskPet-Lite.old-時間、新目錄改名成 DeskPet-Lite，最後刪舊的。
        # 哪一步失敗都退得回去：舊目錄要麼沒動過、要麼改回原名
        $parent = Split-Path $destination
        $staged = "$destination.new"
        Get-ChildItem -LiteralPath $parent -Directory -Filter "$(Split-Path $destination -Leaf).old-*" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue   # 上次沒刪掉的舊版本
        if (Test-Path -LiteralPath $staged) { Remove-Item -LiteralPath $staged -Recurse -Force }
        New-Item -ItemType Directory -Path $staged -Force | Out-Null
        Copy-Item -Path (Join-Path $PSScriptRoot '*') -Destination $staged -Recurse -Force
        foreach ($need in 'DeskPet-Lite.exe', 'characters', 'web', 'integrations', 'tools', 'python') {
            if (-not (Test-Path -LiteralPath (Join-Path $staged $need))) { Remove-Item -LiteralPath $staged -Recurse -Force -ErrorAction SilentlyContinue; throw "新版本複製不完整（缺少 $need），舊版本沒有動" }
        }
        $old = "$destination.old-" + (Get-Date -Format 'yyyyMMddHHmmss')
        $hadOld = Test-Path -LiteralPath $destination
        if ($hadOld) {
            try { Rename-Item -LiteralPath $destination -NewName (Split-Path $old -Leaf) }
            catch {
                Remove-Item -LiteralPath $staged -Recurse -Force -ErrorAction SilentlyContinue
                throw "舊版本的文件正被別的程序佔用，沒法替換（$($_.Exception.Message)）。舊版本沒有動；請關掉 Codex、DeepSeek Harness 等正在用的 AI 後再更新"
            }
        }
        try { Rename-Item -LiteralPath $staged -NewName (Split-Path $destination -Leaf) }
        catch {
            if ($hadOld) { Rename-Item -LiteralPath $old -NewName (Split-Path $destination -Leaf) -ErrorAction SilentlyContinue }   # 換回舊版本
            throw
        }
        if ($hadOld) { Remove-Item -LiteralPath $old -Recurse -Force -ErrorAction SilentlyContinue }   # 刪不掉（還有文件被佔用）就留著，下次安裝時再清
    }
    # 去掉「從網上下載的」標記：不然由資源管理器打開（AI 開始工作時自動出現）可能會彈安全警告
    Get-ChildItem -LiteralPath $destination -Recurse -File | Unblock-File -ErrorAction SilentlyContinue
    $shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'DeskPet-Lite.lnk'
    $ws = New-Object -ComObject WScript.Shell
    $link = $ws.CreateShortcut($shortcut)
    $link.TargetPath = $exe
    $link.WorkingDirectory = $destination
    $link.IconLocation = (Join-Path $destination 'AppIcon.ico')
    $link.Save()
    Say "已安裝到 $destination" 'Green'

    # 開機自啟指著別處的舊版 DeskPet-Lite.exe（以前在那份裡打開的）：改指這一份，不然每次開機打開的還是舊版
    try {
        $run = Get-ItemProperty -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'DeskPet-Lite' -ErrorAction SilentlyContinue
        $was = if ($run) { $run.'DeskPet-Lite'.Trim('"') } else { $null }
        if ($was -and $was -like '*\DeskPet-Lite.exe' -and $was -ne $exe) {
            Set-ItemProperty -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'DeskPet-Lite' -Value "`"$exe`""
            Say "開機自啟原來指著 $was，改成 $exe"
        }
    } catch { Say "改開機自啟失敗：$_" 'Yellow' }

    # 已經接入的 AI 按新版刷新一遍（沒接入過的不動）；失敗不影響安裝
    try {
        $ErrorActionPreference = 'Continue'   # PowerShell 5.1 會把 Python 的 stderr 當成錯誤，這裡不能因此中斷
        $env:PYTHONIOENCODING = 'utf-8'
        try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch { }
        $out = & (Join-Path $destination 'python\python.exe') (Join-Path $destination 'tools\integrate.py') refresh 2>&1 | Out-String
        if ($out.Trim()) { Say $out.Trim() }
    } catch { Say "刷新 AI 接入失敗：$_（可以在桌寵右鍵「接入 AI」裡手動更新）" 'Yellow' }

    if (-not $Update) { Write-Host '右鍵桌寵 →「接入 AI」，把你用的 AI 接上。' }
    Start-Process -FilePath $exe
} catch {
    Say "安裝失敗：$_" 'Red'
    if ($Update) {
        # 一鍵更新失敗時把舊版（如果還在）重新打開，並且明說沒裝上——以前只寫日誌，用戶完全不知道
        if (Test-Path -LiteralPath $exe) { Start-Process -FilePath $exe }
        try {
            Add-Type -AssemblyName PresentationFramework
            [System.Windows.MessageBox]::Show("更新沒裝上：$_`n`nDeskPet-Lite 還是原來的版本，可以稍後在右鍵菜單裡再點更新。", 'DeskPet-Lite') | Out-Null
        } catch { }
    }
    exit 1
}
