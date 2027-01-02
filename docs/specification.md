# Specification

Status: draft · Version 0.1

All names, numbers and addresses in this document are invented.

## 1. Purpose

Partners send purchase orders by e-mail. MailEDI reads them, turns each into an import file for the ERP system, and puts that file into the ERP's import folder without manual typing.

It consists of two parts:

| Part | Runs on | Does |
|------|---------|------|
| Service | a Windows server | fetches mails, reads orders, delivers import files, tags the mails, keeps the archive |
| Administration app | a user's PC | sets up partners, shows what was read, resolves cases that need a person |

The application is **neutral**: nothing company- or partner-specific is in the code. It lives in partner profiles and configuration.

## 2. Principles

| # | Principle |
|---|-----------|
| P1 | **Touchless.** An order reaches the ERP system without anybody handling it here. Every order is checked in the ERP anyway, so a problem travels with the order as a note instead of stopping it, as long as the ERP can take the file. |
| P1a | **No guessing.** A missing value is filled only by a default configured for the partner, and the order says that it was assumed. Otherwise it stays empty. |
| P2 | Configuration over code. A new partner is a new profile, not a new program version. New kinds of input (for example scanned documents) need a new building block. |
| P3 | Every value is traceable to the place it was read from. |
| P4 | Inputs, output format and delivery are exchangeable (mail source, readers, ERP exporter, import folder). |
| P5 | Few visits to the server: configuration and error handling happen from the user's PC. |
| P6 | User interface in German. Code, comments, documentation and commit messages in English. |

## 3. Processing

### 3.1 Mailbox

- One dedicated mailbox in Microsoft 365, read through Microsoft Graph. The mails arrive there already decrypted.
- The app registration authenticates with a certificate and is limited to this mailbox (Exchange role assignment `Application Mail.ReadWrite` with a management scope, no tenant-wide permission). Forwarding queries additionally needs `Application Mail.Send` with the same scope.
- The service decides by **tag**, not by read state, so that a mail somebody has opened is not skipped. A mail that carries one of the tags is left alone; removing the tag lets the next run take it up again.
- Only the inbox is read, and only mails received at or after `receivedSince`, so that the first run does not deliver orders that have long been entered.
- `mailbox.json` in the configuration folder names tenant, application, mailbox, certificate (thumbprint in the Windows certificate store), `receivedSince` and the category names.

| Tag | Meaning | Mail marked as read |
|-----|---------|---------------------|
| processed | import file delivered to the import folder, with or without notes | yes |
| trial | import file written to the test folder (partner on trial): the order still has to be entered | no |
| review | the order is held (section 3.3) | no |
| query | a reply or question, not an order | no |
| no profile | unknown sender | no |

The tag is set only after the import file is safely in the folder. If the delivery certainly failed, the mail gets no tag and the run ends, so that the next run tries again. If a tag cannot be written after a delivery, the next run holds the mail as already delivered; nothing is sent twice. The categories are read again before a mail is processed and before its tag is written: a mail somebody has tagged meanwhile is left alone, and categories added meanwhile stay. A delivery also counts as failed if the copy of the import file cannot be written into the case folder. The subject of a received mail cannot be changed through Graph and stays untouched. Category names are configurable.

### 3.2 Steps

1. Find the partner profile by sender. (Choosing by subject or attachment is not built yet.)
2. Recognise replies (`AW:`/`RE:` subject, reply headers). They become **query**, never an order, and can be forwarded to the sales office.
3. Read the fields and order lines from the sources the profile names.
4. Determine customer and delivery number (section 5).
5. Turn problems into notes; hold only what is no usable order (section 3.3). Check for duplicates.
6. Archive the case, write the import file, deliver it, tag the mail.

Mails without a profile stay where they are. Whether a notification is sent for them is configurable.

### 3.3 Notes and holds

