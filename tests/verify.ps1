[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Exe, [string]$Screens)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (![Environment]::Is64BitProcess -or [Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Use x64 Windows PowerShell with -STA.' }
Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem,WindowsBase,PresentationCore,PresentationFramework,System.Xaml
. "$PSScriptRoot\Fixtures.ps1"
function Check([bool]$ok, [string]$note) {
    if (!$ok) { throw "Failed — $note" }
}
function Snapshot($folder) {
    (Get-ChildItem -LiteralPath $folder -Recurse -File | Sort-Object FullName | ForEach-Object {
        $_.FullName + $_.LastWriteTimeUtc.Ticks + (Get-FileHash -LiteralPath $_.FullName).Hash
    }) -join "|"
}
$temp = Join-Path ([IO.Path]::GetTempPath()) ('quire-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($temp)
try {
    $good = Join-Path $temp 'shelf'
    New-Library $good
    $bad = Join-Path $temp 'unsafe'
    [void][IO.Directory]::CreateDirectory($bad)
    $cases = @{protected='protected'; traversal='path'; duplicate='path'; entity='xml'; tooBig='limit'; escape='path'; href='path'; remote='path'; zipflag='protected'}
    $cases += @{extraRoot='path'; directoryEntity='xml'; rights='protected'; localFlag='protected'; deep='path'}
    foreach ($key in $cases.Keys) { New-Book "$bad\$key.epub" 1 $key }
    [IO.File]::WriteAllText("$bad\bad.epub",'broken')
    $cases['bad']='invalid'
    $large = [IO.File]::Create("$bad\oversize.epub")
    try { $large.SetLength(128MB + 1) } finally { $large.Dispose() }
    $cases['oversize']='limit'
    $before = Snapshot $good
    Check (@(Get-ChildItem $good -File -Recurse).Count -eq 100) 'fixture count'
    Check (Test-Path -LiteralPath $Exe -PathType Leaf) 'missing release application'
    $assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
    Check ($assembly.GetName().Name -eq 'LXQuireCove' -and $assembly.GetName().ProcessorArchitecture -eq 'Amd64') 'release identity'
    $roots = [string[]]@("$good\North","$good\South","$good\North\Bay",$bad)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $all = [Quire.Library]::Scan($roots,[Threading.CancellationToken]::None,$null)
    $sw.Stop()
    $books = @($all | Where-Object {!$_.Reason})
    Check ($books.Count -eq 100 -and $all.Count -eq (100+$cases.Count)) 'cross-folder catalog and deduplication'
    foreach ($row in $all) {
        if ($row.Reason) { Check ($row.Reason -eq $cases[[IO.Path]::GetFileNameWithoutExtension($row.Path)]) ("rejection " + $row.FileName + " " + $row.Reason) }
    }
    Check (@($books | Where-Object {$_.MissingVolume}).Count -eq 20) 'missing volume only within series'
    Check (@($books | Where-Object {$_.Missing}).Count -eq 22) 'missing title, author, series and volume overlap'
    Check (@($books | Where-Object {$_.Authors -contains '沈砚'}).Count -eq 10) 'coauthor across ten series'
    Check (@($books | Where-Object {$_.Authors -contains '唐望舒'}).Count -eq 10) 'CJK'
    Check (@($books | Where-Object {$_.Series -eq 'مرافئ'}).Count -eq 9) 'Arabic'
    $amber = @($books | Where-Object {$_.Series -eq 'Amber Sound'})
    Check (($amber.Volume -join ',') -eq '1,2,2.5,4,5,6,9,10,,') 'decimal, double digit and missing order'
    Check ($amber[1].Title -eq 'A Copper Tide') 'title'
    Check (($books|Where-Object FileName -eq 'folio-046.epub').Title -eq '') 'missing title'
    $extras = Join-Path $temp 'special'
    [void][IO.Directory]::CreateDirectory($extras)
    foreach ($k in 'invalid-volume','collection','long') { New-Book "$extras\$k.epub" 1 $k }
    $special = [Quire.Library]::Scan([string[]]@($extras),[Threading.CancellationToken]::None,$null)
    Check (($special|Where-Object FileName -eq 'invalid-volume.epub').MissingVolume) 'unusable index'
    Check (($special|Where-Object FileName -eq 'collection.epub').Series -eq '') 'set is not series'
    $canceled = $false
    try { [void][Quire.Library]::Scan($roots,[Threading.CancellationToken]::new($true),$null) } catch { $canceled = $_.Exception.GetBaseException() -is [OperationCanceledException] }
    Check $canceled 'scan cancellation'
    $missingRoot = [Quire.Library]::Scan([string[]]@("$temp\absent"),[Threading.CancellationToken]::None,$null)
    Check ($missingRoot[0].Reason -eq 'access') 'unavailable source'
    $file = "$temp\index.csv"
    [Quire.Library]::Export($file,$all,$false)
    $rows = Import-Csv -LiteralPath $file -Encoding UTF8
    Check ($rows.Count -eq $all.Count -and $rows[0].Title -eq $books[0].Title -and $rows[0].Path -eq $books[0].Path) 'CSV contents'
    foreach ($out in $file,"$temp\new.epub",$amber[0].Path) {
        $rejected = $false
        try { [Quire.Library]::Export($out,$all,$true) } catch { $rejected=$true }
        Check $rejected 'existing file or wrong extension'
    }
    $tricky = [Quire.Book]::new()
    $tricky.Path = 'sample.epub'
    $tricky.Title = '  =SUM(1,3)"'
    [Quire.Library]::Export("$temp\safe.csv",[Quire.Book[]]@($tricky),$true)
    Check ((Import-Csv "$temp\safe.csv" -Encoding UTF8).'书名' -ceq ("'" + $tricky.Title)) 'formula guard and CSV quotes'
    Write-Output ("PASS 100 books plus {0} rejected in {1} ms, OPF, limits, cancellation and CSV" -f $cases.Count,$sw.ElapsedMilliseconds)
    . "$PSScriptRoot\Gui.ps1"
    Check ((Snapshot $good) -ceq $before) 'source paths, timestamps and hashes'
    Write-Output 'PASS original files unchanged'
} finally {
    $target = [IO.Path]::GetFullPath($temp)
    if ([IO.Path]::GetDirectoryName($target).TrimEnd('\') -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($target) -match '^quire-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $target -Recurse -Force
    }
}
