using System.Reflection;

namespace MailEdi.Cli;

public static class AssemblyReference
{
    public static Assembly Assembly => typeof(AssemblyReference).Assembly;
}
