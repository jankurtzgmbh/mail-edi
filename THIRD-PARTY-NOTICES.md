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

The MIT licence texts are in `MIT-LICENSES.txt`. PdfPig is under the Apache License 2.0 (text in `LICENSE`); its notices are in `PDFPIG-NOTICES.txt`. Both files are copied, together with `LICENSE`, `NOTICE` and this file, into the folder `licenses` next to the program.

## Windows SDK projection (administration app only)

The administration app targets the Windows SDK to draw PDF pages with `Windows.Data.Pdf`, a part of Windows (docs/adr/0002). The .NET SDK then puts `WinRT.Runtime.dll` (C#/WinRT, MIT) and `Microsoft.Windows.SDK.NET.dll` (from `Microsoft.Windows.SDK.NET.Ref` 10.0.19041.57, licence of the Windows SDK) next to the app. The command line does not use them. `Microsoft.Windows.SDK.NET.dll` is shipped unmodified as Distributable Code under the REDIST list of the Windows SDK (https://learn.microsoft.com/en-us/legal/windows-sdk/redist, entry "Microsoft.Windows.SDK.NET.Ref") and the Microsoft Software License Terms for the Windows SDK (https://aka.ms/WinSDKLicenseURL).

Terms for `Microsoft.Windows.SDK.NET.dll`: this file is © Microsoft Corporation. Whoever receives or passes on the administration app may use the file only together with this app and only on Windows, may not modify it or alter its copyright, trademark or patent notices, and may not pass it on separately from the app. Microsoft provides the file "as is"; any further rights in it are only those granted by the Microsoft Software License Terms for the Windows SDK.

## Development and tests only (not shipped)

| Package | Version | Licence | Purpose |
|---------|---------|---------|---------|
| xunit.v3 | 4.0.4 | Apache-2.0 | Test framework |
| Shouldly | 4.3.0 | BSD-3-Clause | Test assertions |
| NetArchTest.Rules | 1.3.2 | MIT | Architecture tests |
| Microsoft.CodeAnalysis.BannedApiAnalyzers | 5.6.0 | MIT | Build-time analyzer for banned APIs |

Packages that come with the test tools are pinned in the committed `packages.lock.json` files; their licences are checked on every pull request by the dependency review.