| Always held | Why |
|-------------|-----|
| reply or question | not an order |
| unknown sender, several matching profiles, profile in draft | the customer is not certain |
| no order line with an item number (also: expected file missing or ambiguous) | nothing usable to enter |
| a doubtful order line: a quantity without item number, or an item number that does not fit `itemNumberPattern` (without a pattern: one without any digit) | a totals row, a page footer or swapped columns would be ordered |
| a quantity above `maxQuantity`, or one with too many digits to be a number of pieces | points to swapped columns or a number that is no quantity |
| control characters in a read value or item number | the file is damaged, and XML cannot hold them |
| a direct shipment without street, postcode or city | the ERP cannot import it; an order for a warehouse needs no address |
| a page of a PDF that is only a picture, such as a scan | positions on it would be missing from the order |
| a hidden Excel row with a quantity | it cannot be told whether it is meant to be ordered |
| something that looks like an order line below the end of the table | the end was taken too early, for example at a subtotal per page |
| two different order numbers in one mail | two orders would be mixed into one |
| order number or mail already delivered | would create a second order |
| a mandatory field is empty and has no default | the ERP would reject the file |
| a file the ERP does not accept | cannot arrive (see open points) |

**Mandatory fields** are configuration (`requiredFields`): the fields the ERP does not accept empty. So far only the delivery country is known. The import schema marks every element as optional, so it does not tell; the list grows from what the ERP rejects.

**Item numbers** of the ERP system can be described by a regular expression (`itemNumberPattern` in `global.json`). It does not apply to partners whose item column holds EANs (`items.identifier`). The largest plausible quantity of a line is `maxQuantity`.

**Defaults** are per partner (`defaults`), for example the country. They apply only if the mail does not state the value at all, never if it is stated but unknown or contradictory, and every use is a note.

Everything else is a **note** on the order: missing or ambiguous optional fields, an invalid quantity, a special territory, a rule that matches only partly. The affected value stays empty. A profile can name further notes that hold the orders of that partner (`holdOn`).

Looking at any case here stays possible; it is not a required step.

### 3.4 Sources

A profile may combine several:

| Source | How values are found |
|--------|----------------------|
| Mail text | label next to the value, for example `Telefon:` |
| PDF attachment | labels (`labels`) and table columns |
| CSV or Excel attachment (xlsx, xls) | column headers |

If several attachments exist, the profile says which one counts: the file name pattern and, if several names match, the item and quantity columns. If the expected file is missing or matches more than once, no file is picked and the case is held. Where several files match the name and one of them has the columns, that one counts and each other is named in a note; another PDF without any text, such as a scan, holds the order. Item and quantity need two different columns. Partners who send only a mail without attachment are covered by the mail text source.

Order lines in the mail text are described by a template for one line (`items.mailTextLine`), for example `{quantity} x {item}`; `*` stands for any text, and `items.endOfTable` names the line where the positions end: a later line that fits the template holds the order. A line that does not fit the template but contains an item number or a quantity (`3 x`, `3 Stück`, `3 Stk`, `3 St.`, `3 pcs`) holds the order, and so does such a sign of a second position in the text that `*` stands for. Between `{item}` and `{quantity}` a blank of the template needs a blank in the mail, neither is read from within a number, and behind a `*` neither starts within a word: a blank of the template there needs a blank in the mail. Any attachment of such a mail other than a picture or a signature holds the order. This needs `itemNumberPattern`.

A position may instead take several labelled lines (`items.mailTextBlock` with the labels `item`, `quantity` and optionally `description`), for example `Menge:` and `Artikelnummer:`. Both lines are needed, in the same order for every position; a half position, also one cut off by another label of the order or a ruled line, holds the order, and so does a position below `endOfTable`. Other lines up to the end are checked for item numbers and quantities as above, except the order number itself; the description is checked for item numbers only, since it may name sizes.

A PDF without a table may name each position on a line of its own (`items.pdfLine`), with the same template as a line of the mail text and the same checks. This needs `itemNumberPattern`.

