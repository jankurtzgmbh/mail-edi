# Builds MailEDI-Setup.exe: the service with the .NET runtime, packed into the self-contained setup program.
# The release builds in two stages, so that the programs of the service are signed before they are packed in.
param(
    [ValidateSet('All', 'Service', 'Setup')]
    [string]$Stage = 'All',
    [string]$Output = 'artifacts/setup',
    [string]$Version = '0.0.0-dev'
)

$ErrorActionPreference = 'Stop'

# Publishing for win-x64 with the runtime needs more than the committed lock files list. It gets a lock file of its own
# below obj, so that those stay as they are; the versions are pinned centrally.
$publish = '-c', 'Release', '-r', 'win-x64', '--self-contained', "-p:Version=$Version", '-p:DebugType=none',
    '-p:RestoreLockedMode=false', '-p:NuGetLockFilePath=obj/publish.lock.json'
$root = Split-Path $PSScriptRoot -Parent
$service = Join-Path $root 'artifacts/service'
$package = Join-Path $root 'artifacts/service.zip'
if ($Stage -ne 'Setup') {
    Remove-Item -Recurse -Force $service -ErrorAction SilentlyContinue

    dotnet publish (Join-Path $root 'src/MailEdi.Service') @publish -o $service
    if ($LASTEXITCODE -ne 0) { throw 'Publishing the service failed.' }

    # The licence and notices of the .NET runtime that is packed in.
    $dotnet = Split-Path (Get-Command dotnet).Source
    Copy-Item (Join-Path $dotnet 'LICENSE.txt') (Join-Path $service 'licenses/DOTNET-LICENSE.txt')
    Copy-Item (Join-Path $dotnet 'ThirdPartyNotices.txt') (Join-Path $service 'licenses/DOTNET-THIRD-PARTY-NOTICES.txt')
}

if ($Stage -ne 'Service') {
    Remove-Item -Force $package -ErrorAction SilentlyContinue
    Compress-Archive -Path "$service/*" -DestinationPath $package

    dotnet publish (Join-Path $root 'src/MailEdi.Setup') @publish `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
        "-p:ServicePackage=$package" -o (Join-Path $root $Output)
    if ($LASTEXITCODE -ne 0) { throw 'Publishing the setup failed.' }
}
