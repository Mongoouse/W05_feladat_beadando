# MeetingNotes API - W05 statisztika: mesterseges tesztadat betoltese vagy torlese.
# A ket tesztfelhasznalonak mar leteznie kell (09_UJ_FELHASZNALO.bat).
# Csak "e05e..." azonositoju rekordokat ir vagy torol; valodi megbeszelest nem erint.
param([string]$ApiDirectory = "", [switch]$Remove)
$ErrorActionPreference = 'Stop'
if (-not $ApiDirectory) { $ApiDirectory = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path }
$ApiDirectory = (Resolve-Path $ApiDirectory).Path
Write-Host '[GDE MeetingNotes] W05 statisztika - tesztadat' -ForegroundColor Cyan

if ($Remove) {
    $mode = '--w05-testdata-remove'
} else {
    $mode = '--w05-testdata'
    $env:MEETINGNOTES_W05_USER_A = (Read-Host 'A tesztfelhasznalo e-mail cime (10 rekord)').Trim()
    $env:MEETINGNOTES_W05_USER_B = (Read-Host 'B tesztfelhasznalo e-mail cime (3 rekord)').Trim()
}

Push-Location $ApiDirectory
$tempRoot = $null
try {
    if (Test-Path -LiteralPath '.\MeetingNotesAPI.dll' -PathType Leaf) {
        & dotnet '.\MeetingNotesAPI.dll' $mode
    } elseif (Test-Path -LiteralPath '.\MeetingNotesAPI.csproj' -PathType Leaf) {
        # A futo API-t nem kell leallitani: ideiglenes masolatbol forditunk,
        # de az eredeti private/ SQLite adatbazist hasznaljuk (--contentRoot).
        $tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("MeetingNotes_W05_" + [Guid]::NewGuid().ToString('N'))
        $tempSource = Join-Path $tempRoot 'source'
        $tempPublished = Join-Path $tempRoot 'publish'
        [void](New-Item -ItemType Directory -Path $tempSource -Force)
        & robocopy.exe $ApiDirectory $tempSource /E /XJ /R:1 /W:1 /NP /NFL /NDL /NJH /NJS `
            /XD 'bin' 'obj' 'publish' 'private' '.git' '.vs' 'TestResults'
        if ($LASTEXITCODE -ge 8) { throw "Nem sikerult az ideiglenes projektmasolat (robocopy hibakod: $LASTEXITCODE)." }
        & dotnet publish (Join-Path $tempSource 'MeetingNotesAPI.csproj') --configuration Release `
            --output $tempPublished --no-self-contained --nologo '-p:UseAppHost=false'
        if ($LASTEXITCODE -ne 0) { throw "A .NET publish sikertelen (hibakod: $LASTEXITCODE)." }
        & dotnet (Join-Path $tempPublished 'MeetingNotesAPI.dll') $mode --contentRoot $ApiDirectory
    } else {
        throw 'MeetingNotesAPI.dll vagy .csproj nem talalhato az API gyokerben.'
    }
    if ($LASTEXITCODE -ne 0) { throw "A W05 tesztadat muvelet sikertelen (hibakod: $LASTEXITCODE)." }
} finally {
    Pop-Location
    if ($tempRoot -and (Test-Path -LiteralPath $tempRoot)) {
        Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
    Remove-Item Env:MEETINGNOTES_W05_USER_A -ErrorAction SilentlyContinue
    Remove-Item Env:MEETINGNOTES_W05_USER_B -ErrorAction SilentlyContinue
}
Write-Host '[OK] Kesz.' -ForegroundColor Green
