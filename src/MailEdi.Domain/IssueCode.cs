namespace MailEdi.Domain;

/// <summary>
/// What is wrong with a mail: a note on the order, or a reason to hold it (specification section 3.3).
/// The German texts are in the resources of the user interface.
/// </summary>
public enum IssueCode
{
    SeveralProfiles,
    ProfileIsDraft,
    ValueMissing,
    ValueAmbiguous,
    AttachmentMissing,
    AttachmentAmbiguous,
    ColumnMissing,
    NoOrderLines,
    QuantityInvalid,
    CountryUnknown,
    SpecialTerritory,
    RuleOnlyPartlyMatches,
    SeveralRulesMatch,
    DuplicateOrder,
    DuplicateMail,
    DefaultAssumed,
    RequiredFieldEmpty,
    AttachmentUnreadable,
    RowSkipped,
    DateInvalid,
    SeveralOrderNumbers,
    RowUnclear,
    QuantityTooLarge,
    DeliveryUnconfirmed,
    DeliveryFailed,
    UnreadableCharacters,
    PostCodeUnclear,
    HiddenRow,
    ProfileBroken,
    AttachmentNotRead,
    RowAfterTableEnd,
    OrderNumberIncomplete,
    AddressBlockUnclear,
    Shop,
    ShopUnclear,
    ContactMissing,
    AttachmentWithoutText,
    AttachmentIgnored,
    ScanPage,
    Commission,
}
