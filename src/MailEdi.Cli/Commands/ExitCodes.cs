namespace MailEdi.Cli.Commands;

public static class ExitCodes
{
    public const int Success = 0;

    /// <summary>The mail needs a person, or the configuration cannot be read.</summary>
    public const int NeedsAttention = 1;

    public const int Unexpected = 70;
}