A PDF may state the delivery address without labels, like the address field of a letter (`items.addressBlock`): the lines below the line that starts with `after`, beginning where it begins, are name, street, postcode with city and optionally the country; the name may take several lines, which keeps them as separate lines, and the street then needs a house number. A line with an `@` or a telephone number ends the address. A second postcode above the last one holds the order. Without a country line the postcode must match `postCodePattern` (five digits if left out). Any other shape, or a rotated or cut page, holds the order; only the first page is looked at.

The mail text may state the delivery address without labels too (`mailTextAddressBlock` of the profile): the lines after the one line that starts with `after`, up to the next label of the partner or a line with an `@`, or a single line `name, street, postcode city, country`. Shape and postcode are checked as in a PDF. A block of more than eight lines is not read and holds the order.

Where the item column holds the partner's own number, `items.itemNumberLabel` names the label in front of the ERP item number below a position. A position without such a number, or with two different ones, holds the order.

Where a partner runs several shops and names the shop on a line of its own below the positions, `items.shops` maps that whole line to the shop, for example `"SHOP.EXAMPLE": { "name": "Shop", "orderNumberSuffix": "-S" }`. The name is a note on the order; the suffix, if set, is appended to the order number in the import file. Duplicates are still found by the number as the partner wrote it. The line also ends the table. No known shop line, or two different ones, holds the order. So does a labelled item number below the end of the table, as on a second page after a shop line in the footer of the first.

A quantity is a whole number of pieces. Zero decimals and a unit for pieces behind it are accepted (`2,00`, `2 Stück`, `1,00 St.`, `3 pcs`); anything else is an invalid quantity.

Where the read item number carries more than the ERP item number, such as a prefix, `items.itemNumberMatch` is a regular expression the whole value must match, whose first group is the item number, for example `(?i)xy[-_](\d+)`. A value of another shape holds the order.

A mail with its positions in the text may carry files that are not read, for example delivery notes. The profile names them (`items.ignoredAttachments`, for example `*.pdf`); any other file still holds the order.

A name stated as first and last name (`FirstName`, `LastName`) and a house number beside the street (`HouseNumber`) are joined to `Name` and `Street`. A missing part is a note; a contradictory one leaves the whole field empty.

Two different order numbers in one file hold the mail. A partner who sends several orders in one mail, one file each, is set up with `items.oneOrderPerFile`: every attachment that fits `fileNamePattern` is then read as an order of its own, together with the mail text, and delivered as its own case and import file. Each file needs an order number of its own, otherwise the mail is held as a whole. If one of the orders is held, none is delivered, so that a mail is either entered by MailEDI or by hand. A delivery that fails part way is taken up again by the next run, which sends only the orders still missing; a mail whose orders were all delivered is held as already delivered.

A partner who writes freely by hand can be read by a model (`items.byAi`, [ai-mail-reading.md](ai-mail-reading.md)).

How tables are read:

- Where a PDF prints the description of a position below its item number, in the same column, `items.positionColumn` names the column with the position number: a row without a position number and without a quantity is then part of the description.
- The header row carries the item and the quantity column. In Excel it may stand below a title, on any visible sheet; two sheets with such a row are ambiguous.
- The table ends before the first row that starts with the profile's `endOfTable`, for example the totals. In a PDF this is decided by the line as it stands. A row from there on with a single word containing a digit in the item column and a number in the quantity column holds the order.
- In Excel a number format of zeros keeps its leading zeros, also as the first section of a format such as `000000;-000000`.
- In a PDF the table may run over several pages. Rows with neither item nor quantity continue a description. A row without quantity whose item cell holds several words is taken for a footer or remark: it is left out and named in a note.
- A later PDF page that repeats the header may have the columns in another order; its cells are assigned by the column names. On a page without the header, a row without quantity is doubtful.
- The value of a label may stand further right on the same line; a run of text that ends with a colon or starts with a label of the profile is not taken, so the field stays empty.
- A damaged or password protected file holds the order, as does a CSV file with a quoted cell that is not closed or goes on after its closing quote.

