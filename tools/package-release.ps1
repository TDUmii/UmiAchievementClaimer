param(
    [switch]$SkipBuild,
    [switch]$SkipTests,
    [switch]$Preview
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $projectRoot
try {
    if (-not $SkipTests) {
        if ($SkipBuild) {
            & (Join-Path $projectRoot 'tests\run-ui.ps1') -SkipBuild -Preview:$Preview
        } else {
            & (Join-Path $projectRoot 'tests\run-ui.ps1') -Preview:$Preview
        }
        if ($LASTEXITCODE -ne 0) { throw "UI regression failed." }
    } elseif (-not $SkipBuild) {
        & (Join-Path $projectRoot 'build.ps1') -Preview:$Preview
    }

    $distribution = if ($Preview) { Join-Path $projectRoot 'build\preview' } else { Join-Path $projectRoot 'dist' }
    $binary = Join-Path $distribution 'UmiAchievementClaimer.exe'
    if (-not (Test-Path -LiteralPath $binary)) { throw "Missing application executable at $binary" }
    $source = [IO.File]::ReadAllText((Join-Path $projectRoot 'src\Properties\AssemblyInfo.cs'))
    $versionMatch = [regex]::Match($source, 'AssemblyVersion\("(\d+\.\d+\.\d+)\.\d+"\)')
    if (-not $versionMatch.Success) { throw 'Could not determine application version.' }
    $version = $versionMatch.Groups[1].Value
    $binaryVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($binary).FileVersion
    if (([Version]$binaryVersion).ToString(3) -ne $version) { throw "Version mismatch. Rebuild the selected application first." }
    $suffix = if ($Preview) { '-preview' } else { '' }
    $output = Join-Path $distribution ('UmiAchievementClaimer-v' + $version + $suffix + '-windows-x64-portable.zip')
    $folder = Join-Path $distribution ('portable-stage-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
    try {
        Copy-Item -LiteralPath $binary -Destination $folder -Force
        Copy-Item -LiteralPath (Join-Path $projectRoot 'README.md') -Destination $folder -Force
        $exeHash = (Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash
        [IO.File]::WriteAllText((Join-Path $folder 'SHA256SUMS.txt'),
            $exeHash + '  UmiAchievementClaimer.exe' + [Environment]::NewLine,
            [Text.UTF8Encoding]::new($false))
        if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output -Force }
        Compress-Archive -LiteralPath @(
            (Join-Path $folder 'UmiAchievementClaimer.exe'),
            (Join-Path $folder 'README.md'),
            (Join-Path $folder 'SHA256SUMS.txt')
        ) -DestinationPath $output -CompressionLevel Optimal
    } finally {
        if (Test-Path -LiteralPath $folder) {
            $stage = [IO.Path]::GetFullPath($folder)
            if ([IO.Path]::GetDirectoryName($stage) -ne [IO.Path]::GetFullPath($distribution) -or
                [IO.Path]::GetFileName($stage) -notmatch '^portable-stage-[0-9a-f]{32}$') { throw 'Refusing to clean an unexpected staging folder.' }
            Remove-Item -LiteralPath $stage -Recurse -Force
        }
    }
    $zipHash = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash
    $checksumPath = Join-Path $distribution 'SHA256SUMS.release.txt'
    [IO.File]::WriteAllLines($checksumPath, @(
        "$exeHash  UmiAchievementClaimer.exe",
        "$zipHash  $(Split-Path $output -Leaf)"
    ), [Text.UTF8Encoding]::new($false))
    Write-Host "Portable release prepared: $output"
    Write-Host "Checksums: $checksumPath"

    if ($Preview) { return }

    # Only after the newest archive and checksums exist, discard older
    # locally generated versions. Git retains source history and CI artifacts.
    Get-ChildItem -LiteralPath (Join-Path $projectRoot 'dist') -Filter 'UmiAchievementClaimer-v*-windows-x64-portable.zip' -File |
        Where-Object { $_.FullName -ne $output } |
        ForEach-Object {
            try {
                Remove-Item -LiteralPath $_.FullName -Force -ErrorAction Stop
                Write-Host ("Removed obsolete portable build: " + $_.Name)
            }
            catch {
                Write-Warning ("Could not remove obsolete archive " + $_.Name + ": " + $_.Exception.Message)
            }
        }
}
finally {
    Pop-Location
}
