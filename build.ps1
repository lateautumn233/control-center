# Builds the control center on a Windows machine with the .NET 10 SDK.
#   build.ps1 [-Arch arm64|x64] [-Test]      output: out\WarsawControl-<arch>
param([ValidateSet('arm64', 'x64')][string]$Arch = 'arm64', [switch]$Test)
$ErrorActionPreference = 'Stop'
if ($Test) {
    dotnet run --project "$PSScriptRoot\Tests\Tests.csproj" -c Release
    if ($LASTEXITCODE) { throw "tests failed: $LASTEXITCODE" }
}
$platform = if ($Arch -eq 'arm64') { 'ARM64' } else { 'x64' }
dotnet publish "$PSScriptRoot\WarsawControl.csproj" -c Release -r "win-$Arch" "-p:Platform=$platform" -o "$PSScriptRoot\out\WarsawControl-$Arch" --nologo -v minimal
if ($LASTEXITCODE) { throw "build failed: $LASTEXITCODE" }
