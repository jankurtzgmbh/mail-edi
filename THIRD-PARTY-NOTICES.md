# Third-party notices

## Shipped with the application

| Package | Version | Licence | Reference | Purpose |
|---------|---------|---------|-----------|---------|
| MimeKit | 5.2.0 | MIT | direct | Reads e-mail files |
| MimeKit.Core | 5.2.0 | MIT | comes with MimeKit | Message parsing |
| MimeKit.Cryptography | 5.2.0 | MIT | comes with MimeKit | Signed and encrypted messages |
| BouncyCastle.Cryptography | 2.7.0 | MIT | comes with MimeKit | Cryptography |
| System.Security.Cryptography.Pkcs | 10.0.16 | MIT | comes with MimeKit | Cryptographic message formats |
| System.CommandLine | 3.0.1 | MIT | direct | Command line parsing |
| ExcelDataReader | 3.9.0 | MIT | direct | Reads Excel attachments |
| PdfPig | 0.1.16 | Apache-2.0 | direct | Reads PDF attachments |
| Microsoft.Extensions.Configuration | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Configuration.Abstractions | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Configuration.Binder | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Configuration.CommandLine | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Configuration.EnvironmentVariables | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Configuration.FileExtensions | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Configuration.Json | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Configuration.UserSecrets | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.DependencyInjection | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.DependencyInjection.Abstractions | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Diagnostics | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Diagnostics.Abstractions | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.FileProviders.Abstractions | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.FileProviders.Physical | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.FileSystemGlobbing | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Hosting | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Hosting.Abstractions | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Hosting.WindowsServices | 10.0.16 | MIT | direct (service only) | Runs the service as a Windows service |
| Microsoft.Extensions.Logging | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Logging.Abstractions | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Logging.Configuration | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Logging.Console | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Logging.Debug | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Logging.EventLog | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Logging.EventSource | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Options | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Options.ConfigurationExtensions | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| Microsoft.Extensions.Primitives | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| System.Diagnostics.EventLog | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |
| System.ServiceProcess.ServiceController | 10.0.16 | MIT | comes with Microsoft.Extensions.Hosting.WindowsServices | Hosting and logging of the service |

The MIT licence texts are in `MIT-LICENSES.txt`. PdfPig is under the Apache License 2.0 (text in `LICENSE`); its notices are in `PDFPIG-NOTICES.txt`. Both files are copied, together with `LICENSE`, `NOTICE` and this file, into the folder `licenses` next to the program.

## Windows SDK projection (administration app only)

The administration app targets the Windows SDK to draw PDF pages with `Windows.Data.Pdf`, a part of Windows (docs/adr/0002). The .NET SDK then puts `WinRT.Runtime.dll` (C#/WinRT, MIT) and `Microsoft.Windows.SDK.NET.dll` (from `Microsoft.Windows.SDK.NET.Ref` 10.0.19041.57, licence of the Windows SDK) next to the app. The command line does not use them. `Microsoft.Windows.SDK.NET.dll` is shipped unmodified as Distributable Code under the REDIST list of the Windows SDK (https://learn.microsoft.com/en-us/legal/windows-sdk/redist, entry "Microsoft.Windows.SDK.NET.Ref") and the Microsoft Software License Terms for the Windows SDK (https://aka.ms/WinSDKLicenseURL).

Terms for `Microsoft.Windows.SDK.NET.dll`: this file is © Microsoft Corporation. Whoever receives or passes on the administration app may use the file only together with this app and only on Windows, may not modify it or alter its copyright, trademark or patent notices, and may not pass it on separately from the app. Microsoft provides the file "as is"; any further rights in it are only those granted by the Microsoft Software License Terms for the Windows SDK.

## .NET runtime inside the setup file and the portable app

`MailEDI-Setup.exe` (built by `tools/build-setup.ps1`) and the portable `MailEDI.exe` (built by `tools/build-app.ps1`) carry the .NET 10 runtime for Windows, so that a computer needs nothing installed before. Most of it is under the MIT License (`DOTNET-LICENSE.txt` and `DOTNET-THIRD-PARTY-NOTICES.txt` in the folder `licenses`). Exception, agreed for these two files only: a few files of the Windows runtime are © Microsoft Corporation and not under the MIT License, among them `coreclr.dll`, the runtime in single-file programs, `Microsoft.DiaSymReader.Native`, `vcruntime140_cor3.dll`, `PresentationNative_cor3.dll` and `wpfgfx_cor3.dll` (.NET Library License, https://dotnet.microsoft.com/dotnet_library_license.htm) and `D3DCompiler_47_cor3.dll` (Windows SDK license, https://aka.ms/WinSDKLicenseURL). The list of Microsoft: https://github.com/dotnet/core/blob/main/license-information-windows.md.

Terms for these files: whoever receives or passes on the setup, the installed program or the portable app may use them only together with MailEDI and only on Windows, may not modify them or alter their notices, and may not pass them on separately. Microsoft provides them "as is"; any further rights in them are only those granted by the licenses named above.

## Development and tests only (not shipped)

| Package | Version | Licence | Purpose |
|---------|---------|---------|---------|
| xunit.v3 | 4.0.4 | Apache-2.0 | Test framework |
| Shouldly | 4.3.0 | BSD-3-Clause | Test assertions |
| NetArchTest.Rules | 1.3.2 | MIT | Architecture tests |
| Microsoft.CodeAnalysis.BannedApiAnalyzers | 5.6.0 | MIT | Build-time analyzer for banned APIs |

Packages that come with the test tools are pinned in the committed `packages.lock.json` files; their licences are checked on every pull request by the dependency review.
