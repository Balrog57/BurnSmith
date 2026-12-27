# PowerShell 7, Windows desktop. Supply the fresh temporary folder printed by Authoring.ps1.
param([Parameter(Mandatory)][string]$Media,[switch]$Nvenc)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$path=(Resolve-Path -LiteralPath $Media).Path
if (!(Test-Path -LiteralPath "$path/hd/BDMV/META/DL/thumbnail_640x360.jpg")) {throw "Missing authoring sample"}
dotnet build "$root/tests/BurnSmith.UiChecks" -c Release
if($LASTEXITCODE){throw "UI build failed"}
$exe=Join-Path $root 'tests/BurnSmith.UiChecks/bin/Release/net10.0-windows/BurnSmith.UiChecks.exe'
$log=[System.IO.Directory]::CreateTempSubdirectory("bs-wpf-").FullName
Write-Output "Logs $log"
function Invoke-WpfCase([string]$Case,[string[]]$Values){
    $start=[Diagnostics.ProcessStartInfo]::new($exe)
    $start.UseShellExecute=$false
    $start.CreateNoWindow=$true
    $start.RedirectStandardOutput=$true
    $start.RedirectStandardError=$true
    $start.StandardOutputEncoding=[Text.Encoding]::UTF8
    $start.StandardErrorEncoding=[Text.Encoding]::UTF8
    foreach($value in $Values){$start.ArgumentList.Add($value)}
    $process=[Diagnostics.Process]::Start($start)
    $outTask=$process.StandardOutput.ReadToEndAsync()
    $errTask=$process.StandardError.ReadToEndAsync()
    if (!$process.WaitForExit(360000)){ $process.Kill($true); throw "$Case timeout" }
    $outTask.Result | Set-Content "$log/$Case.log"
    $errTask.Result | Set-Content "$log/$Case.err"
    if($process.ExitCode){throw "$Case $($errTask.Result)"}
    Write-Output "OK $Case"
}
function New-TestVideo {
    & ffmpeg -nostdin -n -v error @args
    if($LASTEXITCODE){throw 'FFmpeg failed. Use a fresh fixture directory.'}
}
New-TestVideo -f lavfi -i anullsrc=r=48000:cl=stereo -t 307 "$path/long.flac"
New-TestVideo -f lavfi -i testsrc2=s=1280x720:r=24:d=3 -vf format=yuv420p10le "-c:v" libx265 -preset ultrafast -x265-params "log-level=error:max-cll=4000,800:colorprim=bt2020:transfer=smpte2084:colormatrix=bt2020nc" "$path/hdr.mkv"
if(Test-Path "$path/mixed.ts"){throw "Fixture already present"}
foreach($size in '1280x720','640x360'){New-TestVideo -f lavfi -i "testsrc2=s=${size}:r=24:d=2" "-c:v" libx264 -preset ultrafast "$path/$size.ts"}
[IO.File]::WriteAllBytes("$path/mixed.ts",[byte[]]([IO.File]::ReadAllBytes("$path/1280x720.ts")+[IO.File]::ReadAllBytes("$path/640x360.ts")))
foreach($case in @('controls','main','photos','intro','navigation','mixed','dvd','hdmv','bdj','hdr','music')){
    Invoke-WpfCase $case @($case,$path)
}
if($Nvenc){Invoke-WpfCase 'gpu' @('gpu',$path)}
$cover="$path/hd/BDMV/META/DL/thumbnail_640x360.jpg"
Invoke-WpfCase '200' @($cover,'200')
Invoke-WpfCase '500' @($cover,'500','distinct')
