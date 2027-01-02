# Windows service

`MailEdi.Service` works through the mailbox again and again (specification section 3.6). It does what `mail fetch` does once. The setup file installs it; the computer needs nothing installed before. It runs on 64-bit Windows with a desktop (tested by the build on the current Windows Server of GitHub).

## Install

1. Get `MailEDI-Setup`: the artifact of the latest successful `CI` run on `main` (GitHub > Actions), or build it with `tools/build-setup.ps1`. A released version (GitHub > Releases, see [release.md](release.md)) is signed; the file of a CI run is not, so Windows warns before it starts it.
2. Copy the configuration folder of the computer used so far (`global.json`, `mailbox.json`, `partners`) to the server. It holds real data: delete the copy afterwards.
3. Start the setup as administrator. Choose the copied folder, the import folder of the ERP system, the folder for partners on trial, and from when mails are processed. Press *Installieren*.
4. The setup creates a certificate in the store of the computer and writes `MailEDI-<computer>.cer` to the desktop. Upload it to the app registration.
5. Press *Verbindung testen*, then *Dienst starten*.

Program: `C:\Program Files\MailEDI`. Configuration and archive: `C:\ProgramData\MailEDI`, readable for administrators and the service only.

**Shared partner profiles:** to keep `global.json` and `partners` where the [administration app](../README.md#portable-administration-app) edits them, enter that folder as *Gemeinsamer Profilordner*, on a network share as `\\server\share\MailEDI\config`, never with a drive letter. The service reads it in every run, so a saved profile counts from the next run on, and while the folder cannot be read no mail is touched. `mailbox.json` and `service.json` stay on the computer of the service. Whoever may write into the folder decides what goes into an order: give write access only to those who maintain the partners, and the account of the service read access.

**ERP import folder over WebDAV:** a service does not see network drives a person has mapped. Enter the `https` address of the folder instead and choose the certificate the ERP system issued for this computer (`.pfx`, best for a technical user). The setup takes it into the store of the computer, without the option to export it, and lets the service read its key. The certificate of the server must be trusted by Windows. *Verbindung testen* only asks for the folder; it writes nothing, so the first real order shows whether writing works. Files of partners on trial always go to the local trial folder.

In `service.json` this is `"import": "https://erp.example.com/edi/in/"` with `"importCertificate": "<thumbprint>"`. A file is uploaded as `*.tmp` and renamed when complete; an existing file is not overwritten.

**Update:** start the newer setup, leave the configuration folder empty and the date unchecked, and press *Installieren*. Certificate and configuration stay; a running service runs again afterwards. The certificate is replaced when it ends within 60 days; the new one has to be uploaded.

**Remove:** *Dienst entfernen* removes service and program. Configuration, archive and certificate stay.

Only one computer may work through a mailbox: two would deliver the same orders twice.

The service runs as `NT SERVICE\MailEDI`. On a network share it appears as the computer account; if the share does not allow that, set a dedicated account in the Windows service manager and give it the rights listed below. The connection test of the setup runs as the administrator; whether the service itself gets through shows in the event log (Application, source `MailEDI`).

## By hand

The steps the setup takes. All commands need an elevated PowerShell. All names and paths are examples.

### 1. Program and configuration

```
dotnet publish src/MailEdi.Service -c Release -o C:\MailEDI\app
```

The computer needs the .NET 10 runtime. The configuration folder (`global.json`, `partners`, `mailbox.json`) gets one more file, `service.json`:

```json
{
  "archive": "D:\\MailEDI\\archive",
  "import": "\\\\server\\erp\\import",
  "trial": "D:\\MailEDI\\trial",
  "intervalMinutes": 5
}
```

With `"profiles": "\\\\server\\share\\MailEDI\\config"`, `global.json` and `partners` are read from that folder instead.

Relative folders count from the configuration folder. No test files go into a folder that the ERP system imports from.

### 2. Service and account

```
New-Service -Name MailEDI -StartupType Automatic -BinaryPathName '"C:\MailEDI\app\MailEdi.Service.exe" --config "C:\MailEDI\config"'
sc.exe config MailEDI obj= "NT SERVICE\MailEDI"
sc.exe failure MailEDI reset= 86400 actions= restart/60000/restart/60000/restart/600000
New-EventLog -LogName Application -Source MailEDI   # Windows PowerShell 5.1
icacls C:\MailEDI\app /grant "NT SERVICE\MailEDI:(OI)(CI)RX"
icacls C:\MailEDI\config /grant "NT SERVICE\MailEDI:(OI)(CI)R"
icacls D:\MailEDI /grant "NT SERVICE\MailEDI:(OI)(CI)M"
```

`NT SERVICE\MailEDI` is an account that exists only for this service and has no password. On a network share it appears as the computer account; if the share does not allow that, run the service under a dedicated account instead.

### 3. Certificate

A service cannot use the certificate of a person. Each computer gets its own, in the store of the computer:

```
$cert = New-SelfSignedCertificate -Subject "CN=MailEDI $env:COMPUTERNAME" -CertStoreLocation Cert:\LocalMachine\My -KeyExportPolicy NonExportable -KeySpec Signature -KeyLength 2048 -NotAfter (Get-Date).AddYears(2)
Export-Certificate -Cert $cert -FilePath C:\MailEDI\mailedi.cer
$cert.Thumbprint
```

1. Upload `mailedi.cer` to the app registration.
2. Write the thumbprint into `mailbox.json`.
3. In `certlm.msc`, open the certificate under *Personal*, choose *All Tasks* > *Manage Private Keys* and give `NT SERVICE\MailEDI` read access.

### 4. Start and watch

```
Start-Service MailEDI
Get-EventLog -LogName Application -Source MailEDI -Newest 20
```

Errors and broken profiles stand in the Windows event log. A problem is written when it appears, not again in every run. Held orders are no errors; they are tagged in the mailbox and kept in the archive.

While the service runs, `mail fetch` with the same archive folder does nothing. `mailbox check` works at any time.
