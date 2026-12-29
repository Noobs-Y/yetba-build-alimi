# 옛바 빌드 알리미 - 배포용 빌드 스크립트
# 사용: powershell -ExecutionPolicy Bypass -File build.ps1
# 결과: release\옛바빌드알리미.exe (음성·기본 빌드목록 내장, 단일 파일)
#       release\옛바빌드알리미.zip (exe + 사용법.txt + 굴그림 폴더 + 펫 폴더)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$wm = "C:\Windows\System32\WinMetadata"
$speech = "C:\Windows\Microsoft.NET\assembly\GAC_MSIL\System.Speech\v4.0_4.0.0.0__31bf3856ad364e35\System.Speech.dll"
New-Item -ItemType Directory -Force obj, release | Out-Null

# 음성 mp3들을 voices.bin 하나로 묶기
$files = Get-ChildItem "voices" -Filter *.mp3
$ms = New-Object IO.MemoryStream
$bw = New-Object IO.BinaryWriter($ms)
$bw.Write([int]$files.Count)
foreach ($f in $files) {
    $name = [Text.Encoding]::UTF8.GetBytes([IO.Path]::GetFileNameWithoutExtension($f.Name))
    $data = [IO.File]::ReadAllBytes($f.FullName)
    $bw.Write([int]$name.Length); $bw.Write($name)
    $bw.Write([int]$data.Length); $bw.Write($data)
}
$bw.Flush()
[IO.File]::WriteAllBytes("$PSScriptRoot\obj\voices.bin", $ms.ToArray())
Copy-Item "src\buildlist.txt" "obj\buildlist.txt" -Force

# 유튜브 재생기(WebView2) dll 압축해서 넣기 (exe 한 파일 유지)
function Gz($src, $dst) {
    $in = [IO.File]::ReadAllBytes((Resolve-Path $src)); $fs = [IO.File]::Create((Join-Path $PSScriptRoot $dst))
    $z = New-Object IO.Compression.GZipStream($fs, [IO.Compression.CompressionLevel]::Optimal); $z.Write($in, 0, $in.Length); $z.Close(); $fs.Close()
}
Gz "lib\webview2\Microsoft.Web.WebView2.Core.dll" "obj\Microsoft.Web.WebView2.Core.dll.gz"
Gz "lib\webview2\Microsoft.Web.WebView2.WinForms.dll" "obj\Microsoft.Web.WebView2.WinForms.dll.gz"
Gz "lib\webview2\WebView2Loader.dll" "obj\WebView2Loader.dll.gz"

$out = "release\옛바빌드알리미.exe"
& "$fw\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /nowarn:1690 "/out:$out" `
    /r:System.Drawing.dll /r:System.Windows.Forms.dll "/r:$speech" "/r:$fw\System.Runtime.dll" "/r:$fw\System.IO.Compression.dll" `
    "/r:$wm\Windows.Foundation.winmd" "/r:$wm\Windows.Media.winmd" "/r:$wm\Windows.Graphics.winmd" `
    "/r:$wm\Windows.Storage.winmd" "/r:$wm\Windows.Globalization.winmd" `
    "/resource:obj\voices.bin,voices.bin" "/resource:obj\buildlist.txt,buildlist.txt" "/resource:src\oldpics.txt,oldpics.txt" "/resource:src\portals.txt,portals.txt" "/resource:src\ex_map.png,ex_map.png" "/resource:src\ex_profile.png,ex_profile.png" "/resource:src\ex_cave.jpg,ex_cave.jpg" `
    "/r:lib\webview2\Microsoft.Web.WebView2.Core.dll" "/r:lib\webview2\Microsoft.Web.WebView2.WinForms.dll" `
    "/resource:obj\Microsoft.Web.WebView2.Core.dll.gz,Microsoft.Web.WebView2.Core.dll.gz" "/resource:obj\Microsoft.Web.WebView2.WinForms.dll.gz,Microsoft.Web.WebView2.WinForms.dll.gz" "/resource:obj\WebView2Loader.dll.gz,WebView2Loader.dll.gz" `
    "/resource:펫\평소.png,pet0.png" "/resource:펫\웃음.png,pet1.png" "/resource:펫\잠.png,pet2.png" "/resource:펫\놀람.png,pet3.png" `
    "/resource:src\fx\k0.png,fx_k0.png" "/resource:src\fx\k1.png,fx_k1.png" "/resource:src\fx\k2.png,fx_k2.png" "/resource:src\fx\k3.png,fx_k3.png" "/resource:src\fx\e0.png,fx_e0.png" "/resource:src\fx\e1.png,fx_e1.png" "/resource:src\fx\e2.png,fx_e2.png" "/resource:src\fx\e3.png,fx_e3.png" "/resource:src\fx\e4.png,fx_e4.png" "/resource:src\fx\e5.png,fx_e5.png" "/resource:src\fx\e6.png,fx_e6.png" `
    src\Ocr.cs src\Theme.cs src\Deco.cs src\BuildData.cs src\Voice.cs src\Overlay.cs src\MapDigits.cs src\FontDigits.cs src\MapNames.cs src\MapNameDefaults.cs src\ExpOcr.cs src\HuntLog.cs src\Shards.cs src\Kills.cs src\Magi.cs src\ExpOverlay.cs src\StatsForm.cs src\StagePic.cs src\PixelName.cs src\WildMaps.cs src\CaveMaps.cs src\Portals.cs src\FailLog.cs src\WildName.cs src\Updater.cs src\Version.cs src\Todo.cs src\Clock.cs src\TodoForm.cs src\SkillRange.cs src\HuntKeys.cs src\AutoFind.cs src\Arrange.cs src\Pet.cs src\YtPlayer.cs src\Youtube.cs src\Pages.cs src\WinMove.cs src\App.cs
if ($LASTEXITCODE -ne 0) { throw "컴파일 실패" }
# 갓 만든 exe를 백신이 잠깐 잡고 있으면 압축이 실패함 → 풀릴 때까지 최대 15초 기다림
for ($i = 0; $i -lt 30; $i++) {
    try { [IO.File]::Open((Resolve-Path $out), 'Open', 'Read', 'None').Close(); break } catch { Start-Sleep -Milliseconds 500 }
}

$zip = "release\옛바빌드알리미.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path $out, "사용법.txt", "굴그림", "펫" -DestinationPath $zip   # 굴그림\사냥터\N굴.png, 펫 그림 4장 같이 배포 (펫은 첫 배포 zip에만, 업데이트엔 안 넣음)
# 자동 업데이트용 (GitHub 릴리스에 올릴 파일: 이름이 영어여야 함)
Copy-Item $out "release\YetbaBuildAlimi.exe" -Force
Copy-Item $zip "release\YetbaBuildAlimi.zip" -Force   # GitHub은 한글 파일 이름을 default.zip으로 바꿔서 영어 이름으로도 만듦
$pics = "release\gulgrim.zip"
if (Test-Path $pics) { Remove-Item $pics }
Compress-Archive -Path "굴그림" -DestinationPath $pics
Get-ChildItem release | Select-Object Name, Length




