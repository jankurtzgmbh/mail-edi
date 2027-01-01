using System.Reflection;

namespace MailEdi.Setup.Core;

public static class AssemblyReference
{
    public static Assembly Assembly => typeof(AssemblyReference).Assembly;
}