How mails are read:

- The plain text part counts. A mail with HTML only is read from the HTML, a table row as one line. Text the HTML does not show (`display: none`, `visibility: hidden` or `hidden` on an element) is not read; rules of a style sheet are not applied.
- Every part with a file name is an attachment, also one marked to be shown inside the text; pictures shown in the text are not.

### 3.5 Import file

The ERP exporter writes one sales order per file. A value that is not known is left out. The import schema belongs to the ERP system and is not part of this repository.

| Order | Element below `SalesOrder` |
|-------|----------------------------|
| order number | `customerOrderData/purchaseOrder` |
| order date, if the mail states one (`OrderDate`: `31.1.2026` or `2026-01-31`) | `customerOrderData/date/timestamp`, as `2026-01-31T00:00:00.000Z` |
| customer number (partner profile) | `customerData/CustomerPartner/number` |
| customer GLN (partner profile, `customerGln`) | `customerData/CustomerPartner/organizationalUnit/ilnNumber` |
| invoicing party (partner profile, `invoicingPartyNumber`, `invoicingPartyGln`) | `invoicingPartyData/Partner/number`, `…/organizationalUnit/ilnNumber` |
| recipient, street, city, postcode, country | `deliveryCustomerData/name`, `…/addressData` |
| delivery number; for a warehouse without the two elements above | `deliveryCustomerData/number` |
| order type (partner profile, `orderType`) | `Type/code` |
| notes, one per line or paragraph | `EntityExtensions/<noteElement>` |
| phone, mail, mobile of the recipient (`Phone`, `Mail`, `Mobile`) | the configured contact element |
| shipping method, if the mail or the profile names one (`ShippingMethod`; either fills it as a required field) | `EntityExtensions/<shippingElement>` |
| order lines: position, quantity, item number | `Details/number`, `…/totalQuantity/amount`, `…/Item/number` |
| order lines with `items.identifier` = `Ean` | `Details/ean` instead of `…/Item/number` |

A file the ERP system has imported is the reference where it departs from the import schema: the place of the delivery number, the element of the order date, a unit code next to the quantity and a care-of name. These are settings (`deliveryNumberPlace`, `orderDateElement`, `quantityUnit`, `repeatNameAsCareOf`), so that a file can also follow the schema.

Namespace, root element, the note field, the shipping field (`shippingElement`) and the contact element (`contact`) differ between installations and are configured in `global.json` under `erpFormat`. `noteLayout` is `Value` for a plain text field and `Texts` for a multilingual one. With `noteContentType` = `text/html` the notes of a multilingual field are written as HTML: one paragraph per note, missing values red, assumptions bold. `htmlNotation` says whether the HTML stands in the text element as XML elements (`Elements`, as in a file exported from the ERP system) or escaped as a string (`Escaped`, as the import schema types it). Values quoted from a mail are only ever text, so no markup of a sender reaches the ERP system.

### 3.6 Runs of the service

The service works through the mailbox, waits, and starts again. `service.json` in the configuration folder names the archive, the import folder or its https address (section 7), the folder for partners on trial and `intervalMinutes` (5 if left out). Configuration and profiles are read anew for every run.

- A run started by hand and the service never work on the same archive at once; the later one does nothing.
- Stopping the service finishes the mail in work and takes up no further one.
- After a failed run, such as a mailbox or import folder out of reach or a mail that raised an error, the pause doubles with every failure in a row, up to one hour or the interval if that is longer. A held order is no failure.
- A problem is written to the Windows event log when it appears, not again in every run that follows.

## 4. Partner profiles

