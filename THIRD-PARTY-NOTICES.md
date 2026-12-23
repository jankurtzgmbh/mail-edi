# Third-party notices

## Shipped with the application

| Package | Version | Licence | Reference | Purpose |
|---------|---------|---------|-----------|---------|
| MimeKit | 5.2.0 | MIT | direct | Reads e-mail files |
| MimeKit.Core | 5.2.0 | MIT | comes with MimeKit | Message parsing |
| MimeKit.Cryptography | 5.2.0 | MIT | comes with MimeKit | Signed and encrypted messages |
| BouncyCastle.Cryptography | 2.7.0 | MIT | comes with MimeKit | Cryptography |
| System.Security.Cryptography.Pkcs | 10.0.16 | MIT | comes with MimeKit | Cryptographic message formats |
| System.CommandLine | 2.0.16 | MIT | direct | Command line parsing |

The licence texts are in `MIT-LICENSES.txt`. It is copied, together with `LICENSE`, `NOTICE` and this file, into the folder `licenses` next to the program.

## Development and tests only (not shipped)

| Package | Version | Licence | Purpose |
|---------|---------|---------|---------|
| xunit.v3 | 4.0.4 | Apache-2.0 | Test framework |
| Shouldly | 4.3.0 | BSD-3-Clause | Test assertions |
| NetArchTest.Rules | 1.3.2 | MIT | Architecture tests |
| Microsoft.CodeAnalysis.BannedApiAnalyzers | 5.6.0 | MIT | Build-time analyzer for banned APIs |

Packages that come with the test tools are pinned in the committed `packages.lock.json` files; their licences are checked on every pull request by the dependency review.
