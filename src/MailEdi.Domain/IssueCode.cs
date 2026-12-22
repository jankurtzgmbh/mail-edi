namespace MailEdi.Domain;

/// <summary>Why a case needs a person. The German texts are in the resources of the user interface.</summary>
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
}
