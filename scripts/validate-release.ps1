[CmdletBinding()]
param(
    [string]$Tag = $env:RELEASE_TAG,
    [switch]$RequireKeys,
    [switch]$VerifyPackage
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '../SecRandom4Ci'
$manifest = Get-Content -LiteralPath "$project/manifest.yml" -Raw
function Get-ManifestVersion([string]$Field) {
    $matchesForField = [regex]::Matches($manifest, "(?m)^${Field}:[ \t]*([0-9]+(?:\.[0-9]+){3})[ \t]*\r?$")
    if ($matchesForField.Count -ne 1) { throw "Invalid manifest $Field" }
    return $matchesForField[0].Groups[1].Value
}
$version = Get-ManifestVersion 'version'
$apiVersion = Get-ManifestVersion 'apiVersion'
$projectXml = [xml](Get-Content -LiteralPath "$project/SecRandom4Ci.csproj" -Raw)
$assemblyVersion = [version]$projectXml.Project.PropertyGroup[0].Version
if ($assemblyVersion.Revision -lt 0) { $assemblyVersion = [version]"$assemblyVersion.0" }
if ($version -cne $assemblyVersion.ToString() -or ($Tag -and $Tag -cne $version)) {
    throw 'The tag, manifest.yml version and project Version must agree.'
}
Write-Host "SecRandom.CI $version / ClassIsland $apiVersion"
$keys = 'SECRANDOM_OFFLINE_QR_API_KEY', 'SECRANDOM_SYNC_API_KEY'
if ($RequireKeys) {
    foreach ($key in $keys) {
        if ([Environment]::GetEnvironmentVariable($key) -cnotmatch '\A[a-zA-Z0-9_-]+\z') { throw "Missing or invalid secret $key" }
    }
}
if (!$VerifyPackage) { return }
$path = "$project/cipx/SecRandom4Ci.cipx"
$zip = [IO.Compression.ZipFile]::OpenRead($path)
try {
    foreach ($file in 'manifest.yml','SecRandom4Ci.dll','SecRandom.DrawKit.dll','SecRandom.Integration.Client.dll','SecRandom.Integration.Client.official-proof.json') {
        if (!$zip.GetEntry($file).Length) { throw "Package missing $file" }
    }
    if ($zip.Entries.FullName -match '(^|[\\/])\.env(\.|$)') { throw 'Environment file in package.' }
    $reader = [IO.StreamReader]::new($zip.GetEntry('manifest.yml').Open())
    try { if ($reader.ReadToEnd() -cne $manifest) { throw 'Packaged manifest differs from source.' } }
    finally { $reader.Dispose() }
    $bytes = [IO.MemoryStream]::new()
    $stream = $zip.GetEntry('SecRandom4Ci.dll').Open()
    try { $stream.CopyTo($bytes); $assembly = [Reflection.Assembly]::Load($bytes.ToArray()) }
    finally { $stream.Dispose(); $bytes.Dispose() }
    if ($assembly.GetName().Version -ne $assemblyVersion) { throw 'Packaged plugin version mismatch.' }
    if ($RequireKeys) {
        $metadata = $assembly.GetCustomAttributes([Reflection.AssemblyMetadataAttribute], $false)
        foreach ($key in $keys) {
            $entry = @($metadata | Where-Object Key -CEQ $key)
            if ($entry.Count -ne 1 -or $entry[0].Value -cne [Environment]::GetEnvironmentVariable($key)) {
                throw "Packaged plugin metadata mismatch for $key"
            }
        }
    }
} finally { $zip.Dispose() }
$sha = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
$md5 = (Get-FileHash -LiteralPath $path -Algorithm MD5).Hash
$marker = '<!-- CLASSISLAND_PKG_MD5 {"SecRandom4Ci.cipx":"' + $md5 + '"} -->'
@"
## 安装与兼容性

适用于 ClassIsland $apiVersion。下载 ``SecRandom4Ci.cipx``，在 ClassIsland 中从本地安装，重启后打开设置中的 SecRandom。

[使用说明](https://github.com/SECTL/SecRandom-CI/blob/$version/README.md)

## 文件校验

- SHA-256 ``$sha``
- MD5 ``$md5``

$marker
"@ | Set-Content -LiteralPath "$project/cipx/release.md" -Encoding utf8