The configuration is checked at start: an unknown entry, a field name in `requiredFields` that does not exist, a field name that differs only in case and a rule on a field the profile does not read are rejected. An error in `global.json` stops everything. A broken partner profile stops only that partner: mails from its senders are held with a note, and if its senders cannot be read, mails that no other profile takes are held instead.

One JSON file per partner: recognition, sources, field mapping, fixed values (customer number, order type, dispatch type), translation of partner item numbers, assignment rules, known exceptions.

Stages:

| Stage | Effect |
|-------|--------|
| draft | the service writes no file |
| trial | the file goes to a test folder only |
| active | the file goes to the ERP import folder |

Every change is a new version that can be restored. Only a few people may activate a profile. The service checks each changed profile and writes a status file (accepted, or rejected with the reason). A rejected profile is never used; the service continues with the previous version.

## 5. Customer and delivery number

The numbers are determined from the values read, per partner.

**Exceptions come first.** A rule names conditions on fields and the result, for example the partner's warehouse:

| Check | Result |
|-------|--------|
| recipient **and** street match the warehouse | warehouse order with its delivery number, sent without address |
| only one of them matches | delivery number empty, note |
| neither matches | direct shipment, central rule below |

Before comparing, case, repeated blanks, punctuation and `str.`/`straße` are levelled; punctuation between two numbers stays as it is, so house number `1-2` is neither `12` nor `1/2`. A rule of which only the country matches does not apply and gives no note. The country is compared by its code, however the mail writes it. Rules may use any field that was read (GLN, country, subject, a keyword). The review view shows which rule applied. Checking the check digit of a GLN that was read, and noting a contradiction with the customer number, is not built yet. Neither is a rule on the subject.

A missing phone or mail address of the recipient is a note, if the profile reads it; a mobile number counts as a phone number. It never holds the order and is not noted for a warehouse.

A partner that orders for one of its own customers may state that customer (`CommissionNumber`, `CommissionName`, read like any field). Both are written into the internal note as the commission; the import format has no field for it.

A warehouse rule may leave out the delivery number: the file then carries no recipient at all, and the ERP system delivers to the partner's default warehouse. A rule may name its own customer number (`customerNumber`), for a partner that has one number for its warehouse and another for direct shipments.

A warehouse is a recipient the ERP system knows: the file carries only its delivery number, and a missing address is neither noted nor holds the order. A rule may name it by any field that was read, for example the recipient's GLN. All other orders carry name and address with the country.

A partner whose orders state no delivery address names the recipient in the profile (`deliveryNumber`): every order goes to it as a warehouse order. Such a profile has no rules and reads no address. With `defaultWarehouse` instead of a number, every order goes to the default warehouse.

**Central rule for direct shipments** (configuration, numbers invented here):

| Delivery country | Delivery number |
|------------------|-----------------|
| home country | 90010 |
| other EU country | 90020 |
| third country | 90030 |

- A missing country is taken from the partner's default, with a note. An unknown or contradictory country is not replaced; as the country is mandatory, the order is held.
- Blanks in a postcode do not matter for special territories.
- Special territories that belong to an EU country but differ for customs or tax (Helgoland, Büsingen, Canary Islands) are recognised by postcode; their delivery number stays empty, with a note. The list is configuration.
- Country letters before the postcode (`D-27498`) are removed if `countryNames` maps them to the delivery country. A postcode that otherwise does not begin with a digit, in a country with special territories, leaves the delivery number empty with a note.

## 6. Archive

One folder per case, named by a unique case ID `<date>-<partner>-<number>`, on a configurable path. A folder appears only when it is complete.

- the original mail as `.eml` (attachments included)
- the import file
- a record: profile and version, values with their source, issues, delivery state

The administration app searches this archive by order number or customer.

## 7. Delivery to the ERP

