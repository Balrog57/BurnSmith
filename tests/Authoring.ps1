# PowerShell 7. Run after dotnet build BurnSmith.slnx -c Release.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$cli = Join-Path $root 'src/BurnSmith.Cli/bin/Release/net10.0-windows/BurnSmith.Cli.exe'
$dir = [System.IO.Directory]::CreateTempSubdirectory('BurnSmith-authoring-').FullName
$oldMedia = $env:BS_MEDIA_TESTS
$oldHd = $env:BS_HD_TEST
function Invoke-AuthoringCheck {
    param([string]$Tool, [string[]]$Arguments)
    & $Tool @Arguments 2>&1 | ForEach-Object {
        if ("$_" -match 'warning: no (picture|thumbnail)') { throw "$_" }
        Write-Output $_
    }
    if ($LASTEXITCODE -ne 0) { throw "$Tool $Arguments ($LASTEXITCODE)" }
}
try {
    Write-Output "Dossier de test $dir"
    $clip = Join-Path $dir 'test.mkv'
    $intro = Join-Path $dir 'intro.mkv'
    $sub = Join-Path $dir 'test.fr.srt'
    Set-Content -LiteralPath $sub -Encoding ascii -Value "1`n00:00:01,000 --> 00:00:05,000`nExemple"
    Invoke-AuthoringCheck ffmpeg @('-v','error','-f','lavfi','-i','testsrc2=s=1280x720:r=24:d=6','-f','lavfi','-i','sine=sample_rate=48000:d=6','-c:a','ac3','-c:v','libx264','-preset','ultrafast',$clip)
    Invoke-AuthoringCheck ffmpeg @('-v','error','-i',$clip,'-t','1.5','-c','copy',$intro)
    $common = @('--video',$clip,'--chapter-at','0,2,4','--sub-file',$sub,'--allow-conversion','--design','Salle obscure')
    Invoke-AuthoringCheck $cli (@('bd')+$common+@('--menu-mode','hdmv','--popup','--loop','--loop-seconds','5','--out',"$dir/hd"))
    foreach ($size in '416x240','640x360') {
        if ((Get-Item "$dir/hd/BDMV/META/DL/thumbnail_$size.jpg").Length -lt 100) { throw "Vignette absente $size" }
    }
    foreach ($mode in 'bdj','hdmv') {
        Invoke-AuthoringCheck $cli (@('bd')+$common+@('--video',$intro,'--intro','--popup','--menu-mode',$mode,'--out',"$dir/pop$mode"))
    }
    Invoke-AuthoringCheck $cli (@('dvd')+$common+@('--out',"$dir/dvd"))
    $pts = @(& ffprobe -v error -select_streams s:0 -show_entries packet=pts_time -of csv=p=0 "$dir/dvd/VIDEO_TS/VTS_01_1.VOB" | Where-Object { $_ -match '^\d' })
    if ($pts.Count -ne 3 -or [Math]::Abs(([double]$pts[1]-[double]$pts[0])-1) -gt .04 -or [Math]::Abs(([double]$pts[2]-[double]$pts[0])-3) -gt .04) { throw "Horodatage DVD incorrect $pts" }
    $env:BS_HD_TEST = "$dir/hd/BDMV/STREAM"
    $env:BS_MEDIA_TESTS = '1'
    Invoke-AuthoringCheck dotnet @('test',"$root/tests/BurnSmith.Tests",'-c','Release','--no-restore')
}
finally {
    $env:BS_HD_TEST = $oldHd
    $env:BS_MEDIA_TESTS = $oldMedia
    Write-Output "Exports conservés dans $dir"
}
