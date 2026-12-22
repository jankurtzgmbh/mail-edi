# 0001 Technology stack and layers

## Context
The service runs on a Windows server, the administration app on users' PCs. The structure follows the sister project Zoll-Ausfuhr, so that both are maintained the same way.

## Decision
C# on .NET 10. Dependencies point inwards:

```
Cli (later: Service, Desktop)  ->  Application  ->  Domain
Mail.Mime, Export.Xml, Storage.Files  ->  Application (implement ports)  ->  Domain
```

The projects target plain `net10.0` until the Windows service and the app need Windows. Architecture tests enforce the boundaries.

## Consequences
Another ERP system, mail source or delivery way is a new adapter. Differences between partners are configuration.

## Status
Accepted
