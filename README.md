<img src="assets/mailedi.svg" alt="MailEDI" width="96">

# MailEDI

Turns purchase orders that arrive by e-mail into import files for an ERP system.

Early development. The command line turns an example mail (values in the mail text, order lines in CSV, Excel or PDF) into an ERP import file, with notes where a value could not be read; the command line also works through a Microsoft 365 mailbox, once by hand or again and again as a [Windows service](docs/windows-service.md); the administration app can check one mail file, preview its import file and set up a new partner as a draft. A first test import into the ERP system, a first write into the ERP system over WebDAV, the signature of the setup file and the rest of the app are still to come.

- [Specification](docs/specification.md)
- [Windows service](docs/windows-service.md)
- [Releases and signing](docs/release.md)
- [Changelog](CHANGELOG.md)
- [Architecture decisions](docs/adr/)
- [Real-data check](docs/real-data-check.md)

## Build and try

Requires the .NET 10 SDK.

```
dotnet build -c Release
dotnet test -c Release
dotnet run --project src/MailEdi.Cli -- profiles validate --config samples/config
dotnet run --project src/MailEdi.Cli -- mail process samples/mails/direct-order.eml --config samples/config --archive out/archive --import out/import --trial out/trial
dotnet run --project src/MailEdi.Desktop -- --config samples/config samples/mails/direct-order.eml
```

The mailbox needs a real app registration and a `mailbox.json` outside the repository (the one in `samples/config` is invented). `mailbox check` signs in and counts the waiting mails without changing anything; `mail fetch` processes them once:

```
dotnet run --project src/MailEdi.Cli -- mailbox check --config <folder>
dotnet run --project src/MailEdi.Cli -- mail fetch --config <folder> --archive out/archive --import out/import --trial out/trial
```

## Portable administration app

Each [release](../../releases) carries `MailEDI-App-<version>.zip`. Unpack it into any folder, also on a network share, and start `MailEDI.exe`; nothing is installed. With a folder `config` (`global.json`, `partners`) beside the program, the app opens it at every start. Give write access to the program folder only to those who maintain it.

## Development and review

AI tools are used in the development of this project. Every domain decision, such as field mappings, assignment rules and codes, is reviewed and approved by a responsible person of the company before it is merged.

## Developer

<img src="assets/jk-logo.png" alt="jk." width="96">

## License

Copyright 2026 Jan Kurtz GmbH. Licensed under the [Apache License 2.0](LICENSE).
