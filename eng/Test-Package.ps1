#Requires -Version 7.4
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path $PSScriptRoot
$id = 'BinaryCoffee.AnyDataBaseFluent'
$version = ([xml](Get-Content -Raw "$root/AnyDataBaseFluent/AnyDataBaseFluent.csproj")).Project.PropertyGroup.Version
$feed = Join-Path $root 'artifacts'
$package = [IO.Compression.ZipFile]::OpenRead("$feed/$id.$version.nupkg")
try {
    $reader = [IO.StreamReader]::new($package.GetEntry("$id.nuspec").Open())
    try { $metadata = ([xml]$reader.ReadToEnd()).package.metadata }
    finally { $reader.Dispose() }

    if ($metadata.id -cne $id -or $metadata.version -ne $version -or
        $metadata.icon -cne 'binarycoffee.png' -or $metadata.readme -cne 'README.md' -or
        $metadata.iconUrl -or $metadata.dependencies.group.dependency -or
        !$package.GetEntry('lib/net10.0/AnyDataBaseFluent.dll')) {
        throw 'Unexpected NuGet package metadata or dependencies.'
    }

    $notes = (Get-Content -Raw "$root/CHANGELOG.md").Trim().ReplaceLineEndings()
    if ($metadata.releaseNotes.Trim().ReplaceLineEndings() -cne $notes) {
        throw 'The package release notes differ from CHANGELOG.md.'
    }

    foreach ($file in 'image/binarycoffee.png', 'README.md') {
        $stream = $package.GetEntry((Split-Path $file -Leaf)).Open()
        try { $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
        finally { $stream.Dispose() }
        if ($hash -ne (Get-FileHash "$root/$file").Hash) { throw "Package mismatch for $file" }
    }
}
finally { $package.Dispose() }

# A fresh package cache prevents a previously installed build from hiding mistakes.
$dotnet = (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source
$readme = (Get-Content -Raw "$root/README.md").ReplaceLineEndings("`n")
$programs = [regex]::Matches($readme, '(?s)```csharp\n(.*?)\n```')
$outputs = [regex]::Matches($readme, '(?s)```sql\n(.*?)\n```')
if ($programs.Count -ne 2 -or $outputs.Count -ne 2) { throw 'Expected two README examples.' }

$temp = [IO.Directory]::CreateTempSubdirectory('AnyDataBaseFluent-')
$cache = $env:NUGET_PACKAGES
Push-Location $temp.FullName
try {
    $env:NUGET_PACKAGES = Join-Path $temp.FullName 'packages'
    Copy-Item "$root/global.json" .
    & $dotnet new console --framework net10.0 --name ShopSchema --no-restore
    Set-Location ShopSchema
    & $dotnet package add $id --version $version --source $feed
    for ($i = 0; $i -lt $programs.Count; $i++) {
        Set-Content -LiteralPath Program.cs -Value $programs[$i].Groups[1].Value
        & $dotnet build --configuration Release --no-restore
        $sql = & $dotnet bin/Release/net10.0/ShopSchema.dll
        if ($i -eq 0) { $sql = Get-Content -LiteralPath shop.sql }
        if (($sql -join "`n") -cne $outputs[$i].Groups[1].Value) {
            throw "README example $($i + 1) produced different SQL."
        }
    }
    & $dotnet tool install "$id.Cli" --version $version --source $feed --tool-path ../tools
    $cli = if ($IsWindows) { '../tools/adbf.exe' } else { '../tools/adbf' }
    $example = "$root/examples/shop-v2.json"
    & $cli validate $example
    $expected = & $cli generate $example
    $code = & $cli code $example
    Set-Content -LiteralPath Program.cs -Value $code
    Add-Content -LiteralPath Program.cs -Value 'await database.WriteAsync(Console.Out);'
    & $dotnet build --configuration Release --no-restore
    $actual = & $dotnet bin/Release/net10.0/ShopSchema.dll
    if (($actual -join "`n") -cne ($expected -join "`n")) {
        throw 'Generated C# did not reproduce the CLI output.'
    }
    Write-Host "Verified $id $version, the README examples, the installed CLI and generated C#."
}
finally {
    Pop-Location
    $env:NUGET_PACKAGES = $cache
    $parent = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())
    if ($temp.Parent.FullName -eq $parent -and $temp.Name.StartsWith('AnyDataBaseFluent-')) {
        Remove-Item -LiteralPath $temp.FullName -Recurse -Force
    }
}
