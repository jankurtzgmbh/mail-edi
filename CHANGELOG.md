# Changelog

All notable changes to this project are listed here. Versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added

- A mail with several orders, one file each, is split into one order per file for partners set up with `items.oneOrderPerFile`. The administration app lets you choose which of the orders to look at.

## [0.3.0] - 2027-01-02

### Added

- Order mails written freely by hand can be read with AI models in Azure, a text model that reads and a decision model that checks (`items.byAi` and `ai.json`, see `docs/ai-mail-reading.md`). It is off without `ai.json`.
- MailEDI has its own logo as the icon of the programs and of their windows.
- The administration app has a window "Über MailEDI" with the version and the developer logo.

## [0.2.0] - 2027-01-02

### Added

- The service can read partner profiles from a shared folder, which the administration app edits. The setup file asks for it.
- The release carries the administration app as a portable ZIP: a signed program that needs no installation. A folder `config` beside it is used as its configuration.

## [0.1.0] - 2027-01-01

### Added

- Command line: turns an order mail (text, CSV, Excel or PDF) into an ERP import file, also from a Microsoft 365 mailbox.
- Administration app: check one mail file, preview its import file, set up a partner as a draft.
- Windows service that works through the mailbox, and a setup file that installs it.
- Delivery of import files into a folder or over WebDAV with a client certificate.
- Release workflow that signs the service and the setup file.
