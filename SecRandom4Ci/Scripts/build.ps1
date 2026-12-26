$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '../SecRandom4Ci.csproj'
dotnet build $project -c Release -p:CreateCipx=true
if ($LASTEXITCODE) { throw 'ClassIsland plugin build failed.' }
