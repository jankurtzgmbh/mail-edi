# 0002 PDF pages drawn with Windows.Data.Pdf

## Context
The administration app shows the original beside the recognised values (specification section 8). For a PDF that needs a picture of each page.

| Option | Brings | Cost |
|--------|--------|------|
| `Windows.Data.Pdf`, part of Windows | no PDF library and no native file | the app targets the Windows SDK; `Microsoft.Windows.SDK.NET.dll` ships with it, under the licence of the Windows SDK |
| PDFtoImage with PDFium and SkiaSharp | permissive licences only | two new packages with native code |

## Decision
`Windows.Data.Pdf`, as the sister project Zoll-Ausfuhr does. Only `PdfView` in `MailEdi.Desktop` uses it. Reading values stays with PdfPig; marks are drawn from the places PdfPig reports, and only on upright pages that Windows shows in the same shape.

## Consequences
- `MailEdi.Desktop` and the screenshot tool target `net10.0-windows10.0.19041.0` (Windows 10 2004 or later).
- `Microsoft.Windows.SDK.NET.dll` is not under one of the licences allowed for packages (MIT, Apache-2.0, BSD, MS-PL). It is shipped unmodified as distributable code of the Windows SDK; `THIRD-PARTY-NOTICES.md` carries the terms. This is the project's reading of the licence texts, not legal advice.

## Status
Accepted. The shipped Windows SDK file was approved as an exception to the package licences.
