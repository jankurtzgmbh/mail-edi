# Releases and versions

The project uses [Semantic Versioning](https://semver.org/). While the major number is 0 the program is not in productive use; the first productive release is `1.0.0`. The Git tag is the only source of the version: `v0.1.0` gives `0.1.0`.

## Publishing a release

1. Move `[Unreleased]` in `CHANGELOG.md` to the new version (by pull request).
2. Create the tag on a commit of `main` and push it: `git tag v0.1.0 && git push origin v0.1.0`.
3. The workflow `Release` first requires that `CI`, `CodeQL` and `Real-data check` have succeeded for exactly that commit.
4. It builds the service, signs it, packs it into the setup file and signs that. Each of the two signing jobs waits for approval in the environment `signing`.
5. It creates the release with `MailEDI-Setup-<version>.exe` and its SHA-256 file.

A wrong release is corrected by a new version; a tag is never moved. A run of the workflow by hand signs too, but creates no release; the signed file is the artifact `setup-signed` of the run.

## Setting up signing (once)

Signing uses Azure Artifact Signing. The names below are the ones the workflow expects.

**Azure portal**

1. In the Artifact Signing account (region North Europe), create a certificate profile `mail-edi-public` of type *Public Trust* for the validated identity of the publisher (`Jan Kurtz GmbH`).
2. Create an app registration for the releases of this repository (or take the one used for another repository).
3. In that app registration: *Certificates & secrets* > *Federated credentials* > *Add* > scenario *Other issuer*:
   - Issuer: `https://token.actions.githubusercontent.com`
   - Subject: `repo:jankurtzgmbh@200916383/mail-edi@1507859031:environment:signing`
   - Audience: `api://AzureADTokenExchange`

   The numbers are the ids of the owner and the repository; GitHub puts them into the subject of newer repositories.
4. On the certificate profile: *Access control (IAM)* > *Add role assignment* > `Artifact Signing Certificate Profile Signer` for that app registration.

**GitHub, repository settings**

1. *Environments* > new environment `signing`: required reviewer, deployment only for tags `v*` and the branch `main`.
2. *Secrets and variables* > *Actions* > *Variables*: `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, `SIGNING_ACCOUNT_NAME`.

Then run the workflow `Release` by hand once as a test.
