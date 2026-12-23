namespace MailEdi.Application.Profiles;

/// <summary>Where the delivery number stands below the delivery recipient.</summary>
public enum DeliveryNumberPlace
{
    /// <summary>Directly in the recipient, as in a file the ERP system has imported.</summary>
    Recipient,

    /// <summary>In the customer partner of the recipient, as the import schema says.</summary>
    CustomerPartner,
}
