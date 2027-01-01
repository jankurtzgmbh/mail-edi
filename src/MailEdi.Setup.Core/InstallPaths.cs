namespace MailEdi.Setup.Core;

/// <summary>Where an installation puts the program and what it keeps between updates.</summary>
public sealed record InstallPaths(string Program, string Data)
{
    public string Configuration => Path.Combine(Data, "config");

    public string Archive => Path.Combine(Data, "archive");

    public string Executable => Path.Combine(Program, "MailEdi.Service.exe");
}