- The import folder is reached over WebDAV (HTTPS) with a client certificate, without a mapped network drive. A plain folder is the second option.
- A delivery that certainly did not arrive is recorded as failed, and the mail can be processed again. If that is not certain (for example after a crash), the case stays unconfirmed: the same order or mail is then held until somebody has looked in the ERP system. Nothing is sent again blindly.
- A mail is recognised as already delivered by its message ID or by a fingerprint of the whole message, also under another partner. An order number counts per partner. A number that does not stand in every row of its column is left out of the order with a note, but still counts here.
- The import folder and the folder for partners on trial must be different, also when one is reached through a link. Two share names of one network folder are not recognised. A folder that cannot be checked, for example for lack of rights, is a configuration error.
- File names carry the prefix `MAILEDI_` so they cannot collide with files of other systems. Existing files are never overwritten.
- No test files go into a folder that the ERP imports from.
- The service should use a technical ERP user with its own certificate, not a person's.

## 8. Administration app

- **Split view**: original on the left (PDF, table or mail text) with the recognised values highlighted, order fields on the right. Selecting a field shows where it came from and the other way round. Missing fields are red and can be taken over by clicking the value in the original.
- **Set up a partner from an example mail**: drop the mail, say how the partner is recognised and which source counts, point at the values, set the fixed values, test with three to five mails including special cases, then activate in stages.
- **Review list**: held cases and delivered cases with notes. Complete missing values and release, or change the profile and run the mail again.
- **No profile list** with "create profile from this mail".
- **Test**: run an example mail through a profile and preview the file without sending anything to the ERP.
- Shows whether the service accepted each profile.

The configuration lies in a shared folder that both the service and the app can reach, so the choice of server can change later.

## 9. Technology

- C# on .NET 10, Windows. Service as a Windows service with a signed installer.
- Layers: domain and use cases without I/O; adapters for mail, readers, ERP format, storage; command line, service and app on top (see `docs/adr/0001-technology-stack.md`).
- Apache License 2.0. The repository is public: no real company, partner, customer or server data (see `docs/real-data-check.md`).

## 10. Order of work

| Step | Content | State |
|------|---------|-------|
| 1 | Core and command line: an example mail becomes an import file | in place |
| 2 | Real ERP format, PDF and Excel readers, first two partners | readers and import file in place; test import and partners open |
| 3 | Mailbox and ERP delivery | mailbox read and tagged by one run of the command line; not yet tried against a real mailbox; the service delivers over WebDAV, writing not yet tried against the ERP system; forwarding queries open |
| 4 | Windows service with signed installer, trial run | the service runs over the mailbox and delivers into a plain folder, a setup file installs it (docs/windows-service.md); signature of the setup, status file for profiles and trial run open |
| 5 | Administration app | begun ahead of steps 3 and 4: checking one mail file (split view and preview), setting up a new partner as a draft |
| 6 | Optional: reading freely written mails with an AI model | built for known senders (docs/ai-mail-reading.md); not yet tried against the models |

Step 6: values read by AI take the same way as all others, **marked as suggestions** by a note. No order becomes effective without the check in the ERP, which always follows. It can be switched off, the provider is configurable, and it must be an approved provider under the company's AI and data protection rules.

## 11. Open points

| Point | Needed for |
|-------|------------|
| A successfully imported example file, or a test import: how the order date is taken over, order type codes, whether an order without a differing recipient needs no delivery number or the one of the customer | step 2; until then the mapping in section 3.5 is an assumption |
| Example mails of the first partners, and the rules of the previous automation | step 2 |
| How each partner with several CSV files marks the relevant one (name or content) | step 2 |
| Whether partners send scanned PDFs without text (not read yet) | step 2; depends on the example mails |
| Which server runs the service; it needs the configuration folder, the ERP folder and internet access | step 3 |
| Write test against the ERP folder outside the import path (reading is proven) | step 3 |
| Whether and how often the ERP picks files up from the import folder | step 3 |
| Which fields the ERP requires (known: country), and in which field the person there sees the notes | step 2; depends on the test import |
| Exact order number duplicate rule (per partner or across partners) | step 2; currently per partner |
