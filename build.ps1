# Builds the app into .\App. Your settings in App\Data are kept.
# -Thumbs also re-renders the picker's preview pictures (needed after adding or changing a scene).
# -Package makes dist\LiveWallpaper-Setup.exe (installer) and dist\LiveWallpaper-portable.zip to give to other PCs.
param([switch]$Thumbs, [switch]$Package)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
function Publish-App {
    dotnet publish "$root\WallpaperEngine.csproj" -c Release -o "$root\App" --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw "Build failed. If the app is running, exit it from the tray first." }
}
$exe = "$root\App\LiveWallpaper.exe"
if (Test-Path $exe) {
    # The app locks its own files, so ask a running copy to close first.
    Start-Process $exe -ArgumentList "--exit" -Wait
    Get-Process LiveWallpaper -ErrorAction SilentlyContinue | Wait-Process -Timeout 10
}
Publish-App
if ($Thumbs) {
    Start-Process "$root\App\LiveWallpaper.exe" -ArgumentList '--shots', "`"$root\Web\thumbs`"" -Wait
    Publish-App
}
Write-Host "Done: $root\App\LiveWallpaper.exe"

if ($Package) {
    # A self-contained copy (no .NET needed on the other PC), zipped, then wrapped into Setup.exe.
    $dist = "$root\dist"
    if (Test-Path $dist) { Remove-Item "$dist\*" -Recurse -Force }
    New-Item -ItemType Directory -Force $dist | Out-Null
    dotnet publish "$root\WallpaperEngine.csproj" -c Release -r win-x64 --self-contained true -o "$dist\app" --nologo -v quiet -p:DebugType=none
    if ($LASTEXITCODE -ne 0) { throw "Packaging failed." }
    # Personal scenes stay on this PC.
    $personal = "$dist\app\Web\scenes.personal.json"
    if (Test-Path $personal) {
        foreach ($s in (Get-Content $personal -Raw | ConvertFrom-Json)) { Remove-Item "$dist\app\Web\scenes\$($s.id).html", "$dist\app\Web\thumbs\$($s.id).jpg" }
        Remove-Item $personal
    }
    Copy-Item "$root\LICENSE" "$dist\app\LICENSE.txt"
    # Developer documentation is not needed; the licences of the parts inside must travel along.
    Remove-Item "$dist\app\Microsoft.Web.WebView2.*.xml"
    Copy-Item "$root\README.md" "$dist\app\README.txt"
    $lic = New-Item -ItemType Directory "$dist\app\licenses"
    $wv = Get-ChildItem "$env:USERPROFILE\.nuget\packages\microsoft.web.webview2" -Directory | Sort-Object { [version]$_.Name } | Select-Object -Last 1
    $net = Split-Path (Get-Command dotnet).Source
    Copy-Item "$($wv.FullName)\LICENSE.txt" "$lic\WebView2-LICENSE.txt"
    if (Test-Path "$($wv.FullName)\NOTICE.txt") { Copy-Item "$($wv.FullName)\NOTICE.txt" "$lic\WebView2-NOTICE.txt" }
    Copy-Item "$net\LICENSE.txt" "$lic\dotNET-LICENSE.txt"
    Copy-Item "$net\ThirdPartyNotices.txt" "$lic\dotNET-ThirdPartyNotices.txt"
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory("$dist\app", "$dist\package.zip", [IO.Compression.CompressionLevel]::Optimal, $false)
    dotnet publish "$root\installer\Setup.csproj" -c Release -o "$dist\setup" --nologo -v quiet -p:DebugType=none
    if ($LASTEXITCODE -ne 0) { throw "Building the installer failed." }
    Copy-Item "$dist\setup\LiveWallpaperSetup.exe" "$dist\LiveWallpaper-Setup.exe"
    Move-Item "$dist\package.zip" "$dist\LiveWallpaper-portable.zip"
    Remove-Item "$dist\app", "$dist\setup" -Recurse -Force
    Get-ChildItem "$dist\LiveWallpaper-*" | ForEach-Object { "{0}  {1}" -f (Get-FileHash $_.FullName).Hash.ToLower(), $_.Name } | Set-Content "$dist\SHA256SUMS.txt" -Encoding ascii
    Get-ChildItem $dist | ForEach-Object { Write-Host ("{0}  {1:N1} MB" -f $_.FullName, ($_.Length / 1MB)) }
}
