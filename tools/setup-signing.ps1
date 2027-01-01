#requires -Version 7
<#
.SYNOPSIS
    Sets up everything the workflow "Release" needs to sign: certificate profile, app registration with federated
    credential and role, GitHub environment and variables (docs/release.md).
.DESCRIPTION
    Meant for Azure Cloud Shell (PowerShell), which has the Azure CLI and the GitHub CLI and is already signed in to
    Azure. The signing account and the validated identity are taken from an existing certificate profile, so nothing
    has to be looked up or typed. Running it again only adds what is missing.
#>
[CmdletBinding()]
param(
    [string] $Repository = 'jankurtzgmbh/mail-edi',
    # An existing profile of the same publisher; its account and validated identity are used for the new one.
    [string] $ReferenceProfile = 'zoll-ausfuhr-public',
    [string] $ProfileName = 'mail-edi-public',
    [string] $Application = 'mail-edi-release',
    [switch] $Yes
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$environment = 'signing'
$role = 'Artifact Signing Certificate Profile Signer'

# Runs az or gh, stops with the command's message if it fails and returns what it printed.
function Invoke-Tool([string] $tool, [string[]] $arguments) {
    $errorFile = New-TemporaryFile
    try {
        $output = & $tool @arguments 2>$errorFile
        if ($LASTEXITCODE -ne 0) {
            throw "$tool $($arguments -join ' ') ist fehlgeschlagen:`n$(Get-Content $errorFile -Raw)"
        }
        return ($output -join "`n")
    }
    finally { Remove-Item $errorFile }
}

function Get-AzJson([string[]] $arguments) {
    $text = Invoke-Tool 'az' ($arguments + @('-o', 'json'))
    if ($text) { return $text | ConvertFrom-Json -NoEnumerate }
    return $null
}

# The CLI flattens some properties and nests others, depending on the command and its version.
function Get-Field($object, [string] $name) {
    if ($object.PSObject.Properties[$name]) { return $object.$name }
    if ($object.PSObject.Properties['properties'] -and $object.properties.PSObject.Properties[$name]) { return $object.properties.$name }
    return $null
}

# Sends a JSON body from a file, which keeps quoting out of the picture.
function Invoke-WithBody([string] $tool, [string[]] $arguments, [string] $option, [string] $prefix, $body) {
    $file = New-TemporaryFile
    try {
        $body | ConvertTo-Json -Depth 5 | Set-Content $file
        Invoke-Tool $tool ($arguments + @($option, "$prefix$($file.FullName)")) | Out-Null
    }
    finally { Remove-Item $file }
}

Write-Host 'Richte die Signatur für Releases ein.'

& gh auth status *> $null
if ($LASTEXITCODE -ne 0) {
    Write-Host 'Anmeldung bei GitHub: Code kopieren, den Link öffnen, Code einfügen.'
    & gh auth login --hostname github.com --git-protocol https --web
    if ($LASTEXITCODE -ne 0) { throw 'Die Anmeldung bei GitHub ist fehlgeschlagen.' }
}
Invoke-Tool 'az' @('config', 'set', 'extension.use_dynamic_install=yes_without_prompt') | Out-Null

# The ids are part of the subject GitHub puts into its token; newer repositories carry them next to the names.
$repo = Invoke-Tool 'gh' @('api', "repos/$Repository") | ConvertFrom-Json
$subject = "repo:$($repo.owner.login)@$($repo.owner.id)/$($repo.name)@$($repo.id):environment:$environment"
$reviewer = Invoke-Tool 'gh' @('api', 'user') | ConvertFrom-Json

# Find the signing account that holds the reference profile, in any subscription of this sign-in.
$found = @()
foreach ($subscription in (Get-AzJson @('account', 'list'))) {
    if ($subscription.state -ne 'Enabled') { continue }
    $accounts = Get-AzJson @('resource', 'list', '--resource-type', 'Microsoft.CodeSigning/codeSigningAccounts', '--subscription', $subscription.id)
    foreach ($account in $accounts) {
        $profiles = Get-AzJson @('artifact-signing', 'certificate-profile', 'list', '--account-name', $account.name, '--resource-group', $account.resourceGroup, '--subscription', $subscription.id)
        if ($profiles | Where-Object { $_.name -eq $ReferenceProfile }) {
            $found += [pscustomobject]@{ Account = $account; Subscription = $subscription; Profiles = $profiles }
        }
    }
}
if ($found.Count -ne 1) { throw "Genau ein Signaturkonto mit dem Profil '$ReferenceProfile' erwartet, gefunden: $($found.Count)." }
$account = $found[0].Account
$subscription = $found[0].Subscription
if ($account.location -ne 'northeurope') { throw "Das Signaturkonto liegt in '$($account.location)'; der Workflow erwartet North Europe." }

Write-Host @"

Signaturkonto:    $($account.name) (Abonnement $($subscription.name))
Zertifikatprofil: $ProfileName (neu, falls es fehlt; Herausgeber wie bei $ReferenceProfile)
App-Registrierung: $Application, darf nur mit diesem Profil signieren
GitHub:           $Repository, Environment '$environment' mit $($reviewer.login) als Freigeber
"@
if (-not $Yes -and (Read-Host 'So anlegen? (j/n)') -ne 'j') { Write-Host 'Abgebrochen, nichts geändert.'; return }

$accountArguments = @('--account-name', $account.name, '--resource-group', $account.resourceGroup, '--subscription', $subscription.id)
if (-not ($found[0].Profiles | Where-Object { $_.name -eq $ProfileName })) {
    $reference = Get-AzJson (@('artifact-signing', 'certificate-profile', 'show', '--name', $ReferenceProfile) + $accountArguments)
    $identity = Get-Field $reference 'identityValidationId'
    if (-not $identity) { throw "Das Profil '$ReferenceProfile' nennt keine Identitätsprüfung." }
    $create = @('artifact-signing', 'certificate-profile', 'create', '--name', $ProfileName, '--profile-type', 'PublicTrust', '--identity-validation-id', $identity) + $accountArguments
    if (Get-Field $reference 'includeStreetAddress') { $create += @('--include-street-address', 'true') }
    if (Get-Field $reference 'includePostalCode') { $create += @('--include-postal-code', 'true') }
    Invoke-Tool 'az' $create | Out-Null
    Write-Host "Zertifikatprofil $ProfileName angelegt."
}

$apps = @(Get-AzJson @('ad', 'app', 'list', '--filter', "displayName eq '$Application'") | Where-Object { $_ })
if ($apps.Count -gt 1) { throw "Es gibt mehrere App-Registrierungen mit dem Namen '$Application'." }
$app = if ($apps.Count -eq 1) { $apps[0] } else { Get-AzJson @('ad', 'app', 'create', '--display-name', $Application) }

$principals = @(Get-AzJson @('ad', 'sp', 'list', '--filter', "appId eq '$($app.appId)'") | Where-Object { $_ })
$principal = if ($principals.Count -ge 1) { $principals[0] } else { Get-AzJson @('ad', 'sp', 'create', '--id', $app.appId) }

$credentials = Get-AzJson @('ad', 'app', 'federated-credential', 'list', '--id', $app.appId)
if (-not ($credentials | Where-Object { $_.subject -eq $subject })) {
    Invoke-WithBody 'az' @('ad', 'app', 'federated-credential', 'create', '--id', $app.appId) '--parameters' '@' @{
        name      = "github-$environment"
        issuer    = 'https://token.actions.githubusercontent.com'
        subject   = $subject
        audiences = @('api://AzureADTokenExchange')
    }
}

$scope = "$($account.id)/certificateProfiles/$ProfileName"
$assignments = Get-AzJson @('role', 'assignment', 'list', '--assignee', $principal.id, '--scope', $scope, '--role', $role, '--subscription', $subscription.id)
if (-not $assignments) {
    # A new service principal takes a moment until role assignments know it.
    for ($attempt = 1; ; $attempt++) {
        try {
            Invoke-Tool 'az' @('role', 'assignment', 'create', '--assignee-object-id', $principal.id, '--assignee-principal-type', 'ServicePrincipal', '--role', $role, '--scope', $scope, '--subscription', $subscription.id) | Out-Null
            break
        }
        catch {
            if ($attempt -ge 6) { throw }
            Start-Sleep -Seconds 10
        }
    }
}
Write-Host "App-Registrierung $Application darf mit $ProfileName signieren."

# Signing waits for the reviewer and runs only for version tags and main.
Invoke-WithBody 'gh' @('api', '-X', 'PUT', "repos/$Repository/environments/$environment") '--input' '' @{
    reviewers                = @(@{ type = 'User'; id = $reviewer.id })
    deployment_branch_policy = @{ protected_branches = $false; custom_branch_policies = $true }
}
$policies = (Invoke-Tool 'gh' @('api', "repos/$Repository/environments/$environment/deployment-branch-policies") | ConvertFrom-Json).branch_policies
foreach ($policy in @(@{ name = 'main'; type = 'branch' }, @{ name = 'v*'; type = 'tag' })) {
    if (-not ($policies | Where-Object { $_.name -eq $policy.name -and $_.type -eq $policy.type })) {
        Invoke-WithBody 'gh' @('api', '-X', 'POST', "repos/$Repository/environments/$environment/deployment-branch-policies") '--input' '' $policy
    }
}

$variables = @{
    AZURE_CLIENT_ID       = $app.appId
    AZURE_TENANT_ID       = $subscription.tenantId
    AZURE_SUBSCRIPTION_ID = $subscription.id
    SIGNING_ACCOUNT_NAME  = $account.name
}
foreach ($variable in $variables.GetEnumerator()) {
    Invoke-Tool 'gh' @('variable', 'set', $variable.Key, '--repo', $Repository, '--env', $environment, '--body', $variable.Value) | Out-Null
}

Write-Host @"

Fertig. Testlauf: https://github.com/$Repository/actions/workflows/release.yml
'Run workflow' auf main, dann die beiden Signaturschritte freigeben. Neue Rechte in Azure brauchen bis zu einigen Minuten.
"@
