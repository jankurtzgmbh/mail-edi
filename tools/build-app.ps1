# Builds the portable administration app: one program with the .NET runtime, and the licence texts beside it.
param(
    [string]$Output = 'artifacts/app',
    [string]$Version = '0.0.0-dev'
)

$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$app = Join-Path $root $Output
Remove-Item -Recurse -Force $app -ErrorAction SilentlyContinue

# As in build-setup.ps1: publishing with the runtime needs a lock file of its own.
dotnet publish (Join-Path $root 'src/MailEdi.Desktop') -c Release -r win-x64 --self-contained "-p:Version=$Version" `
    -p:DebugType=none -p:RestoreLockedMode=false -p:NuGetLockFilePath=obj/publish.lock.json -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o $app
if ($LASTEXITCODE -ne 0) { throw 'Publishing the app failed.' }
Rename-Item (Join-Path $app 'MailEdi.Desktop.exe') 'MailEDI.exe'
# The XML documentation of the libraries is of no use beside the program.
Remove-Item (Join-Path $app '*.xml')

# The licence and notices of the .NET runtime that is packed in.
$dotnet = Split-Path (Get-Command dotnet).Source
Copy-Item (Join-Path $dotnet 'LICENSE.txt') (Join-Path $app 'licenses/DOTNET-LICENSE.txt')
Copy-Item (Join-Path $dotnet 'ThirdPartyNotices.txt') (Join-Path $app 'licenses/DOTNET-THIRD-PARTY-NOTICES.txt')
